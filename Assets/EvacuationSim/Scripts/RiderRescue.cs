using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// 乘梯事件采用演练中的离散步骤。普通直梯没有物理井道运动，停靠点表示最后确认的楼层。
// 自动扶梯区分已获准持续上行和停用两类，停用梯段不作为新的疏散入口。
public sealed class RiderRescue
{
    public struct DeviceInfo
    {
        public bool lift,up,running;
        public Vector3 lower,upper,exit;
        public Transform run;
        public string Name=>lift?"直梯":up?"上行扶梯":"下行扶梯";
        public Vector3 OnRun(float u)=>Vector3.Lerp(lower,upper,u)+Vector3.up*.06f;
    }

    sealed class Rider
    {
        public EvacueeAgent agent;
        public DeviceInfo device;
        public int Id=-1;
        public bool resolved,planned,atLanding,moving;
        public Vector3 comb,end;
        public float wait,move,retryAt,blockedSince=-1;
        public Transform gate;
    }

    readonly List<Rider> passengers=new List<Rider>();
    public int Count=>passengers.Count;
    public int Assisted {get;private set;}
    public bool PlayerHeld {get;private set;}
    public string Alert {get;private set;}
    public string Instruction {get;private set;}
    public string Message {get;private set;}="";

    public string Device(int id)
    {
        foreach(var r in passengers)if(r.Id==id)return r.device.Name;
        return "";
    }

    static bool LiftPreset(ElevatorInteract[] lifts,Vector3 p,out DeviceInfo device)
    {
        device=default;
        float best=float.MaxValue;
        foreach(var lift in lifts){
            if(lift.stops==null)continue;
            foreach(var stop in lift.stops){
                if(!stop)continue;
                var d=stop.position-p;
                float cost=d.sqrMagnitude+100*Mathf.Abs(d.y);
                if(cost>=best)continue;
                best=cost;
                device=new DeviceInfo{lift=true,lower=stop.position};
            }
        }
        return device.lift;
    }

    public void Prepare(CrowdManager crowd,ElevatorInteract[] lifts)
    {
        var pc=crowd.Flow.player;
        var p=pc.transform.position;
        var stairs=crowd.Escalators;
        DeviceInfo device=default;
        foreach(var lift in lifts)
            if(lift.Interrupted)device=new DeviceInfo{lift=true,lower=lift.LastStop};
        bool playing=!GameSettings.Observer||!MetroControl.IsWatching;
        // 实际乘坐优先。仅选用情景时，将一名原有 NPC 与参演玩家布置在同一台设备上。
        bool aboard=device.lift||(playing&&stairs&&stairs.FindRide(p,0,out device));
        var plan=GameSettings.Support;
        int preset=plan.Ride;
        if(!aboard&&preset!=0){
            bool found=preset==1?LiftPreset(lifts,p,out device):stairs&&stairs.FindRide(p,preset,out device);
            if(found){
                aboard=playing;
                if(playing)pc.Teleport(device.lift?device.lower+Vector3.up*.08f:device.OnRun(.52f),device.up?0:180);
                if(crowd.ActiveAgents.Count>0){
                    var npc=crowd.ActiveAgents[0];
                    npc.WaitForRescue(device.lift?device.lower+Vector3.right*.68f:device.OnRun(.37f));
                    passengers.Add(new Rider{agent=npc,Id=npc.Id,device=device});
                }
            }
        }
        if(plan.enabled&&plan.fault==3&&stairs){
            for(int i=1;i<=2&&i<crowd.ActiveAgents.Count;i++){
                if(!stairs.FindRide(p,i+1,out var belt))continue;
                var rider=crowd.ActiveAgents[i];
                rider.WaitForRescue(belt.OnRun(.44f));
                passengers.Add(new Rider{agent=rider,Id=rider.Id,device=belt});
            }
        }
        if(aboard){
            passengers.Insert(0,new Rider{device=device});
            PlayerHeld=true;
        }
        if(stairs)foreach(var a in crowd.ActiveAgents){
            if(a.State=="rescue"||!stairs.FindRide(a.transform.position,0,out var run))continue;
            a.WaitForRescue(a.transform.position);
            passengers.Add(new Rider{agent=a,Id=a.Id,device=run});
        }
        if(Count==0)return;
        bool elevator=passengers.Exists(r=>r.device.lift);
        bool stopped=passengers.Exists(r=>!r.device.lift&&!r.device.running);
        bool moving=passengers.Exists(r=>r.device.running);
        Alert=(BetweenStops?"层间困人模拟    /    ":plan.enabled&&plan.fault==2?"扶梯急停模拟    /    ":"")+Count+" 人乘梯中    /    "+(elevator?"直梯内请用警铃或对讲求助，勿扒门。":"握紧扶手，站稳，勿奔跑、逆行或推挤。");
        Instruction=(elevator?"直梯被困时按警铃或用对讲说明位置，等待专业救援，勿扒门或爬出。模拟救援人员确认平层开门后协助离开。":"")+
            (stopped?"扶梯停运时握稳扶手，不推挤或自行把扶梯当作楼梯。等待工作人员确认平台安全并协助离梯。":"")+
            (moving?"指定上行扶梯已获放行。站稳握牢，随梯上行，离梯后迅速让开出口。":"");
    }

    // 等候和移动取模拟时间，速率为教学参数，不代表现场救援能力。
    // 层间困人采用逻辑状态。保留在轿厢内，满足模拟专业救援延时且站务到位后才解除限制。
    public bool BetweenStops=>GameSettings.Support.enabled&&(GameSettings.Support.fault==1||GameSettings.Support.fault==3);
    public const float ProfessionalDelay=10f;
    const float AssistSpeed=1f;
    bool resumePlayer;
    int pending;
    readonly Collider[] nearby=new Collider[24];
    public string PlayerState=>passengers.Count>0&&passengers[0].Id<0&&passengers[0].moving?"assisted":"rescue";
    public float WaitTime(int id){foreach(var r in passengers)if(r.Id==id)return r.wait;return 0;}
    public float MoveTime(int id){foreach(var r in passengers)if(r.Id==id)return r.move;return 0;}

    public void Clear(CrowdManager c)
    {
        if(Count==0)return;
        resumePlayer=!MetroControl.IsWatching;
        Physics.SyncTransforms();
        foreach(var r in passengers){
            if(r.device.running){
                r.resolved=true;
                if(r.agent)r.agent.ContinueUp(r.device);
                else PlayerHeld=false;
                continue;
            }
            pending++;
            // 在放行时检查第一处接应点，阻塞时留在设备上，之后每两秒重新评估。
            Plan(c,r);
            c.Response.Device(r.Id,r.device.Name,r.planned?r.end:r.device.lower);
        }
        Message=pending>0&&c.Response.Enabled&&c.Response.workers.Count==0?"本轮无站务，"+pending+" 名设备受困人员仍在等待接应":
            pending>0?"模拟站务正在接应 "+pending+" 人，等候和离梯均计入用时":
            "指定扶梯继续上行，请站稳握牢，到达后及时离开梯口";
    }

    void Plan(CrowdManager c,Rider r)
    {
        var d=r.device;
        var pos=r.agent?r.agent.transform.position:c.Flow.player.transform.position;
        var axis=Vector3.ProjectOnPlane(d.upper-d.lower,Vector3.up).normalized;
        bool high=!d.lift&&(d.upper-pos).sqrMagnitude<(d.lower-pos).sqrMagnitude;
        r.planned=Transfer(c,r,high,axis)||(!r.atLanding&&!d.lift&&Transfer(c,r,!high,axis));
        r.retryAt=c.Seconds+2;
    }

    // 每次只走一个时间步，先沿原梯段到梳齿板，再水平离开。阻塞时不得越过行人或隔离带。
    // 只放开协助路线对应的那一端。另一端仍封闭，停运设备没有可用的导航连接。
    readonly List<Transform> openings=new List<Transform>();
    static Transform ExitGate(DeviceInfo device,Vector3 landing)
    {
        if(!device.run||device.lift)return null;
        Transform best=null;
        foreach(Transform child in device.run){
            if(child.name!="EmergencyBarrier")continue;
            if(!best||(child.position-landing).sqrMagnitude<(best.position-landing).sqrMagnitude)best=child;
        }
        return best;
    }
    void OpenForTransfer(Rider r,Vector3 next)
    {
        if(!r.gate||!r.gate.gameObject.activeSelf||(next-r.comb).sqrMagnitude>1.44f)return;
        r.gate.gameObject.SetActive(false);
        openings.Add(r.gate);
    }
    static bool InOpening(Vector3 p,Transform gate)
    {
        Vector3 d=p-gate.position;
        return Mathf.Abs(d.y)<1.9f&&Mathf.Abs(d.x)<1.02f&&Mathf.Abs(d.z)<.405f;
    }
    void CloseClearGates(CrowdManager c)
    {
        for(int i=openings.Count-1;i>=0;i--){
            var gate=openings[i];
            bool needed=InOpening(c.Flow.player.transform.position,gate);
            foreach(var r in passengers)
                if(!r.resolved&&r.gate==gate&&r.atLanding)needed=true;
            foreach(var a in c.ActiveAgents)
                if(InOpening(a.transform.position,gate))needed=true;
            if(needed)continue;
            gate.gameObject.SetActive(true);
            openings.RemoveAt(i);
        }
    }
    // 站务临时打开的通道不允许手动操控的玩家逆向进入。
    internal void GuardOpening(Vector3 p,ref Vector3 step)
    {
        foreach(var gate in openings){
            if(!InOpening(p+step,gate))continue;
            if((p.z-gate.position.z)*step.z<0)step.z=0;
        }
    }
    public void Retry(CrowdManager c)
    {
        if(c.PastLimit||GameFlowManager.Confirming)return;
        if(pending==0){CloseClearGates(c);return;}
        bool held=PlayerHeld;
        foreach(var r in passengers){
            if(r.resolved)continue;
            if(!r.planned&&c.Seconds>=r.retryAt)Plan(c,r);
            var pc=c.Flow.player;
            Vector3 p=r.agent?r.agent.Navigation.transform.position:pc.transform.position;
            float dt=Mathf.Clamp(c.Seconds-r.move-r.wait,0,Time.deltaTime);
            if(dt<=0)continue;
            if(!c.Response.Ready(r.Id)||(r.device.lift&&BetweenStops&&c.Seconds<ProfessionalDelay)){
                r.wait+=dt;r.moving=false;continue;
            }
            var dest=r.atLanding?r.end:r.comb;
            Vector3 next=Vector3.MoveTowards(p,dest,dt*AssistSpeed);
            if(r.planned&&c.Seconds>=.75f&&(r.atLanding||(next-r.comb).sqrMagnitude<.04f))
                OpenForTransfer(r,next);
            if(!r.planned||c.Seconds<.75f||Blocked(c,r,next)){
                r.wait+=dt;r.moving=false;
                if(r.agent)r.agent.Assist(p,false);
                if(r.blockedSince<0)r.blockedSince=c.Seconds;
                if(c.Seconds-r.blockedSince>=2&&c.Seconds>=r.retryAt){
                    Message="接应路径受阻，站务正在复核通道，请原地等候";
                    if(c.ui)c.ui.FlashWarning(Message,2);
                    // 已在平台时只重新搜索该平台的落脚点，不在斜段自行折返。
                    if(r.atLanding)Plan(c,r);
                    r.retryAt=c.Seconds+3;
                }
                continue;
            }
            r.blockedSince=-1;
            r.move+=dt;r.moving=true;
            if(r.agent)r.agent.Assist(next,true);
            else pc.Assist(next,false);
            if((next-dest).sqrMagnitude>.00001f)continue;
            if(!r.atLanding){r.atLanding=true;continue;}
            if(r.agent){
                if(!r.agent.LeaveEquipment(r.end)){r.planned=false;continue;}
            }else{
                pc.Assist(r.end,true);
                PlayerHeld=false;
            }
            r.resolved=true;
            pending--;Assisted++;c.Response.Cleared(r.Id);
        }
        CloseClearGates(c);
        if(held&&!PlayerHeld&&resumePlayer&&MetroControl.IsWatching)c.Flow.GetComponent<MetroControl>().ToggleView();
        if(pending==0){
            Message="已协助 "+Assisted+" 人离梯，请沿开放路线撤离";
            if(c.ui)c.ui.FlashWarning(Message,4);
        }
    }

    bool Blocked(CrowdManager c,Rider r,Vector3 p)
    {
        var player=c.Flow.player.transform;
        if(r.agent&&(player.position-p).sqrMagnitude<.37f)return true;
        foreach(var a in c.ActiveAgents)
            if(a!=r.agent&&(a.transform.position-p).sqrMagnitude<.37f)return true;
        var env=c.Flow.GetComponent<StationEnvironment>();
        if(env.Restricted&&(p-env.Zone).sqrMagnitude<6.25f)return true;
        int count=Physics.OverlapCapsuleNonAlloc(p+Vector3.up*.66f,p+Vector3.up*1.39f,
            .24f,nearby,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        if(count==nearby.Length)return true;
        for(int i=0;i<count;i++){
            var t=nearby[i].transform;
            if(t.IsChildOf(player)||r.agent&&t.IsChildOf(r.agent.Navigation.transform))continue;
            if(t.name=="EmergencyBarrier")return true;
            if(r.device.run&&t.IsChildOf(r.device.run))continue;
            return true;
        }
        return false;
    }
    // 只检查轿厢所在层或本梯两端，拒绝隔离区、封闭出口、碰撞、重叠或无完整出口路径的落点。
    static readonly float[] Depths={0f,.88f,-.88f,1.5f,-1.5f};
    bool Transfer(CrowdManager c,Rider r,bool high,Vector3 axis)
    {
        var d=r.device;
        var landing=high?d.upper:d.lower;
        var env=c.Flow.GetComponent<StationEnvironment>();
        var player=c.Flow.player;
        for(int i=0;i<25;i++){
            int lane=i%5;
            float dx=(lane%2==0?1:-1)*((lane+1)/2)*.45f;
            Vector3 candidate=landing+Vector3.right*dx;
            if(d.lift)candidate+=Vector3.forward*Depths[i/5];
            else candidate+=axis*((high?1:-1)*(1.45f+i/5*.4f));
            if(!NavMesh.SamplePosition(candidate,out var hit,.48f,NavMesh.AllAreas))continue;
            Vector3 point=hit.position;
            if(Mathf.Abs(point.y-landing.y)>.26f)continue;
            if(env.Restricted&&(point-env.Zone).sqrMagnitude<8f)continue;
            bool blocked=false;
            for(int k=0;k<c.Destinations.Length;k++)
                if(!GameSettings.IsOpen(k)&&(point-c.Destinations[k].position).sqrMagnitude<16f)blocked=true;
            foreach(var other in c.ActiveAgents)
                if(other!=r.agent&&(point-other.transform.position).sqrMagnitude<.78f)blocked=true;
            if(r.agent&&(point-player.transform.position).sqrMagnitude<.9f)blocked=true;
            if(blocked)continue;
            foreach(var col in Physics.OverlapCapsule(point+Vector3.up*.48f,point+Vector3.up*1.48f,.33f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                if(!col.transform.IsChildOf(player.transform)){blocked=true;break;}
            if(blocked||RoutePolicy.Choose(c,point,null,-1,r.Id,out _,out _,false)<0)continue;
            foreach(var other in passengers)
                if(other!=r&&other.planned&&!other.resolved&&(other.end-point).sqrMagnitude<.70f)blocked=true;
            if(blocked)continue;
            r.atLanding=d.lift;
            r.comb=landing+Vector3.up*.09f;
            r.gate=ExitGate(d,landing);
            r.end=point+(r.agent?Vector3.zero:Vector3.up*.08f);
            return true;
        }
        return false;
    }
}

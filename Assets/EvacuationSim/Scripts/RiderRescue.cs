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
        public string Name=>lift?"直梯":up?"上行扶梯":"下行扶梯";
        public Vector3 OnRun(float u)=>Vector3.Lerp(lower,upper,u)+Vector3.up*.06f;
    }

    sealed class Rider
    {
        public EvacueeAgent agent;
        public DeviceInfo device;
        public int Id=-1;
        public bool resolved;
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
        int preset=GameSettings.Ride;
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
        Alert=Count+" 人乘梯中    /    "+(elevator?"直梯内请用警铃或对讲求助，勿扒门。":"握紧扶手，站稳，勿奔跑、逆行或推挤。");
        Instruction=(elevator?"直梯被困时按警铃或用对讲说明位置，等待专业救援，勿扒门或爬出。模拟救援人员确认平层开门后协助离开。":"")+
            (stopped?"扶梯停运时握稳扶手，不推挤或自行把扶梯当作楼梯。等待工作人员确认平台安全并协助离梯。":"")+
            (moving?"指定上行扶梯已获放行。站稳握牢，随梯上行，离梯后迅速让开出口。":"");
    }

    float nextCheck;
    int waiting;
    bool resumePlayer;

    // 落点可能被人群暂时占用。未放行者留在设备上，间隔复核，不能凭空穿过障碍。
    public void Retry(CrowdManager c)
    {
        if(waiting==0||c.Seconds<nextCheck||c.PastLimit||GameFlowManager.Confirming)return;
        bool held=PlayerHeld;
        int before=waiting;
        Clear(c);
        if(held&&!PlayerHeld&&resumePlayer&&MetroControl.IsWatching)c.Flow.GetComponent<MetroControl>().ToggleView();
        if(before!=waiting&&c.ui)c.ui.FlashWarning(Message,4);
    }

    public void Clear(CrowdManager c)
    {
        if(Count==0)return;
        Physics.SyncTransforms();
        if(nextCheck==0)resumePlayer=!MetroControl.IsWatching;
        nextCheck=c.Seconds+2;
        int riding=0;
        waiting=0;
        foreach(var r in passengers){
            if(r.resolved)continue;
            var d=r.device;
            if(d.running){
                r.resolved=true;
                if(r.agent)r.agent.ContinueUp(d);
                else PlayerHeld=false;
                riding++;
                continue;
            }
            Vector3 pos=r.agent?r.agent.transform.position:c.Flow.player.transform.position;
            var axis=Vector3.ProjectOnPlane(d.upper-d.lower,Vector3.up).normalized;
            bool high=!d.lift&&(d.upper-pos).sqrMagnitude<(d.lower-pos).sqrMagnitude;
            bool moved=Transfer(c,r,high,axis);
            if(!moved&&!d.lift)moved=Transfer(c,r,!high,axis);
            if(moved){Assisted++;r.resolved=true;}
            else waiting++;
        }
        Message=waiting>0?waiting+" 人暂未找到可通行平台，等待救援":
            riding>0?"指定扶梯继续上行，请站稳握牢，到达后及时离开梯口":
            "模拟站务已协助 "+Assisted+" 人离梯，请沿开放路线撤离";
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
            if(r.agent){
                if(!r.agent.LeaveEquipment(point))continue;
            }else{
                player.Teleport(point+Vector3.up*.08f,player.transform.eulerAngles.y);
                PlayerHeld=false;
            }
            return true;
        }
        return false;
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.AI;

// 一轮演练拥有独立的站务队伍、求助队列和事件流水。站务不计入乘客人数。
public sealed class StationResponse
{
    public enum Role { Public,Senior,Child,Guardian,Wheelchair,Injured,Luggage }
    public static readonly string[] Names={"普通","长者","儿童","监护人","轮椅","受伤","行李"};
    public sealed class Member {
        public Role role;
        public EvacueeAgent companion;
        public bool requested,contact,arrived;
        public float waiting,queue,longest,queueTotal,blocked,action=-1,arrival=-1,speed;
        public int partner=-1;
    }
    public sealed class Worker {
        public int id;
        public NavMeshAgent nav;
        public Animator animator;
        internal Job job;
        internal float nextTarget;
        internal Vector3 heading;
        internal float yieldUntil;
        internal bool leaving;
        internal int revision=-1;
        public int target=-1,actual=-1,assignments;
        public float arrival=-1;
        public bool Safe=>arrival>=0;
        public int TrackId=>-1-id;
        public string State=>Safe?"staff_safe":job!=null?(job.contact?"staff_assist":"staff_respond"):
            !leaving?"staff_ready":target<0?"no_path":"staff_leave";
    }
    internal sealed class Job {
        public int id,people=1,personId=-1;
        public string label;
        public Vector3 point;
        public EvacueeAgent person;
        public float urgency,created,arrival=-1,finished=-1,assigned=-1,lastProgress,remaining;
        public Worker owner;
        public bool contact=>arrival>=0;
        public bool done=>finished>=0;
    }
    public readonly List<Worker> workers=new List<Worker>();
    readonly List<Job> jobs=new List<Job>();
    readonly Dictionary<int,Job> devices=new Dictionary<int,Job>();
    readonly Member[] members;
    readonly CrowdManager c;
    readonly SupportPlan plan;
    readonly StationEnvironment env;
    readonly StringBuilder events=new StringBuilder("time_s,event,job,worker,task,people,score,path_m\n");
    static readonly CultureInfo ci=CultureInfo.InvariantCulture;
    public int Waiting {get;private set;}
    public int Completed {get;private set;}
    public int Requested=>jobs.Count;
    public Member Get(int id)=>members[id];
    public int InitialMask{get;private set;}
    public float LastChange {get;private set;}
    public int Revision {get;private set;}
    public bool Enabled=>plan.enabled;
    float nextDispatch;
    GameObject fence;
    bool closed,reopened;
    public StationResponse(CrowdManager owner){
        c=owner;plan=GameSettings.Support;env=c.Flow.GetComponent<StationEnvironment>();
        members=new Member[GameSettings.Count];
        for(int i=0;i<members.Length;i++)members[i]=new Member();
        foreach(var a in c.ActiveAgents)Get(a.Id).speed=a.Navigation.speed;
        if(!Enabled||c.TotalCrowd==0)return;
        var free=new List<EvacueeAgent>();
        int reserve=plan.fault==3?3:plan.Ride==0?0:1;
        foreach(var a in c.ActiveAgents)if(a.Id>=reserve)free.Add(a);
        // 分散角色起点，避免所有需要帮助的乘客集中在编号靠前的一层。
        var rng=new System.Random(GameSettings.Seed+481);
        for(int i=free.Count-1;i>0;i--){int j=rng.Next(i+1);var a=free[i];free[i]=free[j];free[j]=a;}
        void Assign(int pct,Role role){
            int count=Mathf.FloorToInt((c.TotalCrowd*pct+50)/100f);
            for(int i=0;i<count&&free.Count>0;i++){
                var a=free[0];free.RemoveAt(0);
                if(role==Role.Child){
                    var p=a.transform.position;
                    EvacueeAgent partner=null;float best=float.MaxValue;
                    foreach(var b in free){
                        var diff=b.transform.position-p;
                        if(Mathf.Abs(diff.y)<.6f&&diff.sqrMagnitude<best){best=diff.sqrMagnitude;partner=b;}
                    }
                    if(!partner){free.Add(a);break;}
                    free.Remove(partner);
                    SetRole(partner,Role.Guardian,a);
                    SetRole(a,role,partner);
                }else SetRole(a,role,null);
            }
        }
        Assign(plan.chair,Role.Wheelchair);Assign(plan.injured,Role.Injured);
        Assign(plan.child,Role.Child);Assign(plan.senior,Role.Senior);Assign(plan.bags,Role.Luggage);
        for(int i=0;i<plan.Staff;i++)MakeWorker(i);
    }
    // 年龄、行李和结伴本身不产生站务任务。实际受困者走独立设备接应流程。
    static bool NeedsEscort(Role role)=>role==Role.Wheelchair||role==Role.Injured;
    void SetRole(EvacueeAgent a,Role kind,EvacueeAgent companion){
        var m=Get(a.Id);m.role=kind;m.companion=companion;
        m.partner=companion?companion.Id:-1;
        m.requested=NeedsEscort(kind);
        var nav=a.Navigation;
        float scale=kind==Role.Senior?.72f:kind==Role.Luggage?.86f:m.requested?.58f:.82f;
        nav.speed*=scale;m.speed=nav.speed;
        if(m.requested)nav.areaMask&=~(1<<3);
        if(kind==Role.Luggage||kind==Role.Wheelchair)nav.radius=.39f;
        if(kind==Role.Child)a.transform.localScale*=.72f;
        ResponseVisuals.Mark(a,kind);
    }
    public Color Colour(EvacueeAgent a){
        if(a.State=="rescue"||a.State=="no_path")return new Color(1,.3f,.25f);
        var m=Get(a.Id);
        if(a.State=="assisted"||m.contact)return new Color(1,.53f,.13f);
        return m.role==Role.Public?new Color(.32f,.93f,.81f):new Color(1,.84f,.27f);
    }
    // 站厅、站台分散值守，使用实际可通行的导航位置。
    bool FreePost(Vector3 p){
        if((c.Flow.player.transform.position-p).sqrMagnitude<1.44f)return false;
        if(!c.ClearOfGate(p))return false;
        foreach(var w in workers)if((w.nav.transform.position-p).sqrMagnitude<1.21f)return false;
        foreach(var a in c.ActiveAgents)if((a.transform.position-p).sqrMagnitude<1f)return false;
        return true;
    }
    bool FindPost(Vector3 center,out NavMeshHit hit){
        // 按固定顺序在同层寻找空位。多个岗位映射到同一个导航点时继续搜索。
        for(int k=0;k<=48;k++){
            float angle=k*2.399963f;
            var pos=center+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*(.91f*Mathf.Sqrt(k));
            if(NavMesh.SamplePosition(pos,out hit,k==0?3f:1f,NavMesh.AllAreas)
               &&Mathf.Abs(hit.position.y-center.y)<.45f&&FreePost(hit.position))return true;
        }
        hit=default;return false;
    }
    void MakeWorker(int i){
        int floor=2+i%(c.Flow.FloorCount-1);
        Vector3 p=new Vector3((i%2==0?-1:1)*(floor==2?8:5),c.Flow.FloorHeight(floor),i<4?20:-21);
        if(!FindPost(p,out var hit)&&!FindPost(c.ActiveAgents[i%c.TotalCrowd].transform.position,out hit)){
            Debug.LogError("未找到安全站务起点 "+(i+1));return;
        }
        var root=new GameObject("StationStaff_"+(i+1));
        root.transform.position=hit.position;
        var anim=ResponseVisuals.Uniform(c,root.transform,i);
        var n=root.AddComponent<NavMeshAgent>();
        n.areaMask&=~(1<<3);n.radius=.29f;n.height=1.68f;n.speed=2.15f;n.acceleration=8;n.stoppingDistance=.84f;
        n.angularSpeed=580;n.avoidancePriority=78+i;
        workers.Add(new Worker{id=i+1,nav=n,animator=anim});
    }
    public void Begin(){
        InitialMask=GameSettings.Mask;
        if(!Enabled)return;
        foreach(var a in c.ActiveAgents){
            var m=Get(a.Id);
            m.requested=NeedsEscort(m.role)&&a.State!="rescue";
            if(!m.requested)continue;
            Add(new Job{label=Names[(int)m.role],person=a,point=a.transform.position,urgency=m.role==Role.Injured?1:.9f});
        }
    }
    void Add(Job job){
        job.personId=job.person?job.person.Id:-1;job.id=jobs.Count+1;job.created=c.Seconds;jobs.Add(job);Event(job,"request");
    }
    public void Device(int id,string name,Vector3 point){
        if(!Enabled)return;
        foreach(var job in jobs){
            if(job.person||job.label!=name||(job.point-point).sqrMagnitude>1f)continue;
            job.people++;devices[id]=job;return;
        }
        var j=new Job{point=point,label=name,urgency=name=="直梯"?1:.85f};
        devices[id]=j;Add(j);
    }
    public bool Ready(int id)=>!Enabled||!devices.TryGetValue(id,out var j)||j.contact;
    public void Cleared(int id){
        if(!devices.TryGetValue(id,out var j))return;
        devices.Remove(id);
        if(!devices.ContainsValue(j))Finish(j);
    }
    void Event(Job j,string reason,float score=0,float length=0){
        events.AppendFormat(ci,"{0:F3},{1},{2},{3},{4},{5},{6:F3},{7:F2}\n",c.SampleSeconds,reason,j.id,j.owner==null?0:j.owner.id,j.label,j.people,score,length);
    }
    void Finish(Job j){
        if(j.done)return;
        j.finished=c.SampleSeconds;Completed++;Event(j,"complete");
        if(j.owner!=null){
            j.owner.job=null;
            nextDispatch=0;
        }
    }
    public void Arrived(EvacueeAgent a){
        Get(a.Id).arrived=true;Get(a.Id).arrival=c.Seconds;
        foreach(var j in jobs)if(j.person==a)Finish(j);
    }

    struct Candidate {
        public Worker worker;
        public Job job;
        public float score,distance;
        public Vector3 point;
    }
    // 以实际路径长度估算到达成本。先剔除不可达的组合，再按分数、距离和固定编号排序。
    readonly List<Candidate> queue=new List<Candidate>();
    readonly NavMeshPath path=new NavMeshPath();
    static int Compare(Candidate a,Candidate b){
        int order=b.score.CompareTo(a.score);
        if(order==0)order=a.distance.CompareTo(b.distance);
        if(order==0)order=a.job.id.CompareTo(b.job.id);
        return order!=0?order:a.worker.id.CompareTo(b.worker.id);
    }
    void Dispatch(){
        queue.Clear();
        foreach(var w in workers){
            if(w.leaving||w.Safe||w.job!=null||!w.nav.isOnNavMesh||w.nav.isOnOffMeshLink)continue;
            foreach(var j in jobs){
                if(j.done||j.owner!=null)continue;
                if(j.person&&!NeedsEscort(Get(j.person.Id).role))continue;
                var dest=j.person?j.person.transform.position:j.point;
                if(!NavMesh.SamplePosition(dest,out var h,2.4f,w.nav.areaMask)||Mathf.Abs(h.position.y-dest.y)>.65f)continue;
                if(!w.nav.CalculatePath(h.position,path)||path.status!=NavMeshPathStatus.PathComplete)continue;
                var corners=path.corners;float d=0;
                for(int i=1;i<corners.Length;i++)d+=Vector3.Distance(corners[i-1],corners[i]);
                float risk=env&&env.Restricted?Mathf.Clamp01(1-Vector3.Distance(dest,env.Zone)/25):0;
                float score=plan.nearest?-d:plan.danger*risk+plan.need*j.urgency+
                    plan.waiting*Mathf.Clamp01((c.Seconds-j.created)/60)+plan.group*Mathf.Min(1,j.people/4f)-plan.cost*Mathf.Clamp01(d/150);
                queue.Add(new Candidate{worker=w,job=j,score=score,distance=d,point=h.position});
            }
        }
        queue.Sort(Compare);
        foreach(var item in queue){
            var w=item.worker;var j=item.job;
            if(w.job!=null||j.owner!=null||!w.nav.SetDestination(item.point))continue;
            // 接应途中允许逆向穿过疏散队列。会合后交还通行优先权，避免站务把被护送人推在前面。
            w.nav.avoidancePriority=12+w.id;w.nav.stoppingDistance=.84f;w.heading=Vector3.zero;w.yieldUntil=0;
            j.owner=w;w.job=j;w.assignments++;w.nextTarget=0;
            j.assigned=j.lastProgress=c.Seconds;j.remaining=float.MaxValue;
            Event(j,"assign",item.score,item.distance);
        }
    }
    // 乘客和站务共用出口位置判据。只有实际抵达才移除，完成协助本身不计为逃生。
    public int Evacuated {get;private set;}
    public int Remaining=>workers.Count-Evacuated;
    public float LastExit {get;private set;}=-1;
    public int Leaving {get;private set;}
    bool CheckExit(Worker w){
        Vector3 p=w.nav.transform.position;
        for(int i=0;i<c.Destinations.Length;i++){
            if(!GameSettings.IsOpen(i)||!RoutePolicy.Arrived(p,c.Destinations[i].position))continue;
            w.actual=w.target=i;
            w.arrival=LastExit=c.Seconds;
            w.leaving=true;
            Evacuated++;c.UpdateHud();
            c.Flow.Routes.StaffPoint(w);
            c.Log.LogEvent("staff_arrived",w.id);
            w.nav.gameObject.SetActive(false);
            return true;
        }
        return false;
    }
    void Evacuate(Worker w,float now){
        var n=w.nav;
        if(!w.leaving){
            w.leaving=true;w.nextTarget=0;w.target=-1;
            n.stoppingDistance=.08f;
            c.Log.LogEvent("staff_depart",w.id);
        }
        if(CheckExit(w))return;
        Leaving++;
        if(!n.isOnNavMesh||n.isOnOffMeshLink)return;
        bool changed=w.revision!=Revision;
        if(changed){w.revision=Revision;w.nextTarget=0;}
        if(GameSettings.Mask==0){
            if(n.hasPath||n.pathPending)n.ResetPath();
            w.target=-1;return;
        }
        if(n.pathPending&&!changed)return;
        if(now<w.nextTarget&&(!n.hasPath||GameSettings.IsOpen(w.target)))return;
        w.target=RoutePolicy.Choose(c,n.transform.position,n,w.target,-1,out var goal,out _,false);
        if(w.target<0||!n.SetDestination(goal)){
            w.target=-1;
            if(n.hasPath)n.ResetPath();
        }
        w.nextTarget=now+(w.target<0?1:3);
    }
    // 在可见的同侧会合。设备任务可能在不可步行的轿厢里，仍由设备逻辑接管。
    static bool Reachable(Worker w,Job j,Vector3 dest){
        var n=w.nav;
        if(Mathf.Abs(n.transform.position.y-dest.y)>=.7f||(n.transform.position-dest).sqrMagnitude>=1.95f*1.95f)return false;
        if(!j.person)return true;
        if(n.isOnOffMeshLink)return false;
        if(!NavMesh.SamplePosition(dest,out var hit,.42f,n.areaMask))return false;
        return !n.Raycast(hit.position,out var edge)||(edge.position-dest).sqrMagnitude<.10f;
    }
    // 狭窄处只跟随，开阔处保留侧后方视野，不把受助者脚下当目的地。
    void Escort(Worker w,EvacueeAgent person,float now){
        var n=w.nav;var a=person.Navigation;
        var p=person.transform.position;
        Vector3 forward=a.isActiveAndEnabled&&a.isOnNavMesh?a.velocity:Vector3.zero;
        forward.y=0;
        if(forward.sqrMagnitude>.09f)w.heading=forward.normalized;
        if(w.heading.sqrMagnitude<.5f)w.heading=person.transform.forward;
        Vector3 tail=p-w.heading*(Get(person.Id).role==Role.Wheelchair?1.03f:.89f);
        Vector3 side=Vector3.Cross(Vector3.up,w.heading);
        if(Vector3.Dot(n.transform.position-p,side)<0)side=-side;
        bool tight=!c.ClearOfGate(p)||(c.Escalators&&c.Escalators.NearLanding(p));
        if(!tight)foreach(var other in c.ActiveAgents){
            if(other!=person&&(other.transform.position-p).sqrMagnitude<1.44f){tight=true;break;}
        }
        var dest=p;
        if(a.isActiveAndEnabled&&a.isOnNavMesh&&!a.isOnOffMeshLink){
            // 路线反转时，受助者的实际速度可能被避让修正反复翻转。停滞后按下一导航段
            // 重新定向，站务在当前一侧退让。只选可直达的短步，不穿越受助者或障碍物。
            if(person.State=="stalled")w.yieldUntil=now+2;
            var delta=n.transform.position-p;
            if(now<w.yieldUntil&&delta.sqrMagnitude<2.56f&&!a.pathPending&&a.hasPath){
                var axis=a.steeringTarget-p;axis.y=0;
                if(axis.sqrMagnitude>.001f){
                    axis.Normalize();
                    w.heading=axis;
                    float sign=Vector3.Dot(delta,axis)>.03f?1f:-1f;
                    for(int i=0;i<3;i++){
                        var point=p+axis*sign*(1.55f-.23f*i);
                        if(!NavMesh.SamplePosition(point,out var safe,.39f,n.areaMask)||
                           (safe.position-p).sqrMagnitude<1.02f||n.Raycast(safe.position,out _))continue;
                        n.stoppingDistance=.12f;
                        if(!n.pathPending)n.SetDestination(safe.position);
                        w.nextTarget=now+.34f;return;
                    }
                }
            }
            for(int i=tight?1:0;i<2;i++){
                var desired=i==0?tail+side*.44f:tail;
                if(!NavMesh.SamplePosition(desired,out var h,.25f,n.areaMask)||
                    (h.position-p).sqrMagnitude<.52f||a.Raycast(h.position,out _))continue;
                dest=h.position;break;
            }
        }
        n.stoppingDistance=dest==p?.9f:.19f;
        if(!n.pathPending&&(!n.hasPath||(dest-n.destination).sqrMagnitude>.032f))n.SetDestination(dest);
        w.nextTarget=now+(tight?.24f:.38f);
    }
    // 狭窄通道里，两名待接应者可能恰好挡住彼此的站务。
    // 仅当双方都真实可达对方目标、原路停滞且总路程明显缩短时，成对交换未接触的任务。
    // 不改变人员求助资格，不重新分配已会合、设备救援或正在撤离的站务。
    int handovers;
    internal int Handovers=>handovers;
    bool Exchange(Worker first,Job a,float now){
        if(!a.person||a.contact||a.done||now-a.lastProgress<3||first.nav.isOnOffMeshLink)return false;
        Vector3 p=first.nav.transform.position,x=a.person.transform.position;
        foreach(var other in workers){
            var b=other.job;
            if(other==first||other.Safe||other.leaving||b==null||!b.person||b.done||b.contact||
                !other.nav.isOnNavMesh||other.nav.isOnOffMeshLink||now-b.lastProgress<3)continue;
            Vector3 q=other.nav.transform.position,y=b.person.transform.position;
            if(Vector3.Distance(p,y)+Vector3.Distance(q,x)+1>=Vector3.Distance(p,x)+Vector3.Distance(q,y))continue;
            if(!Reachable(first,b,y)||!Reachable(other,a,x))continue;
            // 更新两个所有者后再检查接触，沿用同一条会合判据。保留最初的求助时间。
            first.job=b;b.owner=first;other.job=a;a.owner=other;
            first.nextTarget=other.nextTarget=0;first.assignments++;other.assignments++;
            first.heading=other.heading=Vector3.zero;
            a.lastProgress=b.lastProgress=a.assigned=b.assigned=now;
            a.remaining=b.remaining=float.MaxValue;
            first.nav.SetDestination(y);other.nav.SetDestination(x);
            Event(a,"exchange");Event(b,"exchange");handovers++;
            return true;
        }
        return false;
    }
    public void Update(){
        if(c.PastLimit)return;
        Sample();
        if(!Enabled)return;
        ChangeExits();
        float now=c.Seconds;
        Waiting=0;Leaving=0;
        foreach(var w in workers){
            if(w.Safe)continue;
            var n=w.nav;var j=w.job;
            if(!n.isOnNavMesh)continue;
            if(c.Passage.Controlled(n,out bool crossing)){
                if(w.animator&&w.animator.runtimeAnimatorController)w.animator.SetFloat("Speed",crossing?n.speed:0);
                if(j!=null)j.lastProgress=now;
                continue;
            }
            if(w.animator&&w.animator.runtimeAnimatorController)w.animator.SetFloat("Speed",n.velocity.magnitude);
            if(j==null){
                if(!w.leaving)CheckExit(w);
                continue;
            }
            if(!j.contact){
                Vector3 dest=j.person?j.person.transform.position:j.point;
                if(Reachable(w,j,dest)){
                    n.avoidancePriority=77+w.id;
                    j.arrival=now;Event(j,"contact");
                    if(j.person){
                        var m=Get(j.person.Id);m.contact=true;m.waiting=now-j.created;
                    }
                }else if(!n.pathPending){
                    if(n.hasPath&&n.remainingDistance>.01f&&n.remainingDistance<j.remaining-.4f){j.remaining=n.remainingDistance;j.lastProgress=now;}
                    if(Exchange(w,j,now))continue;
                    if(now-j.lastProgress>12&&!n.isOnOffMeshLink){
                        n.avoidancePriority=77+w.id;
                        Event(j,"retry");w.job=null;j.owner=null;n.ResetPath();nextDispatch=now;
                    }
                }
            }
            // 接应后按周围净空刷新跟随位置。协助完成时，人员仍须实际走出开放出口。
            if(j.contact&&j.person&&now>=w.nextTarget&&!n.isOnOffMeshLink){
                Escort(w,j.person,now);
            }
        }

        foreach(var j in jobs)if(!j.done&&!j.contact){
            Waiting+=j.people;
            if(j.person)Get(j.person.Id).waiting=now-j.created;
        }
        // 先分配尚未认领的求助。多余人员立即撤离，已经撤离或正在离站者不被召回。
        if(Waiting>0&&now>=nextDispatch){Dispatch();nextDispatch=now+.75f;}
        foreach(var w in workers){
            if(w.Safe)continue;
            if(w.job!=null)continue;
            Evacuate(w,now);
        }
    }
    public float MaxQueue {get;private set;}
    void Sample(){
        foreach(var a in c.ActiveAgents){
            var m=Get(a.Id);
            if(m.action<0&&(a.State=="moving"||a.State=="escalator"||a.State=="assisted"))m.action=c.Seconds;
            if(a.State=="no_path")m.blocked+=Time.deltaTime;
            bool queue=a.State=="queue"||a.State=="stalled";
            m.queue=queue?m.queue+Time.deltaTime:0;
            if(queue)m.queueTotal+=Time.deltaTime;
            m.longest=Mathf.Max(m.longest,m.queue);
            MaxQueue=Mathf.Max(MaxQueue,m.queue);
        }
    }
    // 临时关口不修改用户偏好，封控期间所有引导和实际到达判定使用相同掩码。
    void ChangeExits(){
        if(plan.closure==0||reopened||c.Seconds<plan.changeAt)return;
        if(!closed){
            closed=true;
            GameSettings.BlockedMask=plan.closure==2?InitialMask:(InitialMask&-InitialMask);
            fence=new GameObject("TemporaryExitClosure");
            for(int i=0;i<c.Destinations.Length;i++){
                if((GameSettings.BlockedMask&(1<<i))==0)continue;
                var p=c.Destinations[i].position;
                var b=ResponseVisuals.Part(fence.transform,"临时封控",p+Vector3.up*.82f,
                    new Vector3(4.65f,.26f,.1f),new Color(.92f,.18f,.09f));
                b.GetComponent<Collider>().enabled=true;
            }
        }else if(c.Seconds>=plan.changeAt+15){
            GameSettings.BlockedMask=0;reopened=true;
            UnityEngine.Object.Destroy(fence);
        }else return;
        LastChange=c.Seconds;Revision++;
        c.Log.LogEvent("exit_mask",GameSettings.Mask);
        if(c.Flow.routeGuide)c.Flow.routeGuide.Alarm(c.Flow);
        if(c.ui&&MetroControl.IsWatching)c.ui.SetObjective(GameSettings.Mask==0?"暂无开放出口，等候后续指令":"俯视观察    /    开放出口 "+GameSettings.OpenExits);
        foreach(var map in UnityEngine.Object.FindObjectsOfType<MiniMapUI>())map.RefreshAfterRelease();
        if(c.ui)c.ui.FlashWarning(GameSettings.Mask==0?"暂无开放出口，等待下一次指令":(reopened?"恢复通行    ":"临时封控    ")+"开放 "+GameSettings.OpenExits+" 口",4);
    }
    public string Board(){
        int seeking=0,escorting=0;
        foreach(var w in workers)if(w.job!=null){if(w.job.contact)escorting++;else seeking++;}
        string phase=c.AlarmTriggered&&c.Rescue.BetweenStops&&c.Seconds<RiderRescue.ProfessionalDelay?"模拟等待专业救援":
            plan.fault!=0?plan.Fault:plan.Closure;
        float max=0;string label="无";
        foreach(var j in jobs)if(!j.contact&&c.Seconds-j.created>=max){max=c.Seconds-j.created;label=j.label;}
        return plan.Policy+"调度    /    "+phase+"\n接应途中 "+seeking+"    陪同 "+escorting+"    撤离 "+Leaving+"    到达 "+Evacuated+
            "\n最长等待 "+label+"  "+max.ToString("0.0",ci)+" 秒    出口 "+(GameSettings.Mask==0?"暂不可用":GameSettings.OpenExits);
    }
    public string Status=>"站务到达 "+Evacuated+"/"+workers.Count+"   待接应 "+Waiting+" 人   任务 "+Completed+"/"+Requested;
    public void Export(Dictionary<string,string> files){
        var info=new StringBuilder("agent_id,role,companion,requested,contact,arrived,wait_s,longest_queue_s,queue_total_s,no_route_s,first_move_s,arrival_s,role_speed_mps\n");
        for(int i=0;i<members.Length;i++){
            var m=members[i];
            info.AppendFormat(ci,"{0},{1},{2},{3},{4},{5},{6:F3},{7:F3},{8:F3},{9:F3},{10:F3},{11:F3},{12:F3}\n",i,Names[(int)m.role],m.partner,m.requested?1:0,m.contact?1:0,m.arrived?1:0,m.waiting,m.longest,m.queueTotal,m.blocked,m.action,m.arrival,m.speed);
        }
        files.Add("_roles.csv",info.ToString());
        var summary=new StringBuilder("role,total,arrived,unfinished,mean_arrival_s,max_queue_s,mean_support_wait_s\n");
        for(int k=0;k<Names.Length;k++){
            int n=0,arrived=0;float times=0,longest=0,wait=0;
            foreach(var m in members)if((int)m.role==k&&m.speed>0){
                n++;wait+=m.waiting;longest=Mathf.Max(longest,m.longest);
                if(m.arrived){times+=m.arrival;arrived++;}
            }
            if(n>0)summary.AppendFormat(ci,"{0},{1},{2},{3},{4},{5:F3},{6:F3}\n",Names[k],n,arrived,n-arrived,
                arrived==0?"":(times/arrived).ToString("F3",ci),longest,wait/n);
        }
        files.Add("_groups.csv",summary.ToString());
        if(!Enabled)return;
        files.Add("_dispatch.csv",events.ToString());
        var staff=new StringBuilder("staff_id,assignments,state,level,x,y,z,target_exit,actual_exit,arrival_s,result\n");
        foreach(var w in workers){
            var pt=c.Flow.Routes.LastStaffPoint(w);
            string actual=w.Safe?((char)('A'+w.actual)).ToString():"";
            staff.AppendFormat(ci,"STAFF_{0},{1},{2},{3},{4:F3},{5:F3},{6:F3},{7},{8},{9:F3},{10}\n",
                w.id,w.assignments,pt.state,pt.level,pt.position.x,pt.position.y,pt.position.z,
                pt.target<0?"":((char)('A'+pt.target)).ToString(),actual,w.arrival,
                w.Safe?"arrived":c.Flow.TimedOut?"timeout":"in_progress");
        }
        if(workers.Count>0){
            files.Add("_staff.csv",staff.ToString());
            if(GameSettings.Trace)files.Add("_staff_routes.csv",c.Flow.Routes.StaffExport());
        }
        var b=new StringBuilder("job,task,people,agent_id,worker,request_s,assignment_s,contact_s,complete_s,status\n");
        foreach(var j in jobs)b.AppendFormat(ci,"{0},{1},{2},{3},{4},{5:F3},{6:F3},{7:F3},{8:F3},{9}\n",j.id,j.label,
            j.people,j.personId>=0?j.personId.ToString(ci):"device",j.owner==null?0:j.owner.id,j.created,j.assigned,j.arrival,j.finished,
            j.done?"complete":j.contact?"assisting":j.owner==null?"waiting":"assigned");
        files.Add("_tasks.csv",b.ToString());
    }
}

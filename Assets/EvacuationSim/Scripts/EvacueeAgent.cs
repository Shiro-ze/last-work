using UnityEngine;
using UnityEngine.AI;

// 管理单名乘客从反应等待到离站的状态，出口评分由 RoutePolicy 统一计算。
// Each passenger selects the shortest complete route among the open exits.
// The walkable navmesh continues across the stair flights.
public class EvacueeAgent:MonoBehaviour
{
    NavMeshAgent nav;
    internal NavMeshAgent Navigation=>nav;
    Animator anim;
    static readonly int SpeedId=Animator.StringToHash("Speed");
    CrowdManager crowd;
    int exit=-1;
    float delay,retry;
    public int Id{get;private set;}
    // 保存运行时导航体和反应延迟，用初始位置作为累计路程与停滞检测的起点。
    public void Setup(CrowdManager c,Animator a,NavMeshAgent n,int id,float reaction)
    {
        crowd=c;nav=n;Id=id;delay=reaction;previous=checkpoint=transform.position;InitialSpeed=n.speed;
        // 仅在控制器含有浮点 Speed 参数时驱动动画，导航仍可独立运行。
        // A model with a missing or incompatible controller can still evacuate.
        if(a && a.runtimeAnimatorController)
        {
            foreach(var p in a.parameters)
                if(p.nameHash==SpeedId && p.type==AnimatorControllerParameterType.Float)
                {
                    anim=a;
                    SetSpeed(0f);
                    return;
                }
        }
        Debug.LogWarning($"{name} 缺少带 Speed 浮点参数的动画控制器，继续使用导航移动。",this);
    }
    // 模型或控制器被禁用时跳过动画写入。
    void SetSpeed(float value)
    {
        if(anim && anim.isActiveAndEnabled && anim.runtimeAnimatorController)
            anim.SetFloat(SpeedId,value);
    }
    // Target 为 -1 表示尚未选定出口，行程和等待时间随采样一起导出。
    public int Target => exit;
    public string State {get;private set;}="waiting";
    public int Changes{get;private set;}
    public float Travel{get;private set;}
    public float Wait{get;private set;}
    public float InitialSpeed{get;private set;}
    Vector3 previous,checkpoint;
    float idle;
    int failed;
    // 重新评估开放出口，只有成功提交新目的地才记录有效换口。
    void Plan()
    {
        int selected=RoutePolicy.Choose(crowd,transform.position,nav,exit,Id,out var dest,out _,true);
        if(selected>=0){
            if(selected!=exit||!nav.hasPath||idle>=4||nav.pathStatus!=NavMeshPathStatus.PathComplete){
                if(nav.SetDestination(dest)){
                    if(exit>=0&&selected!=exit){Changes++;holdUntil=crowd.Seconds+9f;}
                    crowd.Load.Reserve(Id,selected);
                    exit=selected;
                }else selected=-1;
            }
        }
        // 路径失效后清掉旧目标，防止继续向已不可达的出口移动。
        if(selected<0){
            crowd.Load.Reserve(Id,-1);
            failed++;State="no_path";exit=-1;
            if(nav.hasPath)nav.ResetPath();
        }else{
            failed=0;
            if(GameSettings.Balanced)lastPressure=crowd.Load.Cost(exit,Id);
        }
        // 失败次数越多重试间隔越长，编号偏移使乘客错开寻路帧。
        retry=(failed>0?Mathf.Min(15,2+failed):5)+(Id%11)*.11f;
    }
    // 将乘梯拆成水平入口、倾斜梯段和水平出口，避免沿直线穿过平台。
    // Unity's default straight link interpolation cuts through the lower landing.
    // Follow the level approach, the moving flight and the level departure in order.
    bool riding;
    Vector3 entry;
    bool approaching,waitingEntry;
    float merging;
    Vector3 lower,upper,finish;
    bool WaitAtGate(){
        if(riding||!crowd.Passage.Controlled(nav,out bool crossing))return false;
        if(!crossing)Wait+=Time.deltaTime;
        State=crossing?"moving":"queue";
        SetSpeed(crossing?nav.speed:0);
        return true;
    }

    // 导航可能在排队制动生效的同一帧绑定到连接。原地重新绑定到下平台，
    // 保留侧移空间和任务目标，不调用会自动送到对岸的 ResetPath。
    void RecoverQueue(){
        if(!nav.isOnOffMeshLink)return;
        Vector3 p=nav.transform.position;
        if(!NavMesh.SamplePosition(p,out var hit,.38f,nav.areaMask)||Mathf.Abs(hit.position.y-p.y)>.25f)return;
        nav.enabled=false;
        nav.transform.position=hit.position;
        nav.enabled=true;
        if(!nav.isOnNavMesh)return;
        crowd.Passage.Configure(nav,Id);
        nav.isStopped=true;retry=0;
    }
    bool Convey(){
        if(!riding){
            if(waitingEntry){
                if(nav.isOnOffMeshLink)RecoverQueue();
                if(crowd.Escalators.AdmissionPending(entry)){
                    Wait+=Time.deltaTime;State="queue";SetSpeed(0);return true;
                }
                waitingEntry=false;nav.isStopped=false;
            }
            if(crowd.OpenEscalators==0||nav.pathPending)return false;
            bool crossing=nav.isOnOffMeshLink;
            if(!crossing&&!nav.hasPath)return false;
            var link=crossing?nav.currentOffMeshLinkData:nav.nextOffMeshLinkData;
            float distance=(link.startPos-nav.transform.position).sqrMagnitude;
            if(!crossing&&(!link.valid||distance>2.89f))return false;
            if(!crowd.Escalators.Flight(link.startPos,link.endPos,out lower,out upper))return false;
            // 代理在连接点外侧就能申请名额，避免多人争占同一个网格端点。
            // 还未轮到的乘客留在可避让区域，保留局部寻路能力。
            if(!crossing&&crowd.Escalators.AdmissionPending(link.startPos)){
                // 只在有明确结束时刻的登梯间隔内制动，避免排队者互相等待。
                entry=link.startPos;
                waitingEntry=true;nav.isStopped=true;
                Wait+=Time.deltaTime;State="queue";SetSpeed(0);return true;
            }
            if(!crossing&&distance>1.38f)return false;
            if(crossing)nav.autoTraverseOffMeshLink=false;
            if(!crowd.Escalators.Admit(link.startPos,this,crowd)){
                // 接驳段或出口仍被占用时，在连接外制动，下一帧重新核对队首。
                entry=link.startPos;waitingEntry=true;
                if(crossing)RecoverQueue();
                else nav.isStopped=true;
                Wait+=Time.deltaTime;State="queue";SetSpeed(0);return true;
            }
            riding=true;
            // 在踏入入口两侧挡板之前先走到中线，不沿斜线穿过端板。
            entry=new Vector3(lower.x,link.startPos.y,Mathf.Min(link.startPos.z,lower.z-1.48f));
            approaching=true;
            finish=link.endPos;
            crowd.EscalatorTrips++;
        }
        var p=nav.transform.position;
        State="escalator";SetSpeed(0);
        if(crowd.Escalators.Suspended){Wait+=Time.deltaTime;State="queue";return true;}

        // A Unity off-mesh link accepts only one automatic rider at a time.
        // Release its reservation on boarding and follow the belt until disembarking.
        // 登梯后暂时关闭代理，由分段位移接管，抵达出口后重新计算路径。
        if(nav.enabled){nav.enabled=false;nav.transform.rotation=Quaternion.LookRotation(Vector3.forward);}
        if(approaching){
            if(p.z>entry.z&&Mathf.Abs(p.x-entry.x)<.07f)approaching=false;
            if((p-entry).sqrMagnitude<.0005f)approaching=false;
        }
        Vector3 target=approaching?entry:p.z<lower.z-.001f?lower:p.z<upper.z-.001f?upper:finish;
        float v=target==upper?crowd.Escalators.stepSpeed:InitialSpeed;
        Vector3 next=Vector3.MoveTowards(p,target,v*Time.deltaTime);
        // 先到的过闸者可能仍在侧移，按闸道实际占用预判，不等身体接触后才制动。
        if(target==finish&&(finish-next).sqrMagnitude<1.21f&&
            (crowd.Passage.TransferOccupied(nav,p,next)||(merging<2.4f&&crowd.Passage.TurningAhead(finish)))){
            merging+=Time.deltaTime;
            Wait+=Time.deltaTime;State="queue";return true;
        }
        // 在同一梯段上，玩家也占据输送空间。后方乘客要随前方乘客减速。
        var flow=crowd.Flow;
        if(flow.PlayerPresent&&!flow.PlayerArrived){
            var pc=flow.player.transform.position;
            if(Vector3.Dot(pc-p,target-p)>0&&(pc-next).sqrMagnitude<.47f){
                Wait+=Time.deltaTime;State="queue";return true;
            }
        }
        // 只等待前方乘客，防止梯上人员互相等待。
        foreach(var a in crowd.ActiveAgents){
            if(a==this)continue;
            // 已取得名额的人沿中心线前进，入口处的其他步行者由候梯线约束。
            if(a.Navigation.enabled&&p.z<lower.z)continue;
            Vector3 ahead=a.transform.position-p;
            float gap=nav.radius>.36f||a.Navigation.radius>.36f?.84f:.71f;
            if(Vector3.Dot(ahead,target-p)>0&&(a.transform.position-next).sqrMagnitude<gap*gap){
                Wait+=Time.deltaTime;State="queue";return true;
            }
        }
        nav.transform.position=next;
        if((nav.transform.position-finish).sqrMagnitude<.0005f){
            nav.enabled=true;crowd.Passage.Configure(nav,Id);riding=false;merging=0;
            retry=0;
            if(nav.isOnNavMesh)Plan();
            checkpoint=nav.transform.position;idle=0;
        }
        return true;
    }
    // 同一出口的有效路径复用到到达、封控或卡住。多出口时按队列变化分批复核。
    float lastPressure,holdUntil;
    bool NeedReview()
    {
        if(!GameSettings.Balanced||GameSettings.Exit>=0||nav.remainingDistance<=10)return false;
        float pressure=crowd.Load.Cost(exit,Id);
        // 负载突增时错峰复查。已进入出口附近或刚完成改道时保持方向。
        if(crowd.Seconds>=holdUntil&&(pressure>=lastPressure+2f||pressure>9f&&idle>1.25f))return true;
        retry=2f+(Id%11)*.12f;
        return false;
    }

    // 已在运行梯段上的乘客不再回到底端排队。
    internal void ContinueUp(RiderRescue.DeviceInfo device)
    {
        lower=device.lower;
        upper=device.upper;
        finish=device.exit;
        riding=true;
        delay=0;
        State="escalator";
        previous=checkpoint=transform.position;
        crowd.EscalatorTrips++;
    }

    internal void Assist(Vector3 position,bool walking)
    {
        nav.transform.position=position;
        State=walking?"assisted":"rescue";
        SetSpeed(walking?.85f:0);
    }

    internal void WaitForRescue(Vector3 position)
    {
        nav.enabled=false;
        nav.transform.position=position;
        State="rescue";
    }

    // 协助离梯不是步行，重置位移基准，避免把转移距离计入自主行走里程。
    internal bool LeaveEquipment(Vector3 position)
    {
        var old=nav.transform.position;
        nav.transform.position=position;
        nav.enabled=true;
        if(!nav.isOnNavMesh){
            nav.enabled=false;
            nav.transform.position=old;
            return false;
        }
        State="waiting";
        previous=checkpoint=transform.position;
        return true;
    }

    // 放行和个人反应时间都满足后才更新步行、乘梯或到达状态。
    int revision;
    float freeSpeed;
    void Update()
    {
        if(!crowd.AlarmTriggered||crowd.PastLimit||crowd.Flow.IsFinished||State=="rescue"||State=="assisted"||Time.timeScale==0||crowd.Seconds<delay)return;
        if(!riding&&!nav.isOnNavMesh){State="off_mesh";SetSpeed(0);return;}
        var p=transform.position;
        float delta=Time.deltaTime;
        var response=crowd.Response;
        if(response.Enabled){
            var m=response.Get(Id);
            if(!riding&&m.requested&&!m.contact){
                State="help";Wait+=delta;SetSpeed(0);return;
            }
            if(!riding&&!nav.isOnOffMeshLink){
                if(revision!=response.Revision){
                    revision=response.Revision;retry=0;
                    if(waitingEntry){nav.isStopped=false;waitingEntry=false;}
                    if(exit>=0&&!GameSettings.IsOpen(exit)&&nav.hasPath)nav.ResetPath();
                }
                if(GameSettings.Mask==0){
                    if(nav.hasPath)nav.ResetPath();
                    crowd.Load.Reserve(Id,-1);
                    exit=-1;State="no_path";Wait+=delta;SetSpeed(0);return;
                }
                if(m.companion&&m.companion.gameObject.activeInHierarchy){
                    if(freeSpeed==0)freeSpeed=nav.speed;
                    var other=m.companion;
                    bool ahead=(p-other.transform.position).sqrMagnitude>9f&&exit>=0&&
                        (p-crowd.Destinations[exit].position).sqrMagnitude<(other.transform.position-crowd.Destinations[exit].position).sqrMagnitude;
                    nav.speed=freeSpeed*(ahead?.55f:1f);
                    if(m.role==StationResponse.Role.Child&&other.Target>=0&&exit!=other.Target&&GameSettings.IsOpen(other.Target)&&!nav.pathPending)
                        retry=Mathf.Min(retry,.4f);
                }else if(freeSpeed>0)nav.speed=freeSpeed;
            }
        }
        // 按实际位置变化累计路程，乘梯期间也计入移动距离。
        Travel+=Vector3.Distance(previous,p);previous=p;
        if(WaitAtGate()||Convey())return;
        float speed=nav.velocity.magnitude;
        SetSpeed(speed);
        // 到达以实际跨过的开放出口为准，目标出口另行保存。
        for(int gate=0;gate<crowd.Destinations.Length;gate++){
            if(!GameSettings.IsOpen(gate)||!RoutePolicy.Arrived(p,crowd.Destinations[gate].position))continue;
            State="arrived";crowd.OnEvacuated(this,gate);return;
        }
        // 离开半米检查范围后重置停滞时间，低速等待与原地停滞分别统计。
        if((p-checkpoint).sqrMagnitude>.25f){checkpoint=p;idle=0;}else idle+=delta;
        if(speed<.12f&&exit>=0)Wait+=delta;
        State=exit<0?"planning":idle>10?"stalled":speed<.12f?"queue":"moving";
        if(failed>0)State="no_path";
        // 等待异步寻路或过连接时暂不重算，均衡模式仅在离终点较远时主动改道。
        if(nav.pathPending||nav.isOnOffMeshLink)return;
        retry-=delta;
        if(retry<=0){
            bool invalid=exit<0||!GameSettings.IsOpen(exit)||!nav.hasPath||nav.isPathStale||
                         nav.pathStatus!=NavMeshPathStatus.PathComplete||idle>3;
            var partner=response.Get(Id);
            if(idle>=10f)crowd.Passage.Reselect(nav,Id);
            if(invalid||partner.role==StationResponse.Role.Child&&partner.companion&&partner.companion.Target!=exit||NeedReview())Plan();
        }
    }
}

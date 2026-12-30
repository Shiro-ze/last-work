using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// 协调乘客生成、险情触发、放行和到达登记，向界面与统计模块提供同一轮数据。
public class CrowdManager : MonoBehaviour
{
    public GameplayUI ui;
    public GameObject[] characterPrefabs;
    public RuntimeAnimatorController[] animatorControllers;
    public Transform[] spawnPointsB2,spawnPointsB1;
    public Transform elevatorPointB2,elevatorPointB1,exitPoint,pedestrianRoot;
    public int crowdSize=40,b2Count=28;
    public float alarmDelay=2.5f;
    public GameFlowManager Flow{get;private set;}
    // agents 仅保留在途乘客，下面三张到达表按相同顺序记录时间、出口和编号。
    readonly List<EvacueeAgent> agents=new List<EvacueeAgent>();
    readonly List<float> times=new List<float>();
    readonly List<int> exits=new List<int>();
    readonly List<int> ids=new List<int>();
    public IReadOnlyList<EvacueeAgent> ActiveAgents=>agents;
    public IReadOnlyList<float> ArrivalTimes=>times;
    public IReadOnlyList<int> ArrivalExits=>exits;
    public IReadOnlyList<int> ArrivalIds=>ids;
    public ExperimentLog Log{get;private set;}
    public int TotalCrowd{get;private set;}
    public int EvacuatedCrowd=>times.Count;
    public int RemainingCrowd=>agents.Count;
    public EscalatorSystem Escalators{get;private set;}
    public int OpenEscalators=>Escalators?Escalators.OpenCount:0;
    public int EscalatorTrips{get;internal set;}
    // AlarmTriggered 在确认开始转移时置位，答题阶段 Seconds 仍为零。
    public bool AlarmTriggered{get;private set;}
    public float CrowdFinishedTime{get;private set;}=-1;
    double start;
    float ready;
    public int LimitSeconds {get;private set;}
    public readonly RiderRescue Rescue=new RiderRescue();
    // 游戏时钟随暂停和倍速变化。跨过截止时刻的下一帧不能再登记到达。
    public bool PastLimit=>AlarmTriggered&&Time.timeAsDouble-start>LimitSeconds+0.00001;
    public float SampleSeconds=>PastLimit&&Flow.Routes!=null?Flow.Routes.LastValidTime:Seconds;
    public float Seconds=>AlarmTriggered?Mathf.Min((float)(Time.timeAsDouble-start),LimitSeconds):0;
    public Transform[] Destinations{get;private set;}
    readonly List<Vector3> starts=new List<Vector3>();
    // 从编辑器单独进入车站时也要先同步车站编号。
    internal PassageControl Passage {get;private set;}
    FareGateRow[] gateRows;
    internal ExitLoad Load {get;private set;}
    public CrowdSpacing Spacing {get;private set;}
    public StationResponse Response {get;private set;}
    void OnDestroy(){GameSettings.BlockedMask=0;}
    void Awake(){GameSettings.BlockedMask=0;GameSettings.SyncScene();}
    // 按当前参数分配两组出生点，人数以成功加入导航的人数为准。
    void Start()
    {
        Flow=FindObjectOfType<GameFlowManager>();
        Destinations=Flow.exitPoints.Length>0?Flow.exitPoints:new[]{exitPoint};
        gateRows=FindObjectsOfType<FareGateRow>();
        crowdSize=GameSettings.Count;b2Count=Mathf.RoundToInt(crowdSize*.7f);
        // 只在生成过程中使用本轮种子，结束后恢复 Unity 原有的全局随机状态。
        Log=new ExperimentLog(this);var state=Random.state;
        Random.InitState(GameSettings.Seed);
        for(int i=0;i<crowdSize;i++)Spawn(i);
        Random.state=state;
        TotalCrowd=agents.Count;
        Spacing=gameObject.AddComponent<CrowdSpacing>();
        if(Flow.player)Flow.player.Crowd=this;
        Response=new StationResponse(this);
        Spacing.Init(this);
        Load=new ExitLoad(this);
        Passage=new PassageControl(this);
        if(TotalCrowd!=crowdSize){Debug.LogError("无法放置所有乘客 "+TotalCrowd+"/"+crowdSize);if(ui)ui.FlashWarning("乘客生成不足，当前轮次将标记为无效",8);}
        UpdateHud();
    }
    // 采样点必须靠近指定楼面，并与已放置乘客和玩家保持间距。
    internal bool ClearOfGate(Vector3 pos){
        foreach(var row in gateRows){
            Vector3 d=pos-row.transform.position;
            if(Mathf.Abs(d.y)<.65f&&Mathf.Abs(d.x)<row.Edge+.5f&&Mathf.Abs(d.z)<1.68f)return false;
        }
        return true;
    }
    bool ValidStart(Vector3 pos,out Vector3 result)
    {
        result=pos;
        if(!NavMesh.SamplePosition(pos,out var hit,1.3f,NavMesh.AllAreas)||Mathf.Abs(hit.position.y-pos.y)>.42f)return false;
        if(!ClearOfGate(hit.position)){
            var safe=hit.position;
            foreach(var row in gateRows){
                var d=safe-row.transform.position;
                if(Mathf.Abs(d.y)<.65f&&Mathf.Abs(d.z)<1.69f)
                    safe.z=row.transform.position.z+Mathf.Sign(d.z)*1.78f;
            }
            if(!NavMesh.SamplePosition(safe,out hit,.2f,NavMesh.AllAreas)||!ClearOfGate(hit.position))return false;
        }
        foreach(var v in starts)if((v-hit.position).sqrMagnitude<.54f)return false;
        if((hit.position-Flow.player.transform.position).sqrMagnitude<1.3f)return false;
        result=hit.position;return true;
    }
    // 按乘客编号分配出生区域，在尝试次数内寻找可站立的导航网格位置。
    void Spawn(int i)
    {
        bool lower=i<b2Count;
        var pts=lower?spawnPointsB2:spawnPointsB1;
        if(pts.Length==0||characterPrefabs.Length==0)return;
        Vector3 pos=Vector3.zero;
        bool found=false;
        for(int j=0;j<90&&!found;j++)
        {
            int slot=i-(lower?0:b2Count),capacity=lower?b2Count:crowdSize-b2Count;
            int idx=(i+(j/9))%pts.Length;
            // 分散模式将名额分给站台两侧的点对，避免先填满靠近一端的位置。
            if(GameSettings.Spread){
                // Rotate through both sides of each platform from end to end.
                int bands=Mathf.CeilToInt(pts.Length/2f);
                int pairs=Mathf.Min(bands,(capacity+1)/2);
                int lane=slot%2;
                int pair=Mathf.Clamp(Mathf.FloorToInt(((slot/2)%pairs+.5f)*bands/pairs),0,bands-1);
                if(lower && GameSettings.StationIndex==2 && pairs>1)
                   pair=Mathf.Clamp((pair/2)*2+(slot/2)%2,0,bands-1);
                idx=(pair*2+lane+j/9)%pts.Length;
            }
            Vector3 p=pts[idx].position;
            if(GameSettings.Spread && j<45){
                int localID=lower?i:i-b2Count;
                // Cover the length of the platform as well as both sides.
                float t=((localID/2)+.5f)/Mathf.Ceil(capacity*.5f);
                p.z=Mathf.Lerp(lower?-38f:-30f,lower?38f:29f,t);
            }
            // 首次只在锚点附近微调，失败后扩大随机搜索范围。
            float r=j==0?.19f:1.9f;
            found=ValidStart(p+new Vector3(Random.Range(-r,r),0,Random.Range(-r,r)),out pos);
        }
        if(!found)return;
        starts.Add(pos);
        var obj=Instantiate(characterPrefabs[i%characterPrefabs.Length],pos,Quaternion.Euler(0,Random.Range(0,360),0),pedestrianRoot);
        obj.name="Passenger_"+i;
        obj.transform.localScale=Vector3.one*.365f;
        // 直接检查模型根节点上的动画组件，缺失时补齐后再配置控制器。
        // Unity can return a missing-component proxy in the Editor. Use the
        // lookup result so imported FBX roots always get a real Animator.
        if(!obj.TryGetComponent<Animator>(out var animator))
            animator=obj.AddComponent<Animator>();
        animator.applyRootMotion=false;
        if(animatorControllers!=null && animatorControllers.Length>0)
        {
            var controller=animatorControllers[i%animatorControllers.Length];
            if(controller)animator.runtimeAnimatorController=controller;
        }
        // 让导航体保持世界尺度，把缩放限制在外观模型上，避免避障半径跟着缩小。
        // The visual model is scaled to 36.5%. Keep the avoidance cylinder in metres.
        var body=new GameObject("AgentBody_"+i).transform;
        body.SetParent(pedestrianRoot,false);
        body.SetPositionAndRotation(pos,obj.transform.rotation);
        obj.transform.SetParent(body,true);
        var nav=body.gameObject.AddComponent<NavMeshAgent>();
        nav.radius=.315f;nav.height=1.65f;nav.stoppingDistance=.08f;
        nav.angularSpeed=450;nav.acceleration=6;nav.speed=Random.Range(1.25f,1.75f)*GameSettings.Pace;
        nav.avoidancePriority=45+(i*7)%11;
        nav.obstacleAvoidanceType=ObstacleAvoidanceType.HighQualityObstacleAvoidance;
        nav.autoTraverseOffMeshLink=true; // Fare links and staff-cleared uphill runs.
        // 记录初始步速和反应延迟，便于复现各乘客的出发差异。
        var agent=obj.AddComponent<EvacueeAgent>();
        float delay=Random.Range(.35f,3f);
        agent.Setup(this,animator,nav,i,delay);agents.Add(agent);
        Log.Spawn(i,pos,nav.speed,delay);
    }
    // 自动演练在等待时间到达后触发，手动漫游由外部输入触发。
    void Update()
    {
        if(!Flow||Flow.IsFinished||Time.timeScale==0)return;
        if(AlarmTriggered){Response.Update();Rescue.Retry(this);return;}
        ready+=Time.deltaTime;
        if(!GameSettings.Manual&&ready>=alarmDelay) Trigger();
    }
    // 触发时暂停直梯、检查扶梯并进入问答，此时乘客仍在等待。
    public void Trigger()
    {
        if(AlarmTriggered||!Flow||Flow.IsFinished||Time.timeScale==0)return;
        if(IncidentExercise.Pending)return;
        Log.Alarm();
        var lifts=FindObjectsOfType<ElevatorInteract>();
        foreach(var lift in lifts)lift.Suspend();
        Escalators=FindObjectOfType<EscalatorSystem>();
        // 火灾先确定烟区占地，再检查扶梯两端是否符合通行条件。
        // Reserve the smoke footprint before checking both landings; the exercise pauses this frame.
        var env=Flow.GetComponent<StationEnvironment>();
        if(GameSettings.Scenario==0)env.Release();
        if(Escalators)Escalators.PrepareEvacuation(env);
        Rescue.Prepare(this,lifts);
        foreach(var touch in FindObjectsOfType<TouchControls>())touch.FireMode();
        if(ui)ui.FireMode();
        gameObject.AddComponent<IncidentExercise>().Present(this);
    }
    // 确认放行后启动模拟时钟，同步闸机、标识、地图及导航路线。
    internal void StartMovement()
    {
        LimitSeconds=GameSettings.Limit;
        AlarmTriggered=true;start=Time.timeAsDouble;
        if(GameSettings.Scenario!=0)Flow.GetComponent<StationEnvironment>().Release();
        foreach(var row in FindObjectsOfType<FareGateRow>())row.ReleaseForEvacuation(this);
        // 同一排闸机预置了两套方向灯，放行时一并切换到疏散指示。
        var interior=GameObject.Find("StationInteriors_21");
        if(interior){
            var normal=interior.transform.Find("NormalGateSignals");
            var released=interior.transform.Find("ReleasedGateSignals");
            if(normal&&released){normal.gameObject.SetActive(false);released.gameObject.SetActive(true);}
        }
        foreach(var map in FindObjectsOfType<MiniMapUI>())map.RefreshAfterRelease();
        if(Escalators)Escalators.ClearForBoarding();
        Log.Begin();
        Flow.BeginRound();
        Log.RecordRelease();
        Response.Begin();
        Rescue.Clear(this);
        Flow.Routes.Sample();
        if(Flow.routeGuide)Flow.routeGuide.Alarm(Flow);
        if(ui){
            if(!MetroControl.IsWatching)Flow.RestoreFloor();
            ui.FlashWarning(IncidentExercise.Current.label+"   /   "+(OpenEscalators>0?"走固定楼梯或指定的疏散上行扶梯":IncidentExercise.Current.goal),4);
        }
        if(Rescue.PlayerHeld)Flow.GetComponent<MetroControl>().WatchRemainder();
        if(ui&&Rescue.Message!="")ui.FlashWarning(Rescue.Message,6);
        if(GameSettings.Scenario==0&&OpenEscalators==0)MetroControl.Say(0);
    }
    // 以成功移出在途列表为登记条件，防止同一乘客重复计数。
    public void OnEvacuated(EvacueeAgent agent,int exit)
    {
        if(Flow.IsFinished||PastLimit||!AlarmTriggered||!GameSettings.IsOpen(exit)||!agents.Remove(agent))return;
        Load.Arrive(agent.Id,exit);
        Response.Arrived(agent);Log.Arrive(agent,exit);times.Add(Seconds);exits.Add(exit);ids.Add(agent.Id);
        agent.transform.parent.gameObject.SetActive(false);Destroy(agent.transform.parent.gameObject);UpdateHud();
        // 最后一名模拟乘客到达时单独记时，玩家可能尚未到达。
        if(agents.Count==0)
        {
            CrowdFinishedTime=Seconds;
            if(ui)ui.FlashWarning(Response.Remaining>0?"乘客已全部到达，仍有 "+Response.Remaining+" 名站务在途":"所有模拟乘客均已到达出口",3);
        }
    }
    // 对外显示剩余、已到达和实际生成人数。
    internal void UpdateHud(){
        if(ui)ui.SetCrowd(RemainingCrowd,EvacuatedCrowd,TotalCrowd,Response.Evacuated,Response.workers.Count);
    }
}


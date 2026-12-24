using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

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
    public bool AlarmTriggered{get;private set;}
    public float CrowdFinishedTime{get;private set;}=-1;
    float start,ready;
    public float Seconds=>AlarmTriggered?Time.time-start:0;
    public Transform[] Destinations{get;private set;}
    readonly List<Vector3> starts=new List<Vector3>();
    void Awake(){GameSettings.SyncScene();}
    void Start()
    {
        Flow=FindObjectOfType<GameFlowManager>();
        Destinations=Flow.exitPoints.Length>0?Flow.exitPoints:new[]{exitPoint};
        crowdSize=GameSettings.Count;b2Count=Mathf.RoundToInt(crowdSize*.7f);
        Log=new ExperimentLog(this);var state=Random.state;
        Random.InitState(GameSettings.Seed);
        for(int i=0;i<crowdSize;i++)Spawn(i);
        Random.state=state;
        TotalCrowd=agents.Count;
        if(TotalCrowd!=crowdSize){Debug.LogError("无法放置所有乘客 "+TotalCrowd+"/"+crowdSize);if(ui)ui.FlashWarning("乘客生成不足，当前轮次将标记为无效",8);}
        UpdateHud();
    }
    bool ValidStart(Vector3 pos,out Vector3 result)
    {
        result=pos;
        if(!NavMesh.SamplePosition(pos,out var hit,1.3f,NavMesh.AllAreas)||Mathf.Abs(hit.position.y-pos.y)>.42f)return false;
        foreach(var v in starts)if((v-hit.position).sqrMagnitude<.54f)return false;
        if((hit.position-Flow.player.transform.position).sqrMagnitude<1.3f)return false;
        result=hit.position;return true;
    }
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
            float r=j==0?.19f:1.9f;
            found=ValidStart(p+new Vector3(Random.Range(-r,r),0,Random.Range(-r,r)),out pos);
        }
        if(!found)return;
        starts.Add(pos);
        var obj=Instantiate(characterPrefabs[i%characterPrefabs.Length],pos,Quaternion.Euler(0,Random.Range(0,360),0),pedestrianRoot);
        obj.name="Passenger_"+i;
        obj.transform.localScale=Vector3.one*.365f;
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
        nav.autoTraverseOffMeshLink=true; // Only fare lanes use active, level one-way links.
        var agent=obj.AddComponent<EvacueeAgent>();
        float delay=Random.Range(.35f,3f);
        agent.Setup(this,animator,nav,i,delay);agents.Add(agent);
        Log.Spawn(i,pos,nav.speed,delay);
    }
    void Update()
    {
        if(!Flow||Flow.IsFinished||AlarmTriggered||Time.timeScale==0)return;
        ready+=Time.deltaTime;
        if(!GameSettings.Manual&&ready>=alarmDelay) Trigger();
    }
    public void Trigger()
    {
        if(AlarmTriggered||!Flow||Flow.IsFinished||Time.timeScale==0)return;
        if(IncidentExercise.Pending)return;
        Log.Alarm();foreach(var es in FindObjectsOfType<EscalatorSystem>())es.Suspend(Flow.player);
        foreach(var touch in FindObjectsOfType<TouchControls>())touch.FireMode();
        if(ui)ui.FireMode();
        gameObject.AddComponent<IncidentExercise>().Present(this);
    }
    internal void StartMovement()
    {
        AlarmTriggered=true;start=Time.time;
        Flow.GetComponent<StationEnvironment>().Release();
        Log.Begin();
        if(Flow.routeGuide)Flow.routeGuide.Alarm(Flow);
        if(ui){
            if(!MetroControl.IsWatching)Flow.RestoreFloor();
            ui.FlashWarning(IncidentExercise.Current.label+"   /   "+IncidentExercise.Current.goal,4);
        }
        if(GameSettings.Scenario==0)MetroControl.Say(0);
    }
    public void OnEvacuated(EvacueeAgent agent,int exit)
    {
        if(Flow.IsFinished||!AlarmTriggered||!GameSettings.IsOpen(exit)||!agents.Remove(agent))return;
        Log.Arrive(agent,exit);times.Add(Seconds);exits.Add(exit);ids.Add(agent.Id);
        agent.transform.parent.gameObject.SetActive(false);Destroy(agent.transform.parent.gameObject);UpdateHud();
        if(agents.Count==0)
        {
            CrowdFinishedTime=Seconds;
            if(ui)ui.FlashWarning("所有模拟乘客均已到达出口",3);
        }
    }
    void UpdateHud(){if(ui)ui.SetCrowd(RemainingCrowd,EvacuatedCrowd,TotalCrowd);}
}


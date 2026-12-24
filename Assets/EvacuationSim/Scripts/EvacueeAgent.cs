using UnityEngine;
using UnityEngine.AI;

// Each passenger selects the shortest complete route among the open exits.
// The walkable navmesh continues across the stair flights.
public class EvacueeAgent:MonoBehaviour
{
    NavMeshAgent nav;
    Animator anim;
    static readonly int SpeedId=Animator.StringToHash("Speed");
    CrowdManager crowd;
    int exit=-1;
    float delay,retry;
    public int Id{get;private set;}
    public void Setup(CrowdManager c,Animator a,NavMeshAgent n,int id,float reaction)
    {
        crowd=c;nav=n;Id=id;delay=reaction;previous=checkpoint=transform.position;InitialSpeed=n.speed;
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
    void SetSpeed(float value)
    {
        if(anim && anim.isActiveAndEnabled && anim.runtimeAnimatorController)
            anim.SetFloat(SpeedId,value);
    }
    public int Target => exit;
    public string State {get;private set;}="waiting";
    public int Changes{get;private set;}
    public float Travel{get;private set;}
    public float Wait{get;private set;}
    public float InitialSpeed{get;private set;}
    Vector3 previous,checkpoint;
    float idle;
    int failed;
    void Plan()
    {
        int selected=RoutePolicy.Choose(crowd,transform.position,nav,exit,Id,out var dest,out _,true);
        if(selected>=0){
            if(selected!=exit||!nav.hasPath||idle>=4||nav.pathStatus!=NavMeshPathStatus.PathComplete){
                if(nav.SetDestination(dest)){
                    if(exit>=0&&selected!=exit)Changes++;
                    exit=selected;
                }else selected=-1;
            }
        }
        if(selected<0){
            failed++;State="no_path";exit=-1;
            if(nav.hasPath)nav.ResetPath();
        }else failed=0;
        retry=(failed>0?Mathf.Min(15,2+failed):5)+(Id%11)*.11f;
    }
    void Update()
    {
        if(!crowd.AlarmTriggered||crowd.Flow.IsFinished||Time.timeScale==0||crowd.Seconds<delay)return;
        if(!nav.isOnNavMesh){State="off_mesh";SetSpeed(0);return;}
        var p=transform.position;
        float delta=Time.deltaTime;
        Travel+=Vector3.Distance(previous,p);previous=p;
        float speed=nav.velocity.magnitude;
        SetSpeed(speed);
        if(exit>=0 && RoutePolicy.Arrived(p,crowd.Destinations[exit].position)){
            State="arrived"; crowd.OnEvacuated(this,exit);return;
        }
        if((p-checkpoint).sqrMagnitude>.25f){checkpoint=p;idle=0;}else idle+=delta;
        if(speed<.12f&&exit>=0)Wait+=delta;
        State=exit<0?"planning":idle>10?"stalled":speed<.12f?"queue":"moving";
        if(failed>0)State="no_path";
        if(nav.pathPending||nav.isOnOffMeshLink)return;
        retry-=delta;
        if(retry<=0&&(exit<0||!nav.hasPath||nav.pathStatus!=NavMeshPathStatus.PathComplete||idle>3||
            (GameSettings.Balanced&&nav.remainingDistance>10)))Plan();
    }
}

using UnityEngine;
using UnityEngine.AI;

// 为赶往求助点的站务临时腾出通道。只对前方的对向人流和排队者给出短距离侧移，
// 跳过在设备上、闸道中、求助中、已经接应的特殊乘客以及玩家。
internal sealed class ResponseCorridor
{
    struct Yield {
        public float until;
        public Vector3 side;
        public int worker;
    }
    readonly Yield[] states;
    readonly CrowdManager crowd;
    internal int Count {get;private set;}
    internal float Metres {get;private set;}
    internal ResponseCorridor(CrowdManager c){
        crowd=c;states=new Yield[GameSettings.Count];
    }
    static float Available(NavMeshAgent nav,Vector3 p,Vector3 dir){
        const float look=.43f;
        if(!nav.Raycast(p+dir*look,out var hit))return look;
        return Mathf.Max(0,Vector3.Distance(hit.position,p)-.045f);
    }
    // 在求助点附近先分出一条纵列。只在双侧都能看见边界的狭窄直道内生效，
    // 以同一条通道壁确定方向，避免每个角色朝不同的近侧移动。
    static bool Narrow(NavMeshAgent n,Vector3 heading,out Vector3 right){
        right=Vector3.Cross(Vector3.up,heading);
        var p=n.nextPosition;
        if(!n.Raycast(p+right*1.15f,out var r)||!n.Raycast(p-right*1.15f,out var l))return false;
        if((r.position-l.position).sqrMagnitude>1.12f)return false;
        var normal=r.normal;normal.y=0;
        if(normal.sqrMagnitude<.1f)return false;
        normal.Normalize();
        if(Mathf.Abs(Vector3.Dot(normal,right))<.77f)return false;
        right=Vector3.Dot(normal,right)<0?-normal:normal;
        return true;
    }
    bool QueueForAid(NavMeshAgent n){
        Vector3 p=n.nextPosition;
        foreach(var w in crowd.Response.workers){
            var j=w.job;
            if(j==null||j.contact||!j.person||w.Safe)continue;
            var dest=j.person.transform.position;
            var d=dest-p;
            if(d.sqrMagnitude>24f||Mathf.Abs(d.y)>.45f||!crowd.ClearOfGate(p))continue;
            d.y=0;
            if(d.sqrMagnitude<.12f||n.Raycast(dest,out _))continue;
            Vector3 f=d.normalized;
            if(!Narrow(n,f,out var side))continue;
            // 只把走向求助点的队列靠边，不拦截背向离开者和正在使用设备的人。
            var travel=n.steeringTarget-p;
            if(Vector3.Dot(travel,f)<-.05f)continue;
            float dt=Time.deltaTime;
            float step=Mathf.Min(.042f,dt*1.9f);
            n.Move(side*step);
            var along=Vector3.Cross(side,Vector3.up);
            // 预留站务弯腰会合所需的净空，防止后排挤到受助者脚边。
            if(Vector3.Dot(along,d)<.99f)n.Move(-along*step);
            return true;
        }
        return false;
    }
    internal bool NeedsLane(StationResponse.Worker w){
        var j=w.job;
        if(w.Safe||j==null||!j.person||j.contact)return false;
        var n=w.nav;
        if(!n.isActiveAndEnabled||!n.isOnNavMesh||n.isOnOffMeshLink||n.isStopped||n.pathPending)return false;
        var dest=j.person.transform.position;
        return (dest-n.transform.position).sqrMagnitude<25f&&Mathf.Abs(dest.y-n.transform.position.y)<.55f&&
            crowd.ClearOfGate(n.transform.position)&&!n.Raycast(dest,out _);
    }
    // 队列靠右，接应人员使用对侧。横向修正按实际帧长限速，随后仍由轮廓求解。
    internal void OpenLane(){
        foreach(var w in crowd.Response.workers){
            if(!NeedsLane(w))continue;
            var n=w.nav;
            Vector3 d=w.job.person.transform.position-n.nextPosition;d.y=0;
            if(d.sqrMagnitude<.25f||!Narrow(n,d.normalized,out var side))continue;
            var step=Mathf.Min(.05f,Time.deltaTime*1.9f);
            n.Move(-side*step);
        }
    }
    internal void Step(EvacueeAgent a){
        var nav=a.Navigation;
        if(!nav.isActiveAndEnabled||!nav.isOnNavMesh||nav.isOnOffMeshLink||!nav.hasPath||
            nav.pathPending||nav.isStopped||a.State=="help"||a.State=="waiting"||
            crowd.Response.Get(a.Id).requested)return;
        if(QueueForAid(nav))return;
        var p=nav.transform.position;
        ref Yield state=ref states[a.Id];
        float now=crowd.Seconds,nearest=3.1f,room=0;
        Vector3 right=Vector3.zero;
        int chosen=0;
        foreach(var w in crowd.Response.workers){
            if(w.Safe||w.job==null||w.job.contact)continue;
            var n=w.nav;
            if(!n.isOnNavMesh||n.isOnOffMeshLink||!n.hasPath||n.pathPending)continue;
            var relative=p-n.transform.position;
            if(Mathf.Abs(relative.y)>.62f||relative.sqrMagnitude>9.6f)continue;
            Vector3 ahead=n.steeringTarget-n.transform.position;
            ahead.y=0;
            float horizon=ahead.magnitude;
            if(horizon<.35f)continue;
            ahead/=horizon;
            float distance=Vector3.Dot(relative,ahead);
            if(distance<.12f||distance>Mathf.Min(2.9f,horizon+.12f)||distance>=nearest)continue;
            if(Vector3.Dot(nav.velocity,ahead)>.34f)continue;
            var axis=Vector3.Cross(Vector3.up,ahead);
            float offset=Vector3.Dot(relative,axis);
            float need=nav.radius+n.radius+.15f-Mathf.Abs(offset);
            if(need<.03f||n.Raycast(p,out _))continue;
            nearest=distance;room=need;chosen=w.id;
            right=axis*(offset>=0?1:-1);
        }
        if(chosen==0)return;
        bool ongoing=state.worker==chosen&&state.until>=now;
        if(ongoing&&Vector3.Dot(state.side,right)<-.25f)right=-right;
        float space=Available(nav,p,right);
        if(space<.06f&&!ongoing&&room>.55f){
            right=-right;space=Available(nav,p,right);
        }
        if(space<.045f)return;
        var step=right*Mathf.Min(Mathf.Min(room,space),Mathf.Min(.072f,Time.deltaTime*.62f));
        var before=nav.nextPosition;
        nav.Move(step);
        float moved=Vector3.Dot(nav.nextPosition-before,right);
        if(moved<=0)return;
        if(!ongoing){
            Count++;
            crowd.Log.LogEvent("yield_to_staff_"+chosen,a.Id);
        }
        Metres+=moved;
        state=new Yield{until=now+.75f,side=right,worker=chosen};
    }
}

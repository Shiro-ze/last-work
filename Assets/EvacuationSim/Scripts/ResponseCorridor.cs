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
    internal void Step(EvacueeAgent a){
        var nav=a.Navigation;
        if(!nav.isActiveAndEnabled||!nav.isOnNavMesh||nav.isOnOffMeshLink||!nav.hasPath||
            nav.pathPending||nav.isStopped||a.State=="help"||a.State=="waiting"||
            crowd.Response.Get(a.Id).requested)return;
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

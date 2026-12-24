using UnityEngine;
using UnityEngine.AI;
using System.Globalization;
using System.Text;

// Distance in metres. Balanced mode converts it to seconds and adds a queue estimate.
public static class RoutePolicy
{
    public const float Limit=600;
    public static bool Arrived(Vector3 p,Vector3 gate)
    {
        float z=(p.z-gate.z)*Mathf.Sign(gate.z);
        return Mathf.Abs(p.y-gate.y)<.75f && Mathf.Abs(p.x-gate.x)<2.42f && z>=-.32f && z<2;
    }
    public static int Choose(CrowdManager c,Vector3 origin,NavMeshAgent nav,int current,int id,
        out Vector3 goal,out Vector3[] best,bool record)
    {
        best=null;goal=origin;
        NavMeshHit from;
        if(!NavMesh.SamplePosition(origin,out from,1.35f,NavMesh.AllAreas)||Mathf.Abs(from.position.y-origin.y)>.6f)return -1;
        var path=new NavMeshPath();
        float cost=float.MaxValue; int result=-1;
        var distances=record?new StringBuilder():null;
        for(int j=0;j<c.Destinations.Length;j++){
            int k=(j+(id<0?0:(id+GameSettings.Seed)%c.Destinations.Length))%c.Destinations.Length;
            if(!GameSettings.IsOpen(k))continue;
            var gate=c.Destinations[k].position;
            if(!NavMesh.SamplePosition(gate,out var hit,.75f,NavMesh.AllAreas))continue;
            bool complete=nav?nav.CalculatePath(hit.position,path):NavMesh.CalculatePath(from.position,hit.position,NavMesh.AllAreas,path);
            if(!complete||path.status!=NavMeshPathStatus.PathComplete)continue;
            var pts=path.corners;
            float length=0;for(int n=1;n<pts.Length;n++)length+=Vector3.Distance(pts[n-1],pts[n]);
            float score=length;
            if(GameSettings.Balanced){
                score=length/(nav?Mathf.Max(.6f,nav.speed):1.5f)+c.Log.QueueCost(k,id);
                if(k!=current&&current>=0)score+=4f; // Avoid repeated switching over small changes.
            }
            if(record)distances.Append((char)(65+k)).Append('=').Append(length.ToString("F2",CultureInfo.InvariantCulture)).Append('|');
            if(score+.001f>=cost)continue;
            cost=score;result=k;goal=hit.position;best=pts;
        }
        if(record)c.Log.Route(id,current,result,distances.ToString());
        return result;
    }
}
using UnityEngine;
using UnityEngine.AI;
using System.Globalization;
using System.Text;

// 玩家与模拟乘客共用出口到达判定和路径选择，出口索引从 0 开始。
// Distance in metres. Balanced mode converts it to seconds and adds a queue estimate.
public static class RoutePolicy
{
    // 演练截止时间以模拟秒计。
    public static float Limit=>GameSettings.Limit;
    // 将两端出口的纵向坐标统一为向外为正，再校验高度、横向宽度和过门范围。
    public static bool Arrived(Vector3 p,Vector3 gate)
    {
        float z=(p.z-gate.z)*Mathf.Sign(gate.z);
        return Mathf.Abs(p.y-gate.y)<.75f && Mathf.Abs(p.x-gate.x)<2.42f && z>=-.32f && z<2;
    }
    // 返回最佳出口、可行走终点及路径拐点，找不到完整路径时返回 -1。
    public static int Choose(CrowdManager c,Vector3 origin,NavMeshAgent nav,int current,int id,
        out Vector3 goal,out Vector3[] best,bool record)
    {
        best=null;goal=origin;
        NavMeshHit from;
        // 限制投影的高度差，避免在上下重叠的楼层间错误吸附。
        if(!NavMesh.SamplePosition(origin,out from,1.35f,NavMesh.AllAreas)||Mathf.Abs(from.position.y-origin.y)>.6f)return -1;
        var path=new NavMeshPath();
        float cost=float.MaxValue; int result=-1;
        var distances=record?new StringBuilder():null;
        for(int j=0;j<c.Destinations.Length;j++){
            // 按乘客编号和种子轮换候选顺序，让等长路线的选择可复现。
            int k=(j+(id<0?0:(id+GameSettings.Seed)%c.Destinations.Length))%c.Destinations.Length;
            if(!GameSettings.IsOpen(k))continue;
            var gate=c.Destinations[k].position;
            if(!NavMesh.SamplePosition(gate,out var hit,.75f,NavMesh.AllAreas))continue;
            // 乘客使用自身代理的通行设置，未提供代理时直接从采样点计算路径。
            bool complete=nav?nav.CalculatePath(hit.position,path):NavMesh.CalculatePath(from.position,hit.position,NavMesh.AllAreas,path);
            if(!complete||path.status!=NavMeshPathStatus.PathComplete)continue;
            // 累加三维折线长度，计入跨层楼梯的实际行走距离。
            var pts=path.corners;
            float length=0;for(int n=1;n<pts.Length;n++)length+=Vector3.Distance(pts[n-1],pts[n]);
            float score=length;
            // 均衡模式把距离换算为行走秒数，再累加排队时间和换口代价。
            if(GameSettings.Balanced){
                score=length/(nav?Mathf.Max(.6f,nav.speed):1.5f)+c.Log.QueueCost(k,id);
                if(k!=current&&current>=0)score+=4f; // Avoid repeated switching over small changes.
            }
            // 记录各候选路线的米数，便于事后核对选路依据。
            if(id>=0&&c.Response!=null){
                var m=c.Response.Get(id);
                if(m.role==StationResponse.Role.Child&&m.companion&&m.companion.Target>=0&&
                    GameSettings.IsOpen(m.companion.Target)&&k!=m.companion.Target)score+=1000;
            }
            if(record)distances.Append((char)(65+k)).Append('=').Append(length.ToString("F2",CultureInfo.InvariantCulture)).Append('|');
            if(score+.001f>=cost)continue;
            cost=score;result=k;goal=hit.position;best=pts;
        }
        if(record)c.Log.Route(id,current,result,distances.ToString());
        return result;
    }
}
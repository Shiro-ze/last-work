using UnityEngine;
using UnityEngine.AI;

// 同一排闸机同时约束玩家位移和乘客导航，方向以站厅中心为参照。
// One continuous paid/unpaid boundary. Each crossing link follows the direction on the signs.
[ExecuteAlways]
public sealed class FareGateRow : MonoBehaviour
{
    // 相邻通道中心距、机体尺寸和连接端点偏移均以米为单位。
    public const float Pitch = 1.90f, Width = .49f, Depth = 1.17f, Approach = 1.52f;
    public int halfCount;
    public float halfHall;
    public float Side => Mathf.Sign(transform.position.z);
    public int Count => 2 * halfCount + 1;
    public float Edge => (halfCount + .5f) * Pitch;
    // 以中间通道为零，左右使用对称的进站通道编号。
    public static bool Entry(int lane)
    {
        int a = Mathf.Abs(lane);
        return (a >= 3 && a <= 5) || a == 9 || a == 10;
    }
    public bool Released {get;private set;}
    // During a drill all flaps are free. Arrows describe organized outward flow.
    public float Direction(int lane) => !Released && Entry(lane) ? -Side : Side;
    // 放行后重建双向导航连接，标识仍引导乘客向站外移动。
    // 设备放行后，对有待援人员占据的通道暂缓建立导航连接。
    // 仅在放行时筛选，运行中不撤销已有连接，避免打断正在过闸的人。
    CrowdManager incident;
    int held;
    float nextReview;
    public void ReleaseForEvacuation(CrowdManager owner=null){
        if(Released)return;
        Released=true;
        incident=owner;
        Unregister();EnsureLinks();
    }
    // 由通道中心和通行方向推算导航连接的起止点。
    public Vector3 Center(int lane) => transform.position + Vector3.right * (lane * Pitch);
    // 沿通行方向向后退一段距离，得到通道入口侧的导航起点。
    public Vector3 From(int lane) => Center(lane) - Vector3.forward * (Direction(lane) * Approach);
    // 沿相同方向越过中心线，使导航终点落在闸机另一侧。
    public Vector3 To(int lane) => Center(lane) + Vector3.forward * (Direction(lane) * Approach);

    NavMeshLinkInstance[] links;
    // 仅在播放时自动注册，构建和检查工具也可以显式创建连接。
    void OnEnable() { if(Application.isPlaying)EnsureLinks(); }
    // 每条通道对应一条连接，有效连接已经存在时避免重复注册。
    public void EnsureLinks()
    {
        if(links!=null&&links.Length==Count)return;
        Unregister();
        links = new NavMeshLinkInstance[Count];
        for(int i=-halfCount;i<=halfCount;i++){
            if(Released&&OccupiedByWaitingPerson(i))held++;
            else Connect(i);
        }
    }
    bool OccupiedByWaitingPerson(int lane){
        if(!incident||incident.Response==null||!incident.Response.Enabled)return false;
        var center=Center(lane);
        var list=incident.ActiveAgents;
        for(int i=0;i<list.Count;i++){
            var a=list[i];
            if(!incident.Response.Get(a.Id).requested)continue;
            var delta=a.transform.position-center;
            if(Mathf.Abs(delta.x)<.78f&&Mathf.Abs(delta.z)<Approach+.72f&&Mathf.Abs(delta.y)<.85f)return true;
        }
        return false;
    }
    // 闸道按相邻三条循环分组。只改变疏散时寻路的相对代价，不限制备选闸道。
    internal const int FirstLaneArea=4, LaneGroups=3;
    void Connect(int lane){
        var data=new NavMeshLinkData {
            agentTypeID=0,area=Released?FirstLaneArea+(lane+halfCount)%LaneGroups:0,
            costModifier=Released?-1f:1f,width=0,bidirectional=Released,
            startPosition=From(lane),endPosition=To(lane)
        };
        links[lane+halfCount]=NavMesh.AddLink(data);
    }
    float[] blockedAt;
    void Update(){
        if(!incident||!incident.AlarmTriggered||incident.PastLimit||Time.time<nextReview)return;
        nextReview=Time.time+.25f;
        if(incident.Flow.IsFinished||Time.timeScale<=0)return;
        if(blockedAt==null)blockedAt=new float[Count];
        for(int j=0;j<Count;j++){
            if(!incident.Passage.BlockedByPlayer(this,j-halfCount)){blockedAt[j]=0;continue;}
            if(blockedAt[j]==0)blockedAt[j]=Time.time;
            if(Time.time-blockedAt[j]>2&&links[j].valid){
                links[j].Remove();held++;
                incident.Log.LogEvent("gate_detour",j);
            }
        }
        if(held<=0)return;
        for(int lane=-halfCount;lane<=halfCount;lane++){
            if(links[lane+halfCount].valid||blockedAt[lane+halfCount]>0||OccupiedByWaitingPerson(lane))continue;
            Connect(lane);
            if(links[lane+halfCount].valid)held--;
        }
    }
    // 禁用或重建前移除已注册的连接，避免遗留旧通行方向。
    void OnDisable(){ Unregister(); }
    // 只移除仍有效的连接，清空数组后允许下次按新方向注册。
    public void Unregister()
    {
        if(links==null)return;
        foreach(var link in links)if(link.valid)link.Remove();
        links=null;held=0;
    }

    // 计算本帧移动线段穿过闸机的位置，避免大步长越过单向限制。
    // Treat the reader centre as a one-way plane. Test the whole movement segment,
    // so a large frame step cannot skip the plane. Lateral movement stays available.
    public bool Limit(Vector3 start, ref Vector3 step, out bool entering)
    {
        entering=false;
        if(Released)return false;
        Vector3 p=start-transform.position;
        if(p.y < -.38f || p.y > 1.65f || Mathf.Abs(step.z)<.000001f)return false;
        float sign=Mathf.Sign(step.z);
        float a=p.z*sign;
        if(a>.001f || a+Mathf.Abs(step.z)<-.28f)return false;
        // 在拦截平面处插值得到横坐标，再按通道间距确定对应闸机。
        float t=Mathf.Clamp01((-.28f-a)/Mathf.Abs(step.z));
        float x=p.x+t*step.x;
        int lane=Mathf.RoundToInt(x/Pitch);
        if(Mathf.Abs(lane)<=halfCount && Direction(lane)*sign>0)return false;
        // 逆向时只截短纵向位移，保留横移以便走向正确通道。
        entering=sign!=Side;
        step.z=sign*Mathf.Max(0,-.28f-a);
        return true;
    }
}

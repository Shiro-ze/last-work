using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// 自动扶梯系统：
///   1) 让梯级（EscalatorStep）沿坡面循环滚动，做出运行效果；
///   2) 在每台扶梯坡面上生成触发区，玩家站上去会被自动送到上层/下层。
/// 运行方向由扶梯父物体名称锁定（EscalatorUp 向上、EscalatorDown 向下），
/// 避免层级遍历顺序不同导致上下行颠倒。
/// 由场景构建器挂到场景根物体上，运行期自动查找构建器生成的梯级。
/// </summary>
public class EscalatorSystem : MonoBehaviour
{
    public float stepSpeed = 0.85f;
    public float rideSpeed = 0.55f;
    public string stepNamePrefix = "EscalatorStep";

    // 每部扶梯单独保存梯级轨迹、触发区、上下平台和乘客排队时刻。
    class Group
    {
        public Vector3 origin;      // 坡面低端基准点（沿分向投影最小处）
        public Vector3 axis;        // 坡面方向（单位向量，含 y，方向已按名称锁定）
        public float length;
        public List<Transform> steps = new List<Transform>();
        public List<float> t = new List<float>();
        public List<Vector3> basePos = new List<Vector3>();
        public float offset;
        public BoxCollider zone;
        public NavMeshLinkInstance link;
        public bool open;
        public Vector3 lower,upper,entry,exit;
        public float nextSlot;
        public EvacueeAgent boarding;
        public Transform Run=>steps[0].parent;
    }

    readonly List<Group> groups = new List<Group>();

    public bool Stopped=>prepared&&OpenCount==0;
    public bool Released {get;private set;}
    public bool Suspended {get;private set;}
    // 仅供演练模拟临时停梯。保持梯段和当前乘客的相对位置，恢复时仍受原来的间距限制。
    internal bool SetSuspended(bool stop){
        if(!Released||OpenCount==0||Suspended==stop)return false;
        Suspended=stop;
        return true;
    }
    public int OpenCount {get;private set;}
    bool prepared;
    // Real certification, backup supply and operational authorization are represented
    // by the instructor's scenario option. Never infer them from a moving step.
    // 从梳齿板向外逐步寻找同层导航点，排除横向偏移过大或落入封控范围的位置。
    static bool Accessible(Vector3 comb,int direction,StationEnvironment env,out Vector3 endpoint){
        endpoint=comb;
        for(int i=0;i<7;i++){
            var p=comb+Vector3.forward*direction*(1.12f+i*.14f);
            if(!NavMesh.SamplePosition(p,out var hit,.30f,NavMesh.AllAreas))continue;
            if(Mathf.Abs(hit.position.x-comb.x)>.155f||Mathf.Abs(hit.position.y-comb.y)>.19f)continue;
            if(env.Restricted&&Mathf.Abs(env.Zone.y-p.y)<1f&&
                Mathf.Abs(env.Zone.x-p.x)<2f&&Mathf.Abs(env.Zone.z-comb.z)<4.0f)return false;
            endpoint=hit.position;return true;
        }
        return false;
    }
    // 沿梯段纵向插值求当前位置的理论高度，再检查宽度和端部余量。
    static bool Along(Group g,Vector3 p,float slack){
        if(Mathf.Abs(p.x-g.lower.x)>.69f)return false;
        float dz=g.upper.z-g.lower.z;
        float u=(p.z-g.lower.z)/dz;
        return u>=-slack&&u<=1f+slack&&Mathf.Abs(p.y-Mathf.Lerp(g.lower.y,g.upper.y,u))<.96f;
    }
    // 问答前逐部判定扶梯资格，暂时停用漫游触发器，等指令确认后再开放。
    public void PrepareEvacuation(StationEnvironment env)
    {
        if(prepared)return;
        prepared=true;
        foreach(var g in groups){
            var run=g.Run;
            var lower=run.Find("EscBottomLanding");
            var upper=run.Find("EscTopLanding");
            g.zone.enabled=false;
            if(!lower||!upper)continue;
            var forward=run.forward;
            g.lower=lower.position+forward*.60f-Vector3.up*.03f;
            g.upper=upper.position-forward*.55f+Vector3.up*.05f;
            // Only pre-designated interior runs, already ascending and clear at both ends.
            // Surface shafts, down runs, stopped equipment and all other incidents stay closed.
            // 实验开关、设备运行方向、内部梯段和两端通行检查须同时满足。
            g.open=GameSettings.AllowUp && env && env.Restricted && isActiveAndEnabled &&
                stepSpeed>0 && rideSpeed>0 && run.gameObject.activeInHierarchy &&
                run.name=="EscalatorUp" && run.parent.name.StartsWith("StairBank_") &&
                g.axis.y>.1f && g.axis.z>0 && g.upper.y<=.1f &&
                Accessible(g.lower,-1,env,out g.entry)&&Accessible(g.upper,1,env,out g.exit);
            if(g.open){
                // Reserve the uphill connection during the instructional pause. Navigation
                // and player movement are held until the explicit clearance action.
                // 只建立从低处到高处的连接，注册成功后才计入可用数量。
                g.link=NavMesh.AddLink(new NavMeshLinkData{startPosition=g.entry,endPosition=g.exit,
                    agentTypeID=0,area=GameSettings.Support.enabled?3:0,costModifier=1,width=0,bidirectional=false});
                g.open=g.link.valid;
            }
            if(g.open){OpenCount++;continue;}
            // 保留已在梯段上的乘客，接受救援指引后再核验平台和路径。
            foreach(Transform t in run)if(t.name=="EmergencyBarrier")t.gameObject.SetActive(true);
            for(int j=0;j<g.steps.Count;j++)g.steps[j].position=g.basePos[j];
        }
    }
    // 识别已在梯段的乘客。预设演练优先选择站内、符合方向条件的梯段。
    public bool FindRide(Vector3 pos,int preset,out RiderRescue.DeviceInfo device)
    {
        device=default;
        float nearest=float.MaxValue;
        foreach(var g in groups){
            if((g.upper-g.lower).sqrMagnitude<1f)continue;
            if(preset==0){
                if(!Along(g,pos,.074f))continue;
            }else if(!g.Run.parent.name.StartsWith("StairBank_")||(g.axis.y>0)!=(preset==2))continue;
            var distance=(pos-g.lower).sqrMagnitude;
            if(preset!=0&&g.open)distance-=100000;
            if(distance>=nearest)continue;
            nearest=distance;
            device=new RiderRescue.DeviceInfo{lower=g.lower,upper=g.upper,running=g.open,
                up=g.axis.y>0,exit=g.exit,run=g.Run};
        }
        return nearest<float.MaxValue;
    }

    // 确认放行后启用合格梯段的引导模式，在入口挂上疏散上行标识。
    public void ClearForBoarding(){
        if(!prepared||Released)return;
        Released=true;
        foreach(var g in groups)if(g.open){
            g.zone.enabled=true;
            g.zone.GetComponent<EscalatorRideZone>().guided=true;
            var sign=UIUtility.CreateWorldLabel("UpClearance","↑  疏散上行",g.lower+new Vector3(0,2.43f,-.32f),
                Quaternion.identity,.186f,new Color(.27f,1,.79f),960,140);
            sign.transform.SetParent(g.Run,true);
            var back=GameObject.CreatePrimitive(PrimitiveType.Cube);
            back.name="UpBoard";back.GetComponent<Collider>().enabled=false;
            back.transform.SetParent(g.Run,true);
            back.transform.position=sign.transform.position+Vector3.forward*.066f;
            back.transform.localScale=new Vector3(1.53f,.409f,.091f);
            var r=back.GetComponent<Renderer>();
            r.sharedMaterial=g.steps[0].GetComponent<Renderer>().sharedMaterial;
            var mp=new MaterialPropertyBlock();mp.SetColor("_Color",new Color(.012f,.1f,.09f));r.SetPropertyBlock(mp);
        }
    }
    // 销毁系统时注销运行中创建的导航连接。
    void OnDestroy(){
        foreach(var g in groups)if(g.link.valid)g.link.Remove();
    }
    // 判断当前位置是否随已放行的梯段输送，供脚步声和引导线共用。
    public bool Boarding(Vector3 position){
        if(Released&&landing!=null&&position.z>=landing.upper.z+.7f&&position.z<landing.exit.z+.89f&&
            Mathf.Abs(position.x-landing.upper.x)<.74f&&Mathf.Abs(position.y-landing.upper.y)<.63f)return true;
        if(Released)foreach(var g in groups)if(g.open&&Along(g,position,.106f)&&position.z<=g.upper.z+.81f&&position.z>=g.lower.z-.59f)return true;
        return false;
    }
    // 在上平台限制逆向进入，梯段内由梯级速度和斜面高度决定玩家位移。
    // Convey the player at step speed. A landing cannot be entered against the belt.
    // 玩家离开梳齿板后继续向前让出一个身位，直到完全越过 NPC 导航接驳点。
    // 只延续实际乘梯者的运动，旁边经过的玩家仍由正常输入控制。
    Group landing;
    public bool Ride(Vector3 p,ref Vector3 step){
        if(!Released)return false;
        if(landing!=null){
            float remaining=landing.exit.z+.9f-p.z;
            if(remaining>0&&p.z>=landing.upper.z+.7f&&Mathf.Abs(p.y-landing.upper.y)<.63f&&Mathf.Abs(p.x-landing.upper.x)<.74f){
                step.z=Mathf.Max(step.z,Mathf.Min(remaining,1.46f*Time.deltaTime));
                return false;
            }
            if(p.z>=landing.upper.z+.7f||Mathf.Abs(p.x-landing.upper.x)>.76f)landing=null;
        }
        foreach(var g in groups){
            if(!g.open||!Along(g,p,.106f))continue;
            if(p.z>g.upper.z+.81f){
                step.z=Mathf.Max(step.z,g.upper.z+.82f-p.z);return false;
            }
            if(p.z<g.lower.z-.59f){
                if(Suspended&&p.z+step.z>g.lower.z-.75f)step.z=Mathf.Min(0,step.z);
                return false;
            }
            if(Suspended){step=Vector3.zero;return true;}
            // 按纵向进度求高度，同时平缓地把站位向梯段中线校正。
            float z=p.z+g.axis.z*stepSpeed*Time.deltaTime;
            if(z>=g.upper.z+.4f)landing=g;
            float y=Mathf.Lerp(g.lower.y,g.upper.y,Mathf.InverseLerp(g.lower.z,g.upper.z,z));
            step=new Vector3(Mathf.MoveTowards(p.x,g.lower.x,.46f*Time.deltaTime)-p.x,y+.043f-p.y,z-p.z);
            return true;
        }
        return false;
    }
    // 用路径两端和高度差识别扶梯连接，向乘客和引导线返回真实坡面端点。
    public bool Flight(Vector3 a,Vector3 b,out Vector3 low,out Vector3 high){
        low=a;high=b;
        if(Released&&b.y-a.y>2f)foreach(var g in groups){
            if(!g.open||(a-g.entry).sqrMagnitude>.38f||(b-g.exit).sqrMagnitude>.38f)continue;
            low=g.lower;high=g.upper;return true;
        }
        return false;
    }
    // 入口按运行速度分配一个登梯名额，并在上端留出脱离空间。
    // 将上下平台附近的轮廓事件单独归类，供复盘定位。
    internal bool NearLanding(Vector3 p){
        foreach(var g in groups){
            if(Mathf.Abs(p.x-g.lower.x)>1.8f)continue;
            if(Mathf.Abs(p.y-g.lower.y)<.95f&&Mathf.Abs(p.z-g.lower.z)<3f)return true;
            if(Mathf.Abs(p.y-g.upper.y)<.95f&&Mathf.Abs(p.z-g.upper.z)<2.4f)return true;
        }
        return false;
    }
    // 接驳区按真实梯口而非导航中心判断。在每次分离修正后执行，
    // 避免下一次导航更新把候梯者推入不可侧移的连接段。
    internal bool ProtectLanding(NavMeshAgent n){
        if(!Released||!n.isActiveAndEnabled||!n.isOnNavMesh||n.isOnOffMeshLink)return false;
        Vector3 p=n.nextPosition;
        foreach(var g in groups){
            if(!g.open)continue;
            var d=p-g.lower;
            if(Mathf.Abs(d.y)>.63f||d.z< -3.1f||d.z>1f||Mathf.Abs(d.x)>1.26f)continue;
            // 保持固定等待线，切换放行状态时不把整排乘客瞬间向后推。
            float near=Mathf.Abs(d.x);
            float limit=Mathf.Min(g.lower.z-1.77f,g.entry.z-.66f)+Mathf.Max(0,near-.72f)*.85f;
            if(p.z>limit){
                // 靠近侧板外侧时沿横向退出，避免把相邻楼梯上的人推回站台。
                if(near>1.07f&&p.z>g.lower.z-.94f)n.Move(Vector3.right*Mathf.Sign(d.x)*(1.27f-near));
                else n.Move(Vector3.back*Mathf.Min(.085f,p.z-limit));
            }
            return true;
        }
        return false;
    }

    public bool AdmissionPending(Vector3 origin)
    {
        foreach(var g in groups)if(g.open&&(origin-g.entry).sqrMagnitude<.38f)
            return Reserved(g);
        return false;
    }

    public bool Admit(Vector3 origin,EvacueeAgent front,CrowdManager crowd)
    {
        foreach(var g in groups)if(g.open&&(origin-g.entry).sqrMagnitude<.38f){
            var flow=crowd.Flow;
            if(flow.PlayerPresent&&!flow.PlayerArrived){
                var pc=flow.player.transform.position;
                if((pc-g.exit).sqrMagnitude<.64f||(pc-g.lower).sqrMagnitude<.81f||
                   ((pc-g.entry).sqrMagnitude<.7f&&pc.z>front.transform.position.z))return false;
            }
            if(Reserved(g)||Occupied(crowd,front.Navigation,g.exit,front.Navigation.radius>.36f?.91f:.77f))return false;
            // 入口和前一人的接驳段同时空出后再放行，不能仅靠计时间隔。
            foreach(var other in crowd.ActiveAgents){
                if(other==front||other.Navigation.enabled)continue;
                var p=other.transform.position;
                if((p-g.entry).sqrMagnitude<.72f*.72f||(other!=g.boarding&&(p-g.lower).sqrMagnitude<.7f*.7f))return false;
            }
            // 从确实要使用本梯段的候选人中选择最靠近梯级的一人。同距时按编号稳定排序。
            // 已占用入口连接者优先于连接外候选人，防止两人同时在接驳段排队。
            if(front.Navigation.isOnOffMeshLink)return Reserve(g,front);
            float distance=(front.transform.position-g.lower).sqrMagnitude;
            foreach(var a in crowd.ActiveAgents){
                if(a==front)continue;
                var agent=a.Navigation;
                if(!agent.enabled||!agent.isOnNavMesh||agent.pathPending||!agent.hasPath)continue;
                float other=(a.transform.position-g.entry).sqrMagnitude;
                if(agent.isOnOffMeshLink&&(agent.currentOffMeshLinkData.startPos-g.entry).sqrMagnitude<.38f){
                    if(!front.Navigation.isOnOffMeshLink||a.Id<front.Id)return false;
                    continue;
                }
                // 在入口一米内按到梯级起点的距离排队，避免后到者斜穿队首。
                if(other>1.38f)continue;
                var toStep=(a.transform.position-g.lower).sqrMagnitude;
                if(toStep>distance+.0001f||Mathf.Abs(toStep-distance)<=.0001f&&a.Id>front.Id)continue;
                var link=agent.isOnOffMeshLink?agent.currentOffMeshLinkData:agent.nextOffMeshLinkData;
                if(link.valid&&(link.startPos-g.entry).sqrMagnitude<.38f)return false;
            }
            return Reserve(g,front);
        }
        return false;
    }

    // 从开始接驳到前一个乘客完整离开入口，入梯区域仅允许一人通行。
    bool Reserved(Group g){
        if(Suspended||Time.time<g.nextSlot)return true;
        if(!g.boarding||g.boarding.Navigation.enabled)return false;
        return g.boarding.transform.position.z<g.lower.z+(g.boarding.Navigation.radius>.36f?.58f:.43f);
    }
    bool Reserve(Group g,EvacueeAgent front){
        g.boarding=front;
        g.nextSlot=Time.time+1.18f/stepSpeed;
        return true;
    }

    public static bool Occupied(CrowdManager crowd,NavMeshAgent self,Vector3 point,float clearance)
    {
        foreach(var a in crowd.ActiveAgents)
            if(a.Navigation!=self&&(a.transform.position-point).sqrMagnitude<clearance*clearance)return true;
        if(crowd.Response!=null)foreach(var w in crowd.Response.workers)
            if(!w.Safe&&w.nav!=self&&(w.nav.transform.position-point).sqrMagnitude<clearance*clearance)return true;
        return false;
    }
    // 按共同父节点归组梯级，使相邻的上行梯和下行梯独立运动。
    void Start()
    {
        var all = FindObjectsOfType<Transform>();
        var buckets = new Dictionary<Transform, List<Transform>>();
        foreach (var tr in all)
        {
            if (!tr.name.StartsWith(stepNamePrefix)) continue;
            Transform key = tr.parent;
            if (key == null) continue;
            if (!buckets.ContainsKey(key)) buckets[key] = new List<Transform>();
            buckets[key].Add(tr);
        }

        foreach (var kv in buckets)
        {
            var list = kv.Value;
            if (list.Count < 2) continue;

            // 用最远的两级确定坡面方向与长度
            Transform a = list[0];
            Transform b = list[0];
            float best = -1f;
            for (int i = 0; i < list.Count; i++)
            {
                for (int j = i + 1; j < list.Count; j++)
                {
                    float d = Vector3.Distance(list[i].position, list[j].position);
                    if (d > best) { best = d; a = list[i]; b = list[j]; }
                }
            }
            Vector3 axis = (b.position - a.position).normalized;
            if (axis.sqrMagnitude < 1e-4f) continue;

            // 方向锁定：上行扶梯必须朝上、下行扶梯必须朝下
            string groupName = kv.Key != null ? kv.Key.name : string.Empty;
            bool namedUp = groupName.StartsWith("EscalatorUp");
            bool namedDown = groupName.StartsWith("EscalatorDown");
            if (namedUp && axis.y < 0f) axis = -axis;
            else if (namedDown && axis.y > 0f) axis = -axis;

            // 沿方向投影，取最低端作为循环原点
            Vector3 origin = list[0].position;
            float minD = float.MaxValue;
            float maxD = float.MinValue;
            for (int i = 0; i < list.Count; i++)
            {
                float d = Vector3.Dot(list[i].position, axis);
                if (d < minD) { minD = d; origin = list[i].position; }
                if (d > maxD) maxD = d;
            }
            float length = Mathf.Max(0.1f, maxD - minD);

            Group g = new Group();
            g.origin = origin;
            g.axis = axis;
            // 两端梯级之间只有数量减一段间隔，循环长度还要补上首尾间距。
            g.length = length * list.Count/(list.Count-1f);
            for (int i = 0; i < list.Count; i++)
            {
                g.steps.Add(list[i]);
                g.basePos.Add(list[i].position);
                g.t.Add(Vector3.Dot(list[i].position - origin, axis));
            }
            groups.Add(g);

            MakeRideZone(g);
        }
    }

    // 沿坡面方向放置触发盒，两端略收短以减少站在平台时误触。
    void MakeRideZone(Group g)
    {
        Vector3 mid = g.origin + g.axis * (g.length * 0.5f);
        float width = 1.4f;
        GameObject zone = new GameObject("EscalatorRideZone");
        zone.transform.SetParent(transform, true);
        zone.transform.position = mid;
        zone.transform.rotation = Quaternion.LookRotation(g.axis, Vector3.up);
        BoxCollider bc = zone.AddComponent<BoxCollider>();
        g.zone=bc;
        bc.isTrigger = true;
        bc.size = new Vector3(width, 1.8f, g.length * 0.92f);
        EscalatorRideZone rz = zone.AddComponent<EscalatorRideZone>();
        rz.direction = g.axis;
        rz.speed = rideSpeed;
    }

    // 梯级在各自的循环区间内移动，疏散准备后跳过已关闭的梯段。
    void Update()
    {
        if(Stopped||Suspended)return;
        float dt = Time.deltaTime;
        for (int gi = 0; gi < groups.Count; gi++)
        {
            Group g = groups[gi];
            if(prepared&&!g.open)continue;
            g.offset = Mathf.Repeat(g.offset + stepSpeed * dt, g.length + g.length / Mathf.Max(1, g.steps.Count - 1));
            for (int i = 0; i < g.steps.Count; i++)
            {
                Transform tr = g.steps[i];
                if (tr == null) continue;
                float pitch = g.length / Mathf.Max(1, g.steps.Count - 1);
                float t = Mathf.Repeat(g.t[i] + g.offset + pitch * .5f, g.length + pitch) - pitch * .5f;
                Vector3 target = g.origin + g.axis * t;
                // 左右偏移保持不变
                Vector3 lateral = g.basePos[i] - (g.origin + g.axis * g.t[i]);
                tr.position = target + lateral;
            }
        }
    }
}

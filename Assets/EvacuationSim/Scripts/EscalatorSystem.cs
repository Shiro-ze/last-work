using System.Collections.Generic;
using UnityEngine;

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

    class Group
    {
        public Vector3 origin;      // 坡面低端基准点（沿分向投影最小处）
        public Vector3 axis;        // 坡面方向（单位向量，含 y，方向已按名称锁定）
        public float length;
        public List<Transform> steps = new List<Transform>();
        public List<float> t = new List<float>();
        public List<Vector3> basePos = new List<Vector3>();
        public float offset;
    }

    readonly List<Group> groups = new List<Group>();

    public bool Stopped{get;private set;}
    public void Suspend(PlayerController player)
    {
        if(Stopped)return;
        Stopped=true;
        // Finish an interrupted ride on the nearer landing before deploying barriers.
        foreach(var g in groups){
            if(player && g.steps.Count>0){
                var t=g.steps[0].parent;
                var lower=t.Find("EscBottomLanding");
                var upper=t.Find("EscTopLanding");
                if(lower&&upper){
                    Vector3 p=player.transform.position, a=lower.position,b=upper.position;
                    float u=(p.z-a.z)/(b.z-a.z);
                    if(Mathf.Abs(p.x-a.x)<.76f && u>-.035f&&u<1.035f && Mathf.Abs(p.y-Mathf.Lerp(a.y,b.y,u))<.94f)
                        player.Teleport((u<.5f?a:b)+Vector3.up*.16f+Vector3.forward*Mathf.Sign(b.z-a.z)*(u<.5f?-.86f:.86f),player.transform.eulerAngles.y);
                }
            }
            for(int j=0;j<g.steps.Count;j++)g.steps[j].position=g.basePos[j];
        }
        foreach(var t in FindObjectsOfType<Transform>(true))
            if(t.name=="EmergencyBarrier")t.gameObject.SetActive(true);
        foreach(var zone in FindObjectsOfType<EscalatorRideZone>())zone.GetComponent<Collider>().enabled=false;
    }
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

    void MakeRideZone(Group g)
    {
        Vector3 mid = g.origin + g.axis * (g.length * 0.5f);
        float width = 1.4f;
        GameObject zone = new GameObject("EscalatorRideZone");
        zone.transform.SetParent(transform, true);
        zone.transform.position = mid;
        zone.transform.rotation = Quaternion.LookRotation(g.axis, Vector3.up);
        BoxCollider bc = zone.AddComponent<BoxCollider>();
        bc.isTrigger = true;
        bc.size = new Vector3(width, 1.8f, g.length * 0.92f);
        EscalatorRideZone rz = zone.AddComponent<EscalatorRideZone>();
        rz.direction = g.axis;
        rz.speed = rideSpeed;
    }

    void Update()
    {
        if(Stopped)return;
        float dt = Time.deltaTime;
        for (int gi = 0; gi < groups.Count; gi++)
        {
            Group g = groups[gi];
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

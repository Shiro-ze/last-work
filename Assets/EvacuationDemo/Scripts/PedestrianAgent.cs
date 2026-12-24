using UnityEngine;

/// <summary>
/// 单个行人：沿预设路径向出口移动，带简单避让与动画速度控制。
/// 由 EvacuationManager 生成、给路线、触发后开始疏散。
/// </summary>
public class PedestrianAgent : MonoBehaviour
{
    public EvacuationManager manager;

    Vector3[] route;
    int routeIndex;
    Vector3 velocity;
    Transform cached;
    Animator animator;

    public float walkSpeed = 1.4f;
    public float runSpeed = 2.6f;

    /// <summary>险情触发后先步行；稍后转为奔跑（由 Manager 控制）。</summary>
    public bool running;
    public bool Evacuated { get; private set; }
    public string AgentKind = "行人";

    public Vector3 Velocity { get { return velocity; } }

    // 缓存自身变换，供后续朝向和位移计算使用。
    void Awake()
    {
        cached = transform;
    }

    // 绑定负责本轮演示的管理器和角色动画组件。
    public void Initialize(EvacuationManager m, Animator anim)
    {
        manager = m;
        animator = anim;
    }

    // 接收世界坐标序列，从首个路径点重新开始跟随。
    public void SetRoute(Vector3[] pts)
    {
        route = pts;
        routeIndex = 0;
        velocity = Vector3.zero;
    }

    // 只调整水平朝向，目标与当前位置重合时保持原角度。
    public void FaceTowards(Vector3 worldPoint)
    {
        Vector3 d = worldPoint - cached.position;
        d.y = 0f;
        if (d.sqrMagnitude > 0.0001f)
        {
            cached.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
        }
    }

    // 准备阶段保持待机，疏散时按顺序向下一个平面路径点移动。
    void Update()
    {
        if (Evacuated || manager == null) return;
        if (!manager.IsSimulationRunning)
        {
            SetAnimSpeed(0f);
            return;
        }

        if (route == null || route.Length == 0 || routeIndex >= route.Length)
        {
            Evacuate();
            return;
        }

        Vector3 pos = cached.position;
        Vector3 target = route[routeIndex];
        target.y = pos.y;
        Vector3 to = target - pos;
        float dist = to.magnitude;
        // 进入路径点容差范围即推进索引，最后一点完成后登记离场。
        if (dist < 0.30f)
        {
            routeIndex++;
            if (routeIndex >= route.Length)
            {
                Evacuate();
            }
            return;
        }

        Vector3 dir = to / Mathf.Max(dist, 0.0001f);
        float speed = running ? runSpeed : walkSpeed;
        Vector3 newPos=Vector3.MoveTowards(pos,target,Time.deltaTime*manager.SpeedMultiplier*speed);
        newPos.y=Mathf.Lerp(.02f,.18f,Mathf.InverseLerp(-14.65f,-14.4f,newPos.z));
        // 先询问管理器前方是否有空间，受阻时暂停位移并切回待机动画。
        if(!manager.HasSpace(this,newPos)){velocity=Vector3.zero;SetAnimSpeed(0f);return;}
        velocity=dir*speed;
        cached.position = newPos;

        if (velocity.sqrMagnitude > 0.0004f)
        {
            Quaternion look = Quaternion.LookRotation(new Vector3(velocity.x, 0f, velocity.z), Vector3.up);
            cached.rotation = Quaternion.Slerp(cached.rotation, look, 14f * Time.deltaTime);
        }

        float normalized = velocity.magnitude / Mathf.Max(running ? runSpeed : walkSpeed, 0.01f);
        SetAnimSpeed(normalized * (running ? 2f : 1f));

        // 到达出口区域或跑出边界 → 判定疏散成功
        // 对越过出口线或偏出场景边界的行人执行离场处理。
        if (cached.position.z < -33.0f || Mathf.Abs(cached.position.x) > 40f)
        {
            Evacuate();
        }
    }

    // 仅在动画组件和控制器均有效时写入速度参数。
    void SetAnimSpeed(float value)
    {
        if (animator && animator.runtimeAnimatorController)
        {
            animator.SetFloat("Speed", Mathf.Clamp(value, 0f, 2f));
        }
    }

    // 忽略竖直方向差异，比较行人与指定点的平面距离。
    public float DistanceTo(Vector3 p)
    {
        Vector3 d = cached.position - p;
        d.y = 0f;
        return d.magnitude;
    }

    // 离场标记避免重复通知管理器，并结束该行人的动画和移动。
    void Evacuate()
    {
        if (Evacuated) return;
        Evacuated = true;
        if (animator && animator.runtimeAnimatorController) animator.SetFloat("Speed", 0f);
        gameObject.SetActive(false);
        if (manager != null) manager.OnAgentEvacuated(this);
    }
}

using System.Collections;
using UnityEngine;

/// <summary>
/// 电梯交互：站在电梯附近按 E，乘坐无障碍电梯在各层之间移动。
/// 支持任意层数：stops 按「上层 → 下层」顺序排列，每层一个停靠点；
/// 靠近某一停靠点后按 E，默认前往上一层（最上层则回到下一层）。
/// 未配置 stops 时退回旧版 pointB1 / pointB2 两点往返。
/// </summary>
public class ElevatorInteract : MonoBehaviour
{
    public PlayerController player;
    public GameplayUI ui;

    public Transform[] stops = new Transform[0];
    public float[] stopYaws = new float[0];

    public Transform pointB1;
    public Transform pointB2;
    public bool frontAccessOnly;
    public float interactRadius = 2.8f;
    public float yawToB1 = 270f;
    public float yawToB2 = 180f;
    public float labelHeight = 2.65f;
    public float labelOffsetZB1 = -1.10f;
    public float labelOffsetZB2 = -1.10f;
    public float labelYaw = 180f;

    // busy 表示本次换层仍在进行，Closed 表示本轮已停止受理普通直梯请求。
    bool busy;
    CrowdManager crowd;
    int landing;
    public bool Interrupted {get;private set;}
    public Vector3 LastStop=>StopPosition(landing);
    public bool Closed {get;private set;}
    // 险情触发时中止淡入淡出过程，保留玩家所在楼层并解除黑屏与操作锁。
    public void Suspend(){
        Closed=true;
        // A simulated lift ride is a fade and a discrete floor change. End it at the
        // last occupied landing, without leaving the question panel under a black mask.
        if(!busy)return;
        Interrupted=true;
        StopAllCoroutines();busy=false;
        if(player)player.InputLocked=false;
        if(ui)ui.SetFadeAlpha(0);
    }
    bool wasNear;
    bool nearElevator;
    bool onB2Floor;
    int nearIndex = -1;

    // 优先使用精装场景已有的标识，旧场景按停靠点补建文字。
    void Start()
    {
        crowd=FindObjectOfType<CrowdManager>();
        // Renovated stations have a flush bilingual panel on every lift shaft.
        if(GameObject.Find("StationInteriors_21"))return;
        Color labelColor = new Color(1f, 1f, 1f);
        Quaternion faceCamera = Quaternion.Euler(0f, labelYaw, 0f);

        if (stops != null && stops.Length > 0)
        {
            for (int i = 0; i < stops.Length; i++)
            {
                if (stops[i] == null) continue;
                UIUtility.CreateWorldLabel("ElevatorLabel_" + i, "电梯  ELEVATOR",
                    stops[i].position + new Vector3(0f, labelHeight, 0f),
                    faceCamera, 0.36f, labelColor, 560f, 150f);
            }
            return;
        }

        if (pointB1 != null)
            UIUtility.CreateWorldLabel("ElevatorLabel_B1", "电梯  ELEVATOR", pointB1.position + new Vector3(0f, labelHeight, labelOffsetZB1), faceCamera, 0.36f, labelColor, 560f, 150f);
        if (pointB2 != null)
            UIUtility.CreateWorldLabel("ElevatorLabel_B2", "电梯  ELEVATOR", pointB2.position + new Vector3(0f, labelHeight, labelOffsetZB2), faceCamera, 0.36f, labelColor, 560f, 150f);
    }

    // 靠近时更新目的层提示，离开范围后只清除一次交互文字。
    void Update()
    {
        if (player == null || ui == null || busy || player.InputLocked || MetroControl.Blocked) return;

        int idx = FindNearStop();
        nearIndex = idx;
        nearElevator = idx >= 0;

        if (nearElevator)
        {
            wasNear = true;
            int next = NextStopIndex(idx);
            string levelWord = next < idx ? "上一层" : "下一层";
            if(Closed){ui.SetPrompt("普通直梯停用    /    请按引导撤离，需要协助请联系站务");return;}
            ui.SetPrompt("按 E 乘坐电梯前往" + levelWord);
            if (Input.GetKeyDown(KeyCode.E))
            {
                StartCoroutine(Ride(idx, next));
            }
        }
        else if (wasNear)
        {
            wasNear = false;
            ui.ClearPrompt();
        }
    }

    // 顶层向下一站移动，其余停靠点向上一站移动，单站配置保持原位。
    int NextStopIndex(int index)
    {
        int count = StopCount;
        if (count <= 1) return index;
        if (index <= 0) return 1;
        return index - 1;
    }

    // 优先使用多层停靠点数组，只有旧版双层配置完整时才回退到两个点位。
    int StopCount
    {
        get
        {
            if (stops != null && stops.Length > 0) return stops.Length;
            return (pointB1 != null && pointB2 != null) ? 2 : 0;
        }
    }

    // 将停靠索引映射成传送目标的世界坐标。
    Vector3 StopPosition(int index)
    {
        if (stops != null && stops.Length > 0) return stops[index] != null ? stops[index].position : Vector3.zero;
        return index == 0 ? pointB1.position : pointB2.position;
    }

    // 读取目标层出梯朝向，防止传送后仍面对原楼层的方向。
    float StopYaw(int index)
    {
        if (stops != null && stops.Length > 0 && stopYaws != null && index < stopYaws.Length) return stopYaws[index];
        return index == 0 ? yawToB1 : yawToB2;
    }

    // 先筛选高度相近的停靠点，再按水平距离选取最近的一处。
    int FindNearStop()
    {
        int count = StopCount;
        int best = -1;
        float bestDist = float.MaxValue;
        Vector3 p = player.transform.position;
        for (int i = 0; i < count; i++)
        {
            Vector3 sp = StopPosition(i);
            if (Mathf.Abs(p.y - sp.y) > 3.2f) continue;
            // 井道门朝向停靠点的正前方，隔着侧墙和后墙不弹出乘梯提示。
            // 门前限定使用停靠点局部坐标，避免从背面或隔壁通道触发乘梯。
            if (frontAccessOnly && stops != null && i < stops.Length && stops[i])
            {
                Vector3 local = stops[i].InverseTransformPoint(p);
                if (local.z < -.95f || Mathf.Abs(local.x) > 1.48f) continue;
            }
            float d = FlatDistance(p, sp);
            if (d <= interactRadius && d < bestDist)
            {
                bestDist = d;
                best = i;
            }
        }
        return best;
    }

    /// <summary>供脚本/测试调用：站得近时使用电梯。</summary>
    public bool TryUseElevator()
    {
        // 脚本调用也要检查停用状态、当前交互权限和实际距离。
        if (Closed || busy || !player || player.InputLocked || MetroControl.Blocked) return false;
        nearIndex=FindNearStop(); if(nearIndex<0)return false;
        StartCoroutine(Ride(nearIndex, NextStopIndex(nearIndex)));
        return true;
    }

    // 用遮罩过渡模拟换层，等待期间可能发生险情，传送前再次检查停用标志。
    IEnumerator Ride(int fromIndex, int toIndex)
    {
        busy = true;
        landing=fromIndex;
        if (player != null) player.InputLocked = true;
        if (ui != null)
        {
            ui.ClearPrompt();
            ui.FadeTo(1f, 0.35f);
        }
        yield return new WaitForSeconds(0.42f);

        landing=toIndex;
        Vector3 target = StopPosition(toIndex);
        target.y += 0.1f;
        if (!Closed && player != null) player.Teleport(target, StopYaw(toIndex));

        yield return new WaitForSeconds(0.12f);
        if (ui != null) ui.FadeTo(0f, 0.45f);
        yield return new WaitForSeconds(0.5f);

        if (player != null) player.InputLocked = false;
        busy = false;
    }

    // 高度已单独筛选，交互半径仅比较水平面的距离。
    static float FlatDistance(Vector3 a, Vector3 b)
    {
        return Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
    }
}

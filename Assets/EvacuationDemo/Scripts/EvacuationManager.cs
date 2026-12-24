using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// 地铁站疏散仿真主控：
/// 初始化 → 险情触发 → 人流推演（行人走向出口）→ 仿真结束（统计）。
/// 提供实时指标：已疏散/总人数、用时、密度、拥堵点位。
/// </summary>
public class EvacuationManager : MonoBehaviour
{
    // 演示按准备、撤离、结束三个阶段推进，重置后回到准备状态。
    public enum SimState { Ready, Evacuating, Finished }

    [Header("仿真参数")]
    [Tooltip("生成的乘客数量")]
    public int agentCount = 40;
    public float walkSpeed = 1.4f;
    public float runSpeed = 2.6f;
    [Tooltip("险情触发后多久开始奔跑（秒）")]
    public float runDelayMin = 0.6f;
    public float runDelayMax = 2.2f;

    [Header("场景对象")]
    public Transform pedestrianRoot;
    public GameObject[] pedestrianPrefabs;
    public RuntimeAnimatorController[] pedestrianControllers;
    public Light alarmLight;
    public Transform[] exitDoors;
    public AudioSource alarmSource;

    [Header("区域（用于密度统计）")]
    public Vector3 platformCenter = new Vector3(0f, 0f, 0f);
    public Vector2 platformSize = new Vector2(3f, 24f);
    public Vector3 hallCenter = new Vector3(0f, 0f, -17f);
    public Vector2 hallSize = new Vector2(24f, 8f);

    public float SpeedMultiplier = 1f;

    public SimState CurrentState { get; private set; }
    public int TotalAgents { get { return totalSpawned; } }
    public int EvacuatedCount { get; private set; }
    public float ElapsedTime { get; private set; }
    public float PlatformDensity { get; private set; }
    public float HallDensity { get; private set; }
    public int PlatformPeople { get; private set; }
    public int HallPeople { get; private set; }
    public int CongestionCount { get; private set; }
    public Vector3 CongestionPoint { get; private set; }
    public string CongestionZone { get; private set; }
    public bool IsSimulationRunning { get { return CurrentState == SimState.Evacuating; } }
    public float FinishTime { get; private set; }

    static readonly float[] Lanes = { -4.5f, -1.5f, 1.5f, 4.5f };
    // 双出口的横坐标与演示场景构建器放置的两个出口相对应。
    static readonly float[] ExitXs = { -5f, 5f };

    readonly List<PedestrianAgent> agents = new List<PedestrianAgent>();
    int totalSpawned;
    float densityTimer;
    float alarmPhase;

    // 初始生成乘客并关闭警报，等待手动触发本轮演示。
    void Start()
    {
        CongestionZone = "-";
        SpawnAgents();
        SetAlarm(false);
        Debug.Log("[Evacuation] 初始化完成：已生成 " + totalSpawned + " 名乘客，等待险情触发。");
    }

    // 仅在疏散阶段计时，模拟用时受倍速影响，密度按帧时间定期采样。
    void Update()
    {
        if (CurrentState != SimState.Evacuating) return;

        ElapsedTime += Time.deltaTime * SpeedMultiplier;

        densityTimer += Time.deltaTime;
        if (densityTimer >= 0.4f)
        {
            densityTimer = 0f;
            SampleDensity();
        }

        if (alarmLight != null)
        {
            alarmPhase += Time.deltaTime * 7f;
            alarmLight.intensity = 2.2f + Mathf.Sin(alarmPhase) * 1.6f;
        }

        if (EvacuatedCount >= totalSpawned && totalSpawned > 0)
        {
            FinishSimulation();
        }
    }

    // 只有准备状态可以触发险情，开启声光警报并为各行人安排起跑延迟。
    public void TriggerHazard()
    {
        if (CurrentState != SimState.Ready) return;
        CurrentState = SimState.Evacuating;
        EvacuatedCount = 0;
        ElapsedTime = 0f;
        densityTimer = 0f;
        SetAlarm(true);
        if (alarmSource != null) alarmSource.Play();
        if (exitDoors != null)
        {
            for (int i = 0; i < exitDoors.Length; i++)
            {
                if (exitDoors[i] != null) exitDoors[i].gameObject.SetActive(true);
            }
        }
        for (int i = 0; i < agents.Count; i++)
        {
            var a = agents[i];
            if (a == null || a.Evacuated) continue;
            a.running = false;
            StartCoroutine(RunAfterDelay(a, Random.Range(runDelayMin, runDelayMax)));
        }
        Debug.Log("[Evacuation] 险情触发！" + totalSpawned + " 名乘客开始向出口疏散。");
    }

    // 延迟随演示倍率推进，目标已销毁或全员完成时提前结束协程。
    System.Collections.IEnumerator RunAfterDelay(PedestrianAgent agent, float delay)
    {
        float t = 0f;
        while (t < delay)
        {
            t += Time.deltaTime * Mathf.Max(SpeedMultiplier, 0.01f);
            yield return null;
            if (agent == null || EvacuatedCount >= totalSpawned) yield break;
        }
        if (agent != null) agent.running = true;
    }

    // 先终止延迟起跑协程，再清除旧乘客和统计量，重新生成待命人群。
    public void ResetSimulation()
    {
        StopAllCoroutines();
        for (int i = 0; i < agents.Count; i++)
        {
            if (agents[i] != null) Destroy(agents[i].gameObject);
        }
        agents.Clear();
        totalSpawned = 0;
        EvacuatedCount = 0;
        ElapsedTime = 0f;
        FinishTime = 0f;
        PlatformDensity = 0f;
        HallDensity = 0f;
        CongestionCount = 0;
        CongestionPoint = Vector3.zero;
        CongestionZone = "-";
        CurrentState = SimState.Ready;
        alarmPhase = 0f;
        SetAlarm(false);
        if (alarmSource != null) alarmSource.Stop();
        if (exitDoors != null)
        {
            for (int i = 0; i < exitDoors.Length; i++)
            {
                if (exitDoors[i] != null) exitDoors[i].gameObject.SetActive(false);
            }
        }
        SpawnAgents();
        Debug.Log("[Evacuation] 已重置，重新生成 " + totalSpawned + " 名乘客。");
    }

    // 为每位行人绑定可用模型、控制器和预设路线。
    void SpawnAgents()
    {
        if (pedestrianPrefabs == null || pedestrianPrefabs.Length == 0)
        {
            Debug.LogError("[Evacuation] 没有配置行人预制体！");
            return;
        }
        int count = Mathf.Max(1, agentCount);
        for (int i = 0; i < count; i++)
        {
            // Four clear lanes with staggered starting rows in the old flat demo.
            int row=i/4;
            float lane=Lanes[i%4];
            bool inHall=row<3;
            Vector3 pos=inHall ? new Vector3(lane,.02f,-19f+row*1.23f)
                :new Vector3(lane*.48f,.18f,Mathf.Lerp(-10.75f,10.75f,(row-3f)/Mathf.Max(1,Mathf.CeilToInt(count/4f)-4)));
            GameObject prefab = pedestrianPrefabs[i % pedestrianPrefabs.Length];
            if (prefab == null) continue;
            GameObject go = Instantiate(prefab, pos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            go.name = "Pedestrian_" + i;
            if (pedestrianRoot != null) go.transform.SetParent(pedestrianRoot, true);
            go.transform.localScale = new Vector3(0.365f, 0.365f, 0.365f);

            // 确认模型根节点确有动画组件，配置控制器后才写入速度参数。
            if (!go.TryGetComponent<Animator>(out var anim)) anim = go.AddComponent<Animator>();
            anim.applyRootMotion = false;
            if (pedestrianControllers != null && pedestrianControllers.Length > 0)
            {
                RuntimeAnimatorController ctl = pedestrianControllers[i % pedestrianControllers.Length];
                if (ctl != null) anim.runtimeAnimatorController = ctl;
            }
            if(anim.runtimeAnimatorController)anim.SetFloat("Speed", 0f);

            if (!go.TryGetComponent<PedestrianAgent>(out var agent)) agent = go.AddComponent<PedestrianAgent>();
            agent.walkSpeed = walkSpeed;
            agent.runSpeed = runSpeed;
            agent.AgentKind = "乘客";
            agent.Initialize(this, anim);
            agent.SetRoute(BuildRoute(pos,lane));
            agent.FaceTowards(pos + new Vector3(Random.Range(-1f, 1f), 0f, -1f));
            agents.Add(agent);
        }
        totalSpawned = agents.Count;
        EvacuatedCount = 0;
    }

    // 按出生区域和横向通道选取双出口分支，为较远乘客补上中间路径点。
    Vector3[] BuildRoute(Vector3 spawn,float lane)
    {
        float side=Mathf.Sign(lane);
        float exitX=(side>0?ExitXs[1]:ExitXs[0])+side*(Mathf.Abs(lane)>3?.46f:-.46f);
        List<Vector3> pts=new List<Vector3>();
        if(spawn.z>-13f){
            pts.Add(new Vector3(spawn.x,.18f,-14.57f));
            pts.Add(new Vector3(lane,.02f,-17.1f));
        }
        pts.Add(new Vector3(lane,.02f,-22.25f));
        pts.Add(new Vector3(exitX,.02f,-28.6f));
        pts.Add(new Vector3(exitX,.02f,-33.4f));
        return pts.ToArray();
    }
    // 仅阻止会进一步缩小过近间距的移动，已经靠近的乘客仍能彼此远离。
    public bool HasSpace(PedestrianAgent self, Vector3 next)
    {
        foreach(var other in agents){
            if(!other||other==self||other.Evacuated)continue;
            var p=other.transform.position;
            float gap=(next-p).sqrMagnitude;
            if(gap<.34f && gap<(self.transform.position-p).sqrMagnitude)return false;
        }
        return true;
    }

    // 按矩形区域统计站台和站厅人数，同时扫描网格寻找当前最密集位置。
    void SampleDensity()
    {
        PlatformPeople = 0;
        HallPeople = 0;
        Vector3 sum = Vector3.zero;
        int sumCount = 0;

        // 2m 网格统计拥堵点位（覆盖站台+站厅）
        int cellsX = 16;
        int cellsZ = 26;
        int[,] grid = new int[cellsX, cellsZ];
        const float cellSize = 2f;
        float originX = -16f;
        float originZ = -36f;

        for (int i = 0; i < agents.Count; i++)
        {
            PedestrianAgent a = agents[i];
            if (a == null || a.Evacuated) continue;
            Vector3 p = a.transform.position;

            if (Mathf.Abs(p.x - platformCenter.x) <= platformSize.x * 0.5f &&
                Mathf.Abs(p.z - platformCenter.z) <= platformSize.y * 0.5f)
            {
                PlatformPeople++;
            }
            if (Mathf.Abs(p.x - hallCenter.x) <= hallSize.x * 0.5f &&
                Mathf.Abs(p.z - hallCenter.z) <= hallSize.y * 0.5f)
            {
                HallPeople++;
            }

            int gx = Mathf.FloorToInt((p.x - originX) / cellSize);
            int gz = Mathf.FloorToInt((p.z - originZ) / cellSize);
            if (gx >= 0 && gx < cellsX && gz >= 0 && gz < cellsZ)
            {
                grid[gx, gz]++;
                if (grid[gx, gz] > CongestionCount)
                {
                    CongestionCount = grid[gx, gz];
                    sum = new Vector3(originX + (gx + 0.5f) * cellSize, 0f, originZ + (gz + 0.5f) * cellSize);
                    sumCount = 1;
                }
            }
        }

        if (sumCount > 0) CongestionPoint = sum;

        float platformArea = Mathf.Max(platformSize.x * platformSize.y, 1f);
        float hallArea = Mathf.Max(hallSize.x * hallSize.y, 1f);
        // 区域平均密度使用各自实际面积，局部拥堵等级则由网格计数决定。
        PlatformDensity = PlatformPeople / platformArea;
        HallDensity = HallPeople / hallArea;

        if (CongestionCount >= 5) CongestionZone = "站台/站厅局部拥堵";
        else if (CongestionCount >= 3) CongestionZone = "轻微拥挤";
        else CongestionZone = "通行顺畅";
    }

    // 全员撤离后关闭警报，归零现场即时密度并写出本轮结果。
    void FinishSimulation()
    {
        CurrentState = SimState.Finished;
        FinishTime = ElapsedTime;
        SetAlarm(false);
        if (alarmSource != null) alarmSource.Stop();
        PlatformDensity = 0f;
        HallDensity = 0f;
        PlatformPeople = 0;
        HallPeople = 0;
        Debug.Log("[Evacuation] 疏散完成，用时 " + FinishTime.ToString("F1") + " 秒。");
        WriteResultFile();
    }

    // 将旧演示统计序列化到结果文件，写入失败时保留场内演示结果。
    void WriteResultFile()
    {
        try
        {
            string json = "{\n" +
                "  \"project\": \"last work\",\n" +
                "  \"agentCount\": " + totalSpawned + ",\n" +
                "  \"evacuated\": " + EvacuatedCount + ",\n" +
                "  \"evacuationTime\": " + FinishTime.ToString("F2") + ",\n" +
                "  \"speedMultiplier\": " + SpeedMultiplier.ToString("F2") + ",\n" +
                "  \"finishedAt\": \"" + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\"\n" +
                "}";
            string dir = Application.dataPath + "/../Logs";
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "evacuation_result.json"), json);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[Evacuation] 结果文件写入失败: " + e.Message);
        }
    }

    // 接收单名行人的完成通知，供下一帧判断是否已全员到达。
    public void OnAgentEvacuated(PedestrianAgent agent)
    {
        EvacuatedCount++;
    }

    // 跟随镜头优先选择仍在场且尚未撤离的行人。
    public Transform GetFollowTarget()
    {
        for (int i = 0; i < agents.Count; i++)
        {
            if (agents[i] != null && agents[i].isActiveAndEnabled && !agents[i].Evacuated)
            {
                return agents[i].transform;
            }
        }
        return null;
    }

    // 只统计仍启用且未疏散的对象，忽略列表中的空引用。
    public int ActiveAgentCount
    {
        get
        {
            int n = 0;
            for (int i = 0; i < agents.Count; i++)
            {
                if (agents[i] != null && agents[i].isActiveAndEnabled && !agents[i].Evacuated) n++;
            }
            return n;
        }
    }

    // 集中控制警灯状态，声音由触发和结束流程分别管理。
    void SetAlarm(bool on)
    {
        if (alarmLight != null)
        {
            alarmLight.enabled = on;
            alarmLight.intensity = on ? 2.5f : 0f;
        }
    }
}

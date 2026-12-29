using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// 疏散统计：按 2 m 网格对每一层的乘客做密度采样，记录峰值密度与持续拥堵点，
/// 统计个体疏散用时，结束后把结果写入工程根目录 Logs/evacuation_result.json。
/// 只读取位置信息，不干预寻路与流程，挂到场景里任意物体上即可。
/// </summary>
public class EvacStats : MonoBehaviour
{
    public GameFlowManager flow;
    public CrowdManager crowd;

    // 采样间隔和持续阈值以秒计，网格边长以米计，密度单位为人每平方米。
    [Header("采样参数")]
    public float sampleInterval = 0.5f;
    public float cellSize = 2f;
    public float congestionDensity = 1.2f;
    public float congestionHold = 1f;

    // 每格独立追踪连续超阈、首次报告和累计事件，允许同一位置多次拥堵。
    class CellState
    {
        public float since = -1f;
        public bool reported;
        public float duration,peak,last,qualifiedEnd; public int events;public float began=-1;public bool qualified;
    }

    // 网格键按横向格号、楼层、纵向格号组成，重叠楼层的客流分别统计。
    readonly Dictionary<Vector3Int, CellState> cells = new Dictionary<Vector3Int, CellState>();
    readonly Dictionary<int, float> floorPeak = new Dictionary<int, float>();
    readonly List<Vector3> congestionPoints = new List<Vector3>();
    readonly List<int> congestionFloors = new List<int>();
    readonly List<float> congestionValues = new List<float>();

    // 当前快照供地图和图表读取，每次采样清空，历史峰值另外保留。
    readonly Dictionary<Vector3Int,int> counts=new Dictionary<Vector3Int,int>();
    readonly Dictionary<int,float> nowPeak=new Dictionary<int,float>();
    readonly int[] levelsNow=new int[16];
    float lastSample=-100;
    // 当前快照没有该层乘客时按零密度显示，避免沿用上一次峰值。
    public float Current(int f)=>nowPeak.TryGetValue(f,out var p)?p:0;
    public IEnumerable<KeyValuePair<Vector3Int,int>> Live=>counts;
    // 返回本次采样中位于指定楼层的在途乘客总数。
    public int Occupancy(int f)=>levelsNow[f];
    // 个体统计只累加已经到达出口的乘客，避免把截止时间当作到达时间。
    float sumIndividual;
    float maxIndividual;
    int countedIndividual;
    int samples;
    bool running;
    bool finished;

    // 同一热点在平行列表里共用索引，先确定它属于哪一层。
    public int HotFloor(int i)=>congestionFloors[i];
    // 取热点所在网格的世界中心，供观察相机投影标记。
    public Vector3 HotPoint(int i)=>congestionPoints[i];
    readonly StringBuilder timeline=new StringBuilder("seconds,level,occupants,peak_density,hot_cells_total\n");
    public bool HasResult { get { return finished; } }
    public float AverageIndividual { get { return countedIndividual > 0 ? sumIndividual / countedIndividual : 0f; } }
    public float MaxIndividual { get { return maxIndividual; } }
    public int CongestionCount { get { return congestionPoints.Count; } }
    // 查询整轮的楼层最高密度，区别于 Current 返回的本次采样峰值。
    public float PeakDensity(int floor) { float v; return floorPeak.TryGetValue(floor, out v) ? v : 0f; }

    // 场景未手动绑定时自动查找流程和人群管理器。
    void Awake()
    {
        if (flow == null) flow = FindObjectOfType<GameFlowManager>();
        if (crowd == null) crowd = FindObjectOfType<CrowdManager>();
    }

    // 放行后逐帧记录性能，只启动一次密度采样协程。
    void Update()
    {
        if(!finished && crowd && crowd.AlarmTriggered)crowd.Log.Frame();
        if (!running && !finished && crowd != null && crowd.AlarmTriggered)
        {
            running = true;

            StartCoroutine(SampleRoutine());
        }
    }

    // 采样采用模拟时间，暂停时不产生新的拥堵时长。
    IEnumerator SampleRoutine()
    {
        while (running)
        {
            SampleOnce();
            yield return new WaitForSeconds(Mathf.Max(0.1f, sampleInterval));
        }
    }

    // 对在途乘客做一次分层快照，正常运行时跳过同一时刻的重复采样。
    void SampleOnce()
    {
        if(Mathf.Abs(crowd.SampleSeconds-lastSample)<.0001f&&samples>0&&running)return;
        lastSample=crowd.SampleSeconds;
        System.Array.Clear(levelsNow,0,levelsNow.Length);
        var list = crowd.ActiveAgents;
        samples++;

        counts.Clear();
        cellSize = Mathf.Max(0.1f, cellSize);

        for (int i = 0; i < list.Count; i++)
        {
            EvacueeAgent a = list[i];
            if (a == null) continue;
            Vector3 p = flow.Routes.Position(a);
            int floor = flow != null ? flow.FloorOf(p.y) : 1;
            // 使用向下取整让负坐标也落在正确的网格区间。
            int cx = Mathf.FloorToInt(p.x / cellSize);
            int cz = Mathf.FloorToInt(p.z / cellSize);
            var key = new Vector3Int(cx,floor,cz);
            levelsNow[floor]++;crowd.Log.Trace(a,floor);
            int c;
            counts.TryGetValue(key, out c);
            counts[key] = c + 1;
        }

        // 空白采样会中断连续拥堵，每个网格每轮只报告一次。
        foreach (var cell in cells)
            if (!counts.ContainsKey(cell.Key)){cell.Value.since=-1;cell.Value.qualified=false;}

        // 每格人数除以实际面积，同时维护当前楼层峰值和格子历史峰值。
        float densityScale = 1f / (cellSize * cellSize);
        nowPeak.Clear();
        foreach (var kv in counts)
        {
            int floor=kv.Key.y,cx=kv.Key.x,cz=kv.Key.z;
            float density = kv.Value * densityScale;

            float peak;
            nowPeak.TryGetValue(floor, out peak);
            if (density > peak) nowPeak[floor] = density;

            CellState st;
            if (!cells.TryGetValue(kv.Key, out st))
            {
                st = new CellState();
                cells[kv.Key] = st;
            }
            st.peak=Mathf.Max(st.peak,density);
            if (density >= congestionDensity)
            {
                if(st.since<0){st.since=crowd.SampleSeconds;st.qualified=false;}
                // 连续达标后补计从首次超阈起的时长，短暂的密度尖峰不计作事件。
                if(!st.qualified&&crowd.SampleSeconds-st.since>=congestionHold){
                    st.qualified=true;st.events++;st.duration+=crowd.SampleSeconds-st.since;
                    if(st.began<0)st.began=crowd.SampleSeconds-(crowd.SampleSeconds-st.since);
                }else if(st.qualified)st.duration+=crowd.SampleSeconds-st.last;
                st.last=crowd.SampleSeconds;if(st.qualified)st.qualifiedEnd=crowd.SampleSeconds;
                // 已报告的格子仍累计事件和时长，地图标记只记录第一次达标的位置。
                if(st.reported)continue;
                if (!st.reported && crowd.SampleSeconds - st.since >= congestionHold)
                {
                    st.reported = true;
                    congestionPoints.Add(new Vector3((cx + 0.5f) * cellSize, flow != null ? flow.FloorHeight(floor) : 0f, (cz + 0.5f) * cellSize));
                    congestionFloors.Add(floor);
                    congestionValues.Add(density);
                }
            }
            else
            {
                st.since = -1f;st.qualified=false;
            }
        }

        // 空楼层也写入零值，保证全部楼层的时间序列对齐。
        for(int floor=1;flow&&floor<=flow.FloorCount;floor++)
        {
            int people=levelsNow[floor];
            nowPeak.TryGetValue(floor,out var density);
            timeline.AppendLine(string.Format(CultureInfo.InvariantCulture,"{0:F3},{1},{2},{3:F2},{4}",crowd.SampleSeconds,floor,people,density,CongestionCount));
        }
        for(int f=1;flow&&f<=flow.FloorCount;f++)
            if(!floorPeak.ContainsKey(f))floorPeak[f]=0f;
        foreach (KeyValuePair<int, float> kv in nowPeak)
        {
            float old;
            if (!floorPeak.TryGetValue(kv.Key, out old) || kv.Value > old) floorPeak[kv.Key] = kv.Value;
        }

    }

    /// <summary>结束统计并导出 JSON，返回给结算面板用的摘要文本。</summary>
    public string FinishAndExport(float playerSeconds)
    {
        if (finished) return BuildSummary();
        finished = true;
        running = false;
        // 终止时补采一帧，使最后的楼层快照与结算时刻对应。
        // End the time series at the same instant as the summary.
        if(crowd && crowd.AlarmTriggered)SampleOnce();

        var csv = new StringBuilder("arrival_order,seconds_since_clearance,agent_id,exit\n");
        if (crowd != null)
        {
            foreach (float seconds in crowd.ArrivalTimes)
            {
                countedIndividual++;
                sumIndividual += seconds;
                maxIndividual = Mathf.Max(maxIndividual, seconds);
                csv.Append(countedIndividual).Append(',').Append(seconds.ToString("F3", CultureInfo.InvariantCulture))
                    .Append(',').Append(crowd.ArrivalIds[countedIndividual-1]).Append(',').Append((char)('A'+crowd.ArrivalExits[countedIndividual-1])).AppendLine();
            }
        }
        string summary = BuildSummary();
        try
        {
            // 热点明细只输出达到持续时间阈值的格子，保留重复拥堵的次数。
            var heat=new StringBuilder("level,cx,cz,peak,episodes,qualified_s,first_s,last_s\n");
            foreach(var cell in cells){
                var v=cell.Value;
                if(v.events!=0)heat.AppendFormat(CultureInfo.InvariantCulture,"{0},{1},{2},{3:F2},{4},{5:F3},{6:F3},{7:F3}\n",cell.Key.y,cell.Key.x,cell.Key.z,v.peak,v.events,v.duration,v.began,v.qualifiedEnd);
            }
            crowd.Log.Publish(BuildJson(playerSeconds),csv.ToString(),timeline.ToString(),heat.ToString());
        }
        catch (System.Exception e)
        {
            summary+="\n数据写入失败，请检查目录权限";
            Debug.LogWarning("[EvacStats] 结果写入失败：" + e.Message);
        }
        return summary;
    }

    // 供结算页显示各层密度与开放出口的实际到达分布。
    string BuildSummary()
    {
        StringBuilder sb = new StringBuilder();
        if (countedIndividual == 0) sb.Append("暂无乘客到达出口");
        else sb.Append("已到达乘客平均用时 ").Append(AverageIndividual.ToString("0.0")).Append(" 秒 · 最慢 ").Append(maxIndividual.ToString("0.0")).Append(" 秒");
        sb.Append("\n分层峰值（人/m²）   ");
        for(int i=1;flow&&i<=flow.FloorCount;i++)
        {
            string n=flow.FloorName(i).Split('（')[0];
            sb.Append(n).Append(" ").Append(PeakDensity(i).ToString("F2")).Append("    ");
        }
        sb.Append("\n累计拥堵格  ").Append(CongestionCount).Append("     开放出口  ").Append(GameSettings.OpenExits);
        if(crowd&&crowd.CrowdFinishedTime>=0)sb.Append("     全员用时  ").Append(crowd.CrowdFinishedTime.ToString("F1")).Append(" 秒");
        if(crowd)
        {
            sb.Append("\n分口到达  ");
            for(int i=0;i<crowd.Destinations.Length;i++)
            {
                if(!GameSettings.IsOpen(i))continue;
                int cnt=0;foreach(int used in crowd.ArrivalExits)if(used==i)cnt++;
                sb.Append((char)('A'+i)).Append("  ").Append(cnt).Append("    ");
            }
        }
        return sb.ToString();
    }

    // 组合实验配置、计时结果、分层峰值和首次拥堵位置，数值统一使用小数点。
    string BuildJson(float playerSeconds)
    {
        StringBuilder sb = new StringBuilder();
        sb.Append("{\n");sb.Append(crowd.Log.Fields());
        sb.Append("  \"station\": \"").Append(Escape(GameSettings.StationName)).Append("\",\n");
        sb.Append("  \"simulation_version\": \"").Append(Escape(Application.version)).Append("\",\n");
        sb.Append("  \"evacuation_mode\": \"").Append(crowd.OpenEscalators>0?"fire_staff_up":IncidentExercise.Current.id).Append("\",\n");
        sb.Append("  \"scenario\": \"").Append(IncidentExercise.Current.label).Append("\",\n");
        sb.Append("  \"timing_origin\": \"movement_clearance\",\n");
        // 按实际开放的扶梯设置记录疏散方式。
        sb.Append("  \"stairs_only\": ").Append(crowd.OpenEscalators==0?"true":"false").Append(",\n");
        var drill=crowd.GetComponent<IncidentExercise>();
        sb.Append("  \"response_corrections\": ").Append(drill?drill.Corrections:0).Append(",\n");
        var ci=CultureInfo.InvariantCulture;
        sb.Append("  \"seed\": ").Append(GameSettings.Seed).Append(",\n");
        sb.Append("  \"pace\": ").Append(GameSettings.Pace.ToString("F1",ci)).Append(",\n");
        sb.Append("  \"open_exits\": \"").Append(GameSettings.OpenExits).Append("\",\n");
        sb.Append("  \"alarm_mode\": \"").Append(GameSettings.Manual?"manual":"automatic").Append("\",\n");
        sb.Append("  \"cell_m\": ").Append(cellSize.ToString("F2",ci)).Append(",\n");
        sb.Append("  \"hot_density\": ").Append(congestionDensity.ToString("F2",ci)).Append(",\n");
        sb.Append("  \"hot_seconds\": ").Append(congestionHold.ToString("F2",ci)).Append(",\n");
        // 观察模式没有玩家到达时间，未全员到达时也保留空值。
        sb.Append("  \"end_mode\": \"").Append(flow.Observed?"observation":"player").Append("\",\n");
        sb.Append("  \"player_seconds\": ").Append(flow.PlayerArrived?flow.PlayerSeconds.ToString("F3",ci):"null").Append(",\n");
        sb.Append("  \"duration_seconds\": ").Append(playerSeconds.ToString("F3",ci)).Append(",\n");
        sb.Append("  \"npc_all_arrived_seconds\": ").Append(crowd.CrowdFinishedTime<0?"null":crowd.CrowdFinishedTime.ToString("F3",ci)).Append(",\n");
        // 玩家参与时要等最后一人实际到达。提前结束、超时和无效样本都没有全员完成时间。
        bool complete=ExperimentLog.Reason=="all_arrived"&&crowd.CrowdFinishedTime>=0&&crowd.Response.Remaining==0&&(!flow.Participating||flow.PlayerArrived);
        float allTime=Mathf.Max(crowd.Response.LastExit,Mathf.Max(crowd.CrowdFinishedTime,flow.PlayerSeconds));
        sb.Append("  \"all_arrived_seconds\": ").Append(complete?allTime.ToString("F3",ci):"null").Append(",\n");
        sb.Append("  \"player_exit\": ").Append(flow.UsedExit<0?"null":"\""+(char)('A'+flow.UsedExit)+"\"").Append(",\n");
        sb.Append("  \"levels\": [");
        for(int f=1;f<=flow.FloorCount;f++){if(f>1)sb.Append(",");sb.Append("\"").Append(Escape(flow.FloorName(f))).Append("\"");}
        sb.Append("],\n");
        sb.Append("  \"crowd_total\": ").Append(crowd != null ? crowd.TotalCrowd : 0).Append(",\n");
        sb.Append("  \"crowd_evacuated\": ").Append(crowd != null ? crowd.EvacuatedCrowd : 0).Append(",\n");
        sb.Append("  \"individual_avg\": ").Append(countedIndividual==0?"null":AverageIndividual.ToString("F3", ci)).Append(",\n");
        sb.Append("  \"individual_max\": ").Append(countedIndividual==0?"null":maxIndividual.ToString("F3", ci)).Append(",\n");
        sb.Append("  \"samples\": ").Append(samples).Append(",\n");
        sb.Append("  \"floor_peak\": {");
        bool first = true;
        foreach (KeyValuePair<int, float> kv in floorPeak)
        {
            if (!first) sb.Append(", ");
            first = false;
            sb.Append("\"").Append(kv.Key).Append("\": ").Append(kv.Value.ToString("0.00", CultureInfo.InvariantCulture));
        }
        sb.Append("},\n");
        // 输出热点的世界坐标及首次报告密度，便于回到场景定位。
        sb.Append("  \"congestion\": [");
        for (int i = 0; i < congestionPoints.Count; i++)
        {
            if (i > 0) sb.Append(", ");
            Vector3 p = congestionPoints[i];
            sb.Append("{\"floor\": ").Append(congestionFloors[i])
              .Append(", \"x\": ").Append(p.x.ToString("0.0", CultureInfo.InvariantCulture))
              .Append(", \"z\": ").Append(p.z.ToString("0.0", CultureInfo.InvariantCulture))
              .Append(", \"density\": ").Append(congestionValues[i].ToString("0.00", CultureInfo.InvariantCulture))
              .Append("}");
        }
        sb.Append("]\n}\n");
        return sb.ToString();
    }

    // 转义文本中的特殊字符，避免站名等内容破坏 JSON 字符串。
    static string Escape(string s)
    {
        return string.IsNullOrEmpty(s) ? "" : s.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}

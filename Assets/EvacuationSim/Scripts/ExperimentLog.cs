using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

// 汇总单轮实验的初始条件、路径决策、个体结果、位置轨迹和倍速变化。
// Data are sampled on the simulation clock. Frame times stay on the real clock.
public sealed class ExperimentLog
{
    readonly CrowdManager crowd;
    // 分表在内存中追加行，结算时再集中写入同一批文件。
    readonly StringBuilder starts=new StringBuilder("agent_id,level,x,y,z,speed_mps,reaction_s\n");
    readonly StringBuilder released=new StringBuilder("id,level,x,y,z,equipment,state\n");
    readonly StringBuilder playerPath=new StringBuilder("time_s,id,level,x,y,z,target,state\n");
    float lastPlayerTime=-1;
    string lastPlayerState;
    int lastPlayerTarget;
    readonly StringBuilder routes=new StringBuilder("time_s,agent_id,old_exit,new_exit,distances_m\n");
    readonly StringBuilder people=new StringBuilder("agent_id,level,x,y,z,exit,state,time_s,walk_m,wait_s,changes,target_exit,actual_exit,result,rescue_wait_s,assisted_move_s,position_s\n");
    readonly StringBuilder path=new StringBuilder("time_s,id,level,x,y,z,target,state\n");
    readonly StringBuilder events=new StringBuilder("time_s,event,value\n");
    static readonly CultureInfo ci=CultureInfo.InvariantCulture;
    float alarm,release,runTime,scale=-1;
    int frames;
    int[] frameTimes=new int[501];
    public static string LastFolder,LastStem,Reason;
    public static bool Written;
    public static string ForcedReason;
    // 新一轮清除上次发布标志与手动终止原因。
    public ExperimentLog(CrowdManager c){crowd=c;Written=false;ForcedReason=null;LastStem=null;}
    // 保存初始位置、步速和反应延迟，供不同策略间核对起始条件。
    public void Spawn(int id,Vector3 p,float speed,float delay){
        starts.AppendFormat(ci,"{0},{1},{2:R},{3:R},{4:R},{5:R},{6:R}\n",id,crowd.Flow.FloorOf(p.y),p.x,p.y,p.z,speed,delay);
    }
    // 记录真实时间以统计问答耗时，暂停模拟时该时钟仍继续走。
    public void Alarm(){alarm=Time.realtimeSinceStartup;}
    // 记录确认转移的真实时刻，与警报时刻相减得到教学阶段用时。
    int startFps,departures;
    bool deviating;
    float firstMove=-1,away;
    Vector3 previous;
    void ObservePlayer(){
        var f=crowd.Flow;
        if(!f.Participating||f.PlayerArrived||MetroControl.IsWatching||crowd.Rescue.PlayerHeld)return;
        var pos=f.player.transform.position;
        var displacement=pos-previous;
        displacement.y=0;
        if(displacement.sqrMagnitude<.0225f)return;
        if(firstMove<0)firstMove=crowd.SampleSeconds;
        if(f.routeGuide&&f.routeGuide.Opposite(pos,displacement)){
            away+=displacement.magnitude;
            if(away>2.4f&&!deviating){
                LogEvent("against_guide",++departures);deviating=true;
            }
        }else{away=0;deviating=false;}
        previous=pos;
    }
    float startStep,lastStep;
    public void LogEvent(string type,int value){events.AppendFormat(ci,"{0:F3},{1},{2}\n",crowd.SampleSeconds,type,value);}
    public void Begin(){
        release=Time.realtimeSinceStartup;previous=crowd.Flow.player.transform.position;
        startFps=Application.targetFrameRate;startStep=lastStep=Time.captureDeltaTime;
        LogEvent("clock_us",Mathf.RoundToInt(startStep*1000000));
    }
    // 记录每次倍速变化，按毫秒分桶统计未暂停帧的耗时。
    // 生成表用于复现初始人群，放行表记录乘梯预设生效后的起点。
    public void RecordRelease(){
        void Point(int id,Vector3 p,string state){
            released.AppendFormat(ci,"{0},{1},{2:F3},{3:F3},{4:F3},{5},{6}\n",id<0?"PC":id.ToString(ci),
                crowd.Flow.FloorOf(p.y),p.x,p.y,p.z,crowd.Rescue.Device(id),state);
        }
        if(crowd.Flow.Participating)Point(-1,crowd.Flow.player.transform.position,crowd.Rescue.PlayerHeld?"rescue":"player");
        foreach(var a in crowd.ActiveAgents)Point(a.Id,a.transform.position,a.State);
    }
    // 玩家独立导出，避免改变旧版 NPC 密度统计口径。
    public void PlayerPoint(Vector3 p,int target,string state,bool force=false){
        if(!GameSettings.Trace)return;
        float now=crowd.SampleSeconds;
        if(lastPlayerState==state&&lastPlayerTarget==target&&now-lastPlayerTime<(force ? .0001f : .25f))return;
        lastPlayerTime=now;lastPlayerState=state;lastPlayerTarget=target;
        playerPath.AppendFormat(ci,"{0:F3},PC,{1},{2:F3},{3:F3},{4:F3},{5},{6}\n",now,
            crowd.Flow.FloorOf(p.y),p.x,p.y,p.z,Letter(target),state);
    }
    public void Frame(){
        if(lastStep!=Time.captureDeltaTime){
            lastStep=Time.captureDeltaTime;LogEvent("clock_us",Mathf.RoundToInt(lastStep*1000000));
        }
        if(scale!=Time.timeScale){scale=Time.timeScale;events.AppendFormat(ci,"{0:F3},time_scale,{1:F1}\n",crowd.Seconds,scale);}
        if(scale<=0)return;
        crowd.Load.Sample();
        ObservePlayer();
        float dt=Time.unscaledDeltaTime;
        frames++;runTime+=dt;frameTimes[Mathf.Clamp(Mathf.RoundToInt(dt*1000),0,500)]++;
    }
    // 将零基索引转成出口字母，尚未选路时保留空列。
    static string Letter(int i)=>i<0?"":((char)(65+i)).ToString();
    // 同时记录前后目标和候选距离，允许复盘一次换口决定。
    int reviews,candidates;
    public void Route(int id,int previous,int next,string dist){
        reviews++;
        foreach(char ch in dist)if(ch=='=')candidates++;
        routes.AppendFormat(ci,"{0:F3},{1},{2},{3},{4}\n",crowd.Seconds,id,Letter(previous),Letter(next),dist);
    }
    // 轨迹开关只控制逐次位置明细，关闭后仍保留到达数据。
    public void Trace(EvacueeAgent a,int floor){
        if(!GameSettings.Trace)return;
        Vector3 p=crowd.Flow.Routes.Position(a);
        path.AppendFormat(ci,"{0:F3},{1},{2},{3:F2},{4:F2},{5:F2},{6},{7}\n",crowd.SampleSeconds,a.Id,floor,p.x,p.y,p.z,Letter(a.Target),a.State);
    }
    // 记录个体最后一次状态，含累计路程、等待秒数和换口次数。
    public void Arrive(EvacueeAgent a,int i){
        var p=crowd.Flow.Routes.Position(a);
        people.AppendFormat(ci,"{0},{1},{2:F3},{3:F3},{4:F3},{5},{6},{7:F3},{8:F2},{9:F2},{10},{11},{12},{13},{14:F3},{15:F3},{16:F3}\n",
            a.Id,crowd.Flow.FloorOf(p.y),p.x,p.y,p.z,Letter(i),i>=0?"arrived":a.State,crowd.Seconds,a.Travel,a.Wait,a.Changes,
            Letter(a.Target),Letter(i),i>=0?"arrived":crowd.Flow.TimedOut?"timeout":"in_progress",
            crowd.Rescue.WaitTime(a.Id),crowd.Rescue.MoveTime(a.Id),crowd.SampleSeconds);
    }
    // 补记仍在途的乘客，并优先标记生成不足或手动终止的轮次。
    public void Stop(){
        foreach(var a in crowd.ActiveAgents)Arrive(a,-1);
        Reason=crowd.Flow.TimedOut?"timeout":crowd.TotalCrowd!=GameSettings.Count?"invalid_spawn":ForcedReason??"all_arrived";
    }
    // 用按时间排序的到达表求达到指定比例的时刻，人数不足时返回 JSON 空值。
    string Milestone(float f){
        int i=Mathf.CeilToInt(f*crowd.TotalCrowd)-1;
        return i>=0&&i<crowd.EvacuatedCrowd?crowd.ArrivalTimes[i].ToString("F3",ci):"null";
    }
    // 组装供汇总报告复用的字段，从累计帧数定位第 95 百分位耗时。
    public string Fields(){
        int n=0,p95=0;
        for(int i=0;i<frameTimes.Length;i++){n+=frameTimes[i];if(n>=frames*.95f){p95=i;break;}}
        StringBuilder sb=new StringBuilder();
        Action<string,string> add=(k,v)=>sb.Append("  \"").Append(k).Append("\": ").Append(v).Append(",\n");
        add("format_version","3");
        var spacing=crowd.Spacing;
        add("load_samples",crowd.Load.Samples.ToString());
        add("peak_assigned",crowd.Load.Peak.ToString());
        add("voluntary_switches",crowd.Load.Switches.ToString());
        add("gate_passages",crowd.Passage.Trips.ToString());
        add("gate_queues",crowd.Passage.Holds.ToString());
        add("gate_player_blocks",crowd.Passage.PlayerBlocks.ToString());
        add("arm_rigs",spacing.RigCount.ToString());
        add("outline_corrections",spacing.Corrections.ToString());
        add("arm_pair_frames",spacing.Residual[1].ToString());
        add("bag_pair_frames",spacing.Residual[2].ToString());
        add("chair_pair_frames",spacing.Residual[3].ToString());
        add("shoulder_pair_frames",spacing.Residual[4].ToString());
        add("foot_pair_frames",spacing.Residual[5].ToString());
        add("vest_pair_frames",spacing.Residual[6].ToString());
        add("mesh_samples",spacing.Review.Count.ToString());
        add("mesh_intersections",spacing.Review.Intersections.ToString());
        add("mesh_skipped",spacing.Review.Skipped.ToString());
        add("outline_omitted",Mathf.Max(0,spacing.DeepContacts-CrowdSpacing.DetailLimit).ToString());
        add("outline_over_5cm",spacing.DeepContacts.ToString());
        add("outline_peak_m",spacing.Peak.ToString("F4",ci));
        add("staff_exchanges",crowd.Response.Handovers.ToString());
        add("staff_yields",spacing.YieldCount.ToString());
        add("yield_step_m",spacing.YieldMetres.ToString("F3",ci));
        add("position_sample_s",crowd.SampleSeconds.ToString("F3",ci));
        add("player_trajectory",lastPlayerTime>=0?"true":"false");
        add("release_positions","true");
        add("route_reviews",reviews.ToString());
        add("route_candidates",candidates.ToString());
        add("pc_rescue_wait_seconds",crowd.Rescue.WaitTime(-1).ToString("F3",ci));
        add("pc_assisted_move_seconds",crowd.Rescue.MoveTime(-1).ToString("F3",ci));
        var lesson=crowd.GetComponent<IncidentExercise>();
        add("first_answer_correct",lesson?(lesson.Corrections==0?"true":"false"):"null");
        add("pc_first_move_s",firstMove<0?"null":firstMove.ToString("F3",ci));
        add("pc_against_guide",departures.ToString());
        add("gate_reverse_warnings",crowd.Flow.player.ReverseAttempts.ToString());
        add("longest_queue_s",crowd.Response.MaxQueue.ToString("F3",ci));
        int threshold=Mathf.CeilToInt(.9f*crowd.TotalCrowd);
        add("last_tenth_s",crowd.TotalCrowd>0&&crowd.EvacuatedCrowd==crowd.TotalCrowd?
            (crowd.CrowdFinishedTime-crowd.ArrivalTimes[threshold-1]).ToString("F3",ci):"null");
        var byLevel=new int[crowd.Flow.FloorCount];
        foreach(var a in crowd.ActiveAgents)byLevel[crowd.Flow.FloorOf(crowd.Flow.Routes.Position(a).y)-1]++;
        add("remaining_npc_by_level","["+string.Join(",",byLevel)+"]");
        add("professional_delay_s",crowd.Rescue.BetweenStops?RiderRescue.ProfessionalDelay.ToString(ci):"null");
        add("support",JsonUtility.ToJson(GameSettings.Support));
        add("staff_count",crowd.Response.workers.Count.ToString());
        add("staff_arrived",crowd.Response.Evacuated.ToString());
        add("staff_remaining",crowd.Response.Remaining.ToString());
        add("staff_failed",crowd.Flow.TimedOut?crowd.Response.Remaining.ToString():"0");
        add("staff_all_arrived_seconds",crowd.Response.LastExit>=0&&crowd.Response.Remaining==0?crowd.Response.LastExit.ToString("F3",ci):"null");
        add("assistance_tasks",crowd.Response.Requested.ToString());
        add("tasks_completed",crowd.Response.Completed.ToString());
        add("initial_exit_mask",crowd.Response.InitialMask.ToString());
        add("exit_changes",crowd.Response.Revision.ToString());
        add("first_visit_s",crowd.Flow.JoinedAt.ToString("F3",ci));
        add("initial_step_s",startStep.ToString("R",ci));
        add("end_step_s",Time.captureDeltaTime.ToString("R",ci));
        add("analysis_clock",startStep>0?"\"fixed_step\"":"\"realtime\"");
        add("initial_frame_rate",startFps.ToString());
        add("unity_version","\""+Application.unityVersion+"\"");
        add("test_run",GameSettings.Testing?"true":"false");
        add("personal_speed_multiplier",GameSettings.MoveSpeed.ToString("F1",ci));add("end_reason","\""+Reason+"\"");add("limit_s",crowd.LimitSeconds.ToString());
        var flow=crowd.Flow;
        int total=crowd.TotalCrowd+crowd.Response.workers.Count+(flow.Participating?1:0);
        int arrived=crowd.EvacuatedCrowd+crowd.Response.Evacuated+(flow.PlayerArrived?1:0);
        add("participants_total",total.ToString());
        add("participants_arrived",arrived.ToString());
        add("arrival_ratio",total>0?((float)arrived/total).ToString("F5",ci):"null");
        add("npc_arrival_ratio",crowd.TotalCrowd>0?((float)crowd.EvacuatedCrowd/crowd.TotalCrowd).ToString("F5",ci):"null");
        add("pc_participating",flow.Participating?"true":"false");
        add("pc_arrived",flow.PlayerArrived?"true":"false");
        add("pc_failed",flow.PlayerFailed?"true":"false");
        add("npc_failed",(flow.TimedOut?crowd.RemainingCrowd:0).ToString());
        add("spawn_valid",crowd.TotalCrowd==GameSettings.Count?"true":"false");
        add("riders",crowd.Rescue.Count.ToString());
        add("riders_assisted",crowd.Rescue.Assisted.ToString());
        add("route_policy",GameSettings.Balanced?"\"queue_estimate\"":"\"shortest\"");
        add("spawn_distribution",GameSettings.Spread?"\"stratified\"":"\"original\"");
        add("crowd_requested",GameSettings.Count.ToString());add("remaining",crowd.RemainingCrowd.ToString());
        add("instruction_real_seconds",(release-alarm).ToString("F3",ci));add("t50",Milestone(.5f));add("t90",Milestone(.9f));
        var env=crowd.Flow.GetComponent<StationEnvironment>();
        if(env&&env.Restricted)add("restricted_area",string.Format(ci,"[ {0}, {1:F2}, {2:F2} ]",env.ZoneLevel,env.Zone.x,env.Zone.z));
        add("clock_step",startStep.ToString("F7",ci));
        add("platform","\""+Application.platform+"\"");add("width",Screen.width.ToString());add("height",Screen.height.ToString());
        // 固定时间步用于复现实验，其帧率和帧耗时不作为实时性能数据。
        add("runtime_fps",Time.captureDeltaTime>0?"null":(frames/Math.Max(.001f,runTime)).ToString("F2",ci));add("p95_frame_ms",Time.captureDeltaTime>0?"null":p95.ToString());
        add("staff_up_option",GameSettings.AllowUp?"true":"false");
        add("open_up_escalators",crowd.OpenEscalators.ToString());
        add("passenger_escalator_boardings",crowd.EscalatorTrips.ToString());
        add("ordinary_lift_available","false");
        add("fare_gates_released",crowd.AlarmTriggered?"true":"false");
        add("no_smoke_control",GameSettings.Baseline?"true":"false");add("trajectory",GameSettings.Trace?"true":"false");add("low_graphics",GameSettings.Low?"true":"false");
        return sb.ToString();
    }
    // 按 UTC 时间生成本轮文件名前缀，先在临时目录写齐所有表格。
    public void Publish(string summary,string arrivals,string floors,string heat){
        var dir=GameSettings.DirectoryPath;Directory.CreateDirectory(dir);
        string name="evacuation_"+DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fffffff",ci);
        var run=Path.Combine(dir,name);
        var temp=run+".partial";
        Directory.CreateDirectory(temp);
        var all=new Dictionary<string,string>{
            {"_initial.csv",starts.ToString()},{"_release.csv",released.ToString()},{"_routes.csv",routes.ToString()},{"_agents.csv",people.ToString()},
            {"_events.csv",events.ToString()},{"_floors.csv",floors},{"_hotspots.csv",heat},{".csv",arrivals}};
        crowd.Response.Export(all);
        if(GameSettings.Trace){
            all["_loads.csv"]=crowd.Load.Csv;
            all["_outlines.csv"]=crowd.Spacing.Details;
            all["_mesh.json"]=crowd.Spacing.Review.Export();
        }
        if(crowd.Flow.TimedOut)all.Add("_failed_routes.csv",crowd.Flow.Routes.Export());
        if(GameSettings.Trace)all.Add("_trace.csv",path.ToString());
        if(lastPlayerTime>=0)all.Add("_player.csv",playerPath.ToString());
        foreach(var kv in all)File.WriteAllText(Path.Combine(temp,name+kv.Key),kv.Value,Encoding.UTF8);
        File.WriteAllText(Path.Combine(temp,name+".json"),summary,Encoding.UTF8);
        // 先移动各明细表，最后发布汇总文件并设置成功标志。
        foreach(string ext in all.Keys)File.Move(Path.Combine(temp,name+ext),run+ext);
        File.Move(Path.Combine(temp,name+".json"),run+".json");
        Directory.Delete(temp);
        LastFolder=dir;LastStem=name;Written=true;
        // 保留带时间戳的历史结果，另行更新便于直接读取的最新摘要。
        var latest=Path.Combine(dir,"evacuation_result.json");
        try{
            string copy=run+".latest";File.Copy(run+".json",copy);
            if(File.Exists(latest))File.Replace(copy,latest,null);else File.Move(copy,latest);
        }catch(Exception e){Debug.LogWarning("已保存本轮，最近一次副本更新失败 "+e.Message);}
    }
}
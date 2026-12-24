using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

// Data are sampled on the simulation clock. Frame times stay on the real clock.
public sealed class ExperimentLog
{
    readonly CrowdManager crowd;
    readonly StringBuilder starts=new StringBuilder("agent_id,level,x,y,z,speed_mps,reaction_s\n");
    readonly StringBuilder routes=new StringBuilder("time_s,agent_id,old_exit,new_exit,distances_m\n");
    readonly StringBuilder people=new StringBuilder("agent_id,level,x,y,z,exit,state,time_s,walk_m,wait_s,changes\n");
    readonly StringBuilder path=new StringBuilder("time_s,id,level,x,y,z,target,state\n");
    readonly StringBuilder events=new StringBuilder("time_s,event,value\n");
    static readonly CultureInfo ci=CultureInfo.InvariantCulture;
    float alarm,release,runTime,scale=-1;
    int frames;
    int[] frameTimes=new int[501];
    public static string LastFolder,LastStem,Reason;
    public static bool Written;
    public static string ForcedReason;
    public ExperimentLog(CrowdManager c){crowd=c;Written=false;ForcedReason=null;LastStem=null;}
    public void Spawn(int id,Vector3 p,float speed,float delay){
        starts.AppendFormat(ci,"{0},{1},{2:R},{3:R},{4:R},{5:R},{6:R}\n",id,crowd.Flow.FloorOf(p.y),p.x,p.y,p.z,speed,delay);
    }
    public void Alarm(){alarm=Time.realtimeSinceStartup;}
    public void Begin(){release=Time.realtimeSinceStartup;}
    public void Frame(){
        if(scale!=Time.timeScale){scale=Time.timeScale;events.AppendFormat(ci,"{0:F3},time_scale,{1:F1}\n",crowd.Seconds,scale);}
        if(scale<=0)return;
        float dt=Time.unscaledDeltaTime;
        frames++;runTime+=dt;frameTimes[Mathf.Clamp(Mathf.RoundToInt(dt*1000),0,500)]++;
    }
    public float QueueCost(int gate,int id){
        float sum=0;
        foreach(var other in crowd.ActiveAgents){
            if(other.Id==id||other.Target!=gate)continue;
            float d=(other.transform.position-crowd.Destinations[gate].position).sqrMagnitude;
            sum+=d<100?1.1f:other.State=="queue"?.75f:.38f;
        }
        return sum;
    }
    static string Letter(int i)=>i<0?"":((char)(65+i)).ToString();
    public void Route(int id,int previous,int next,string dist){
        routes.AppendFormat(ci,"{0:F3},{1},{2},{3},{4}\n",crowd.Seconds,id,Letter(previous),Letter(next),dist);
    }
    public void Trace(EvacueeAgent a,int floor){
        if(!GameSettings.Trace)return;
        Vector3 p=a.transform.position;
        path.AppendFormat(ci,"{0:F3},{1},{2},{3:F2},{4:F2},{5:F2},{6},{7}\n",crowd.Seconds,a.Id,floor,p.x,p.y,p.z,Letter(a.Target),a.State);
    }
    public void Arrive(EvacueeAgent a,int i){
        var p=a.transform.position;
        people.AppendFormat(ci,"{0},{1},{2:F3},{3:F3},{4:F3},{5},{6},{7:F3},{8:F2},{9:F2},{10}\n",
            a.Id,crowd.Flow.FloorOf(p.y),p.x,p.y,p.z,Letter(i),a.State,crowd.Seconds,a.Travel,a.Wait,a.Changes);
    }
    public void Stop(){
        foreach(var a in crowd.ActiveAgents)Arrive(a,a.Target);
        Reason=crowd.TotalCrowd!=GameSettings.Count?"invalid_spawn":ForcedReason??(!crowd.Flow.Observed?"player_exit":crowd.RemainingCrowd==0?"all_arrived":crowd.Seconds>=RoutePolicy.Limit?"timeout":"manual_stop");
    }
    string Milestone(float f){
        int i=Mathf.CeilToInt(f*crowd.TotalCrowd)-1;
        return i>=0&&i<crowd.EvacuatedCrowd?crowd.ArrivalTimes[i].ToString("F3",ci):"null";
    }
    public string Fields(){
        int n=0,p95=0;
        for(int i=0;i<frameTimes.Length;i++){n+=frameTimes[i];if(n>=frames*.95f){p95=i;break;}}
        StringBuilder sb=new StringBuilder();
        Action<string,string> add=(k,v)=>sb.Append("  \"").Append(k).Append("\": ").Append(v).Append(",\n");
        add("format_version","2");
        add("analysis_clock",Time.captureDeltaTime>0?"\"fixed_step\"":"\"realtime\"");
        add("initial_frame_rate",Application.targetFrameRate.ToString());
        add("unity_version","\""+Application.unityVersion+"\"");
        add("test_run",GameSettings.Testing?"true":"false");
        add("personal_speed_multiplier",GameSettings.MoveSpeed.ToString("F1",ci));add("end_reason","\""+Reason+"\"");add("limit_s","600");
        add("route_policy",GameSettings.Balanced?"\"queue_estimate\"":"\"shortest\"");
        add("spawn_distribution",GameSettings.Spread?"\"stratified\"":"\"original\"");
        add("crowd_requested",GameSettings.Count.ToString());add("remaining",crowd.RemainingCrowd.ToString());
        add("instruction_real_seconds",(release-alarm).ToString("F3",ci));add("t50",Milestone(.5f));add("t90",Milestone(.9f));
        var env=crowd.Flow.GetComponent<StationEnvironment>();
        if(env&&env.Restricted)add("restricted_area",string.Format(ci,"[ {0}, {1:F2}, {2:F2} ]",env.ZoneLevel,env.Zone.x,env.Zone.z));
        add("clock_step",Time.captureDeltaTime.ToString("F7",ci));
        add("platform","\""+Application.platform+"\"");add("width",Screen.width.ToString());add("height",Screen.height.ToString());
        add("runtime_fps",Time.captureDeltaTime>0?"null":(frames/Math.Max(.001f,runTime)).ToString("F2",ci));add("p95_frame_ms",Time.captureDeltaTime>0?"null":p95.ToString());
        add("no_smoke_control",GameSettings.Baseline?"true":"false");add("trajectory",GameSettings.Trace?"true":"false");add("low_graphics",GameSettings.Low?"true":"false");
        return sb.ToString();
    }
    public void Publish(string summary,string arrivals,string floors,string heat){
        var dir=GameSettings.DirectoryPath;Directory.CreateDirectory(dir);
        string name="evacuation_"+DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fffffff",ci);
        var run=Path.Combine(dir,name);
        var temp=run+".partial";
        Directory.CreateDirectory(temp);
        var all=new Dictionary<string,string>{
            {"_initial.csv",starts.ToString()},{"_routes.csv",routes.ToString()},{"_agents.csv",people.ToString()},
            {"_events.csv",events.ToString()},{"_floors.csv",floors},{"_hotspots.csv",heat},{".csv",arrivals}};
        if(GameSettings.Trace)all.Add("_trace.csv",path.ToString());
        foreach(var kv in all)File.WriteAllText(Path.Combine(temp,name+kv.Key),kv.Value,Encoding.UTF8);
        File.WriteAllText(Path.Combine(temp,name+".json"),summary,Encoding.UTF8);
        foreach(string ext in all.Keys)File.Move(Path.Combine(temp,name+ext),run+ext);
        File.Move(Path.Combine(temp,name+".json"),run+".json");
        Directory.Delete(temp);
        LastFolder=dir;LastStem=name;Written=true;
        var latest=Path.Combine(dir,"evacuation_result.json");
        try{
            string copy=run+".latest";File.Copy(run+".json",copy);
            if(File.Exists(latest))File.Replace(copy,latest,null);else File.Move(copy,latest);
        }catch(Exception e){Debug.LogWarning("已保存本轮，最近一次副本更新失败 "+e.Message);}
    }
}
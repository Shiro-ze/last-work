using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

// 最小轨迹记录独立于可选的完整采样。仅保留实际位置，不把规划路径当成行走记录。
public sealed class RoundRoutes
{
    public struct SamplePoint
    {
        public Vector3 position;
        public float time;
        public int target,level;
        public string state;
        public string Target=>target<0?"未确定":(char)('A'+target)+" 口";
        public string Location=>$"({position.x:0.0}, {position.z:0.0})";
    }

    public sealed class Track
    {
        public int id;
        public string Name=>id==-1?"玩家 PC":id<-1?"站务 "+(-1-id).ToString("00"):"NPC "+id.ToString("00");
        public string Key=>id==-1?"PC":id<-1?"STAFF_"+(-1-id):"NPC_"+id;
        public string equipment;
        public readonly List<SamplePoint> points=new List<SamplePoint>();
        public SamplePoint last;
        public void Record(SamplePoint current)
        {
            last=current;
            if(points.Count>0){
                var p=points[points.Count-1];
                if(p.level==current.level&&p.target==current.target&&
                   p.state==current.state&&(p.position-current.position).sqrMagnitude<2.25f)return;
            }
            points.Add(current);
        }
    }

    readonly Dictionary<int,Track> tracks=new Dictionary<int,Track>();
    readonly GameFlowManager flow;
    public readonly List<Track> failures=new List<Track>();
    public RoundRoutes(GameFlowManager f){flow=f;}

    void Record(int id,Vector3 position,int target,string state)
    {
        if(!tracks.TryGetValue(id,out var t)){
            t=new Track{id=id,equipment=id<-1?"":flow.crowd.Rescue.Device(id)};
            tracks.Add(id,t);
        }
        t.Record(new SamplePoint{position=position,level=flow.FloorOf(position.y),
            target=target,state=state,time=flow.crowd.Seconds});
    }

    public float LastValidTime {get;private set;}
    // 使用未越过截止线的最后一帧，消除低帧率下导航已提前推进造成的两表偏差。
    public Vector3 Position(EvacueeAgent a)
    {
        if(flow.crowd.PastLimit&&tracks.TryGetValue(a.Id,out var t))return t.last.position;
        return a.transform.position;
    }

    public void StaffPoint(StationResponse.Worker w){
        Record(w.TrackId,w.nav.transform.position,w.target,w.State);
    }
    public SamplePoint LastStaffPoint(StationResponse.Worker w)=>tracks[w.TrackId].last;
    public string StaffExport(){
        var sb=new StringBuilder("time_s,id,level,x,y,z,target,state\n");
        foreach(var w in flow.crowd.Response.workers){
            var t=tracks[w.TrackId];
            void Row(SamplePoint p){
                sb.AppendFormat(CultureInfo.InvariantCulture,"{0:F3},{1},{2},{3:F3},{4:F3},{5:F3},{6},{7}\n",
                    p.time,t.Key,p.level,p.position.x,p.position.y,p.position.z,
                    p.target<0?"":((char)('A'+p.target)).ToString(),p.state);
            }
            foreach(var pt in t.points)Row(pt);
            if(t.points[t.points.Count-1].time!=t.last.time)Row(t.last);
        }
        return sb.ToString();
    }

    public void Sample()
    {
        var c=flow.crowd;
        if(c.PastLimit)return;
        LastValidTime=c.Seconds;
        if(flow.Participating&&!flow.PlayerArrived)
        {
            var p=flow.player.transform.position;
            int target=flow.routeGuide?flow.routeGuide.SelectedExit:-1;
            string state=c.Rescue.PlayerHeld?c.Rescue.PlayerState:MetroControl.IsWatching?"watch":"player";
            Record(-1,p,target,state);
            c.Log.PlayerPoint(p,target,state);
        }
        if(flow.Visiting)c.Log.PlayerPoint(flow.player.transform.position,-1,"visit");
        foreach(var w in c.Response.workers)if(!w.Safe)StaffPoint(w);
        foreach(var a in c.ActiveAgents)Record(a.Id,a.transform.position,a.Target,a.State);
    }

    void Fail(int id)
    {
        var t=tracks[id];
        var previous=t.points[t.points.Count-1];
        if(previous.time!=t.last.time||previous.position!=t.last.position)t.points.Add(t.last);
        failures.Add(t);
    }

    public void CollectFailures()
    {
        if(flow.PlayerFailed){
            Fail(-1);
            var pt=tracks[-1].last;
            flow.crowd.Log.PlayerPoint(pt.position,pt.target,pt.state,true);
        }
        foreach(var agent in flow.crowd.ActiveAgents)Fail(agent.Id);
        foreach(var w in flow.crowd.Response.workers)if(!w.Safe)Fail(w.TrackId);
    }

    public string Floor(int level)=>flow.FloorName(level).Split('（')[0];

    public string Levels(Track track)
    {
        var sequence=new List<string>();
        if(track.equipment!="")sequence.Add(track.equipment);
        int last=0;
        foreach(var pt in track.points){
            if(pt.level==last)continue;
            last=pt.level;
            sequence.Add(Floor(last));
        }
        var start=track.points[0];
        string origin=track.equipment!=""?track.equipment+" · ":"";
        if(sequence.Count==1)return sequence[0]+"  "+start.Location+" 起点";
        if(sequence.Count>4)return origin+Floor(start.level)+" → … → "+Floor(track.last.level);
        return string.Join(" → ",sequence);
    }

    public static string Status(string s)
    {
        switch(s){
            case "rescue":return "等待救援";
            case "staff_ready":return "等待派遣";
            case "staff_respond":return "前往接应";
            case "staff_assist":return "协助转移";
            case "staff_leave":return "站务撤离";
            case "staff_safe":return "站务已到达";
            case "help":return "等候站务";
            case "visit":return "体验漫游";
            case "assisted":return "协助离梯";
            case "waiting":return "尚未起步";
            case "watch":return "俯视停留";
            case "queue":return "等候通行";
            case "stalled":return "滞留";
            case "no_path":case "off_mesh":return "无可用路径";
            case "escalator":return "扶梯上";
            case "planning":return "规划中";
            case "moving":return "行进中";
            default:return "未到出口";
        }
    }

    // 记录末次有效采样时间，跨过截止时间的帧不会增加位移或补记到达。
    public string Export()
    {
        var sb=new StringBuilder("id,result,equipment,sample_s,level,x,y,z,target_exit,state,last_sample\n");
        foreach(var t in failures){
            for(int i=0;i<t.points.Count;i++){
                var p=t.points[i];
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "{0},timeout,{1},{2:F3},{3},{4:F3},{5:F3},{6:F3},{7},{8},{9}\n",
                    t.Key,t.equipment,p.time,Floor(p.level),p.position.x,p.position.y,p.position.z,
                    p.target<0?"":((char)('A'+p.target)).ToString(),p.state,i==t.points.Count-1?1:0);
            }
        }
        return sb.ToString();
    }
}

using System.Globalization;
using System.Text;
using UnityEngine;

// 每轮独立的出口负载。估计值是教学仿真的相对等待代价，未用实际车站数据标定。
internal sealed class ExitLoad
{
    readonly CrowdManager crowd;
    readonly int[] assigned,near,slow,departed,previous;
    readonly float[] penalty;
    readonly int[] target;
    int mask=-1;
    float next,previousTime;
    readonly StringBuilder rows=new StringBuilder("time_s,exit,open,assigned,near,slow,arrivals_since_last,penalty_s\n");
    internal string Csv=>rows.ToString();
    internal int Switches {get;private set;}
    internal int Peak {get;private set;}
    internal int Samples {get;private set;}
    internal ExitLoad(CrowdManager owner){
        crowd=owner;
        int n=owner.Destinations.Length;
        assigned=new int[n];near=new int[n];slow=new int[n];
        departed=new int[n];previous=new int[n];penalty=new float[n];
        target=new int[GameSettings.Count];
        for(int i=0;i<target.Length;i++)target[i]=-1;
    }
    // 一人只占一个名额。寻路成功当帧就记账，避免同一帧内的整批乘客都选到一个口。
    internal void Reserve(int id,int gate){
        int old=target[id];
        if(old==gate)return;
        if(old>=0)assigned[old]--;
        if(gate>=0){
            assigned[gate]++;
            if(old>=0&&GameSettings.IsOpen(old))Switches++;
        }
        target[id]=gate;
    }
    internal void Arrive(int id,int gate){
        Reserve(id,-1);
        departed[gate]++;
    }
    internal void Sample(){
        float now=crowd.Seconds;
        bool changed=mask!=GameSettings.Mask;
        if(!changed&&now<next)return;
        next=now+.5f;
        float dt=Mathf.Max(.01f,now-previousTime);
        previousTime=now;
        System.Array.Clear(near,0,near.Length);
        System.Array.Clear(slow,0,slow.Length);
        foreach(var a in crowd.ActiveAgents){
            int k=target[a.Id];
            if(k<0||!GameSettings.IsOpen(k))continue;
            Vector3 d=a.transform.position-crowd.Destinations[k].position;
            if(Mathf.Abs(d.y)>2f||d.sqrMagnitude>144)continue;
            near[k]++;
            if(a.State=="queue"||a.State=="stalled")slow[k]++;
        }
        foreach(var w in crowd.Response.workers){
            if(w.Safe||w.target<0||!w.leaving||!GameSettings.IsOpen(w.target))continue;
            Vector3 d=w.nav.transform.position-crowd.Destinations[w.target].position;
            if(Mathf.Abs(d.y)<2f&&d.sqrMagnitude<144)near[w.target]++;
        }
        for(int k=0;k<assigned.Length;k++){
            int outCount=departed[k]-previous[k];previous[k]=departed[k];
            bool open=GameSettings.IsOpen(k);
            // 出口附近排队和低速人数提高成本，近期通行抵消部分积压。平滑掉单帧波动。
            float wait=Mathf.Max(0,near[k]*.56f+slow[k]*1.15f-Mathf.Min(near[k]*.5f,outCount*.6f/dt));
            if(!open||(mask&(1<<k))==0)penalty[k]=0;
            else penalty[k]=Mathf.Lerp(penalty[k],wait,1-Mathf.Exp(-dt/2));
            if(open)Peak=Mathf.Max(Peak,assigned[k]);
            if(GameSettings.Trace)rows.AppendFormat(CultureInfo.InvariantCulture,
                "{0:F3},{1},{2},{3},{4},{5},{6},{7:F3}\n",now,(char)('A'+k),open?1:0,assigned[k],near[k],slow[k],outCount,open?Cost(k,-1):0);
        }
        mask=GameSettings.Mask;Samples++;
    }
    internal float Cost(int k,int id){
        int count=assigned[k]-(id>=0&&target[id]==k?1:0);
        // 少量在途人员可以分散到达，密集队伍超过均分目标后加大分流力度。
        int gates=0;
        for(int i=0;i<assigned.Length;i++)if(GameSettings.IsOpen(i))gates++;
        float share=crowd.RemainingCrowd/(float)Mathf.Max(1,gates);
        return penalty[k]+.36f*count+.72f*Mathf.Max(0,count-share-2);
    }
}
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

// 独立运行版的批量实验入口，通过命令行指定实验组合并隔离输出目录。
// Runs only with an explicit player argument. Participant settings and data stay separate.
public class StudyRunner : MonoBehaviour
{
    string mode,dir;
    int problems;
    float rate;
    static readonly int[] RateOrder={1,2,4,4,2,1};
    readonly List<int[]> jobs=new List<int[]>();
    // 在首个场景加载前检查参数，只有匹配支持的模式才创建跨场景执行器。
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install(){
        if(Application.isEditor)return;
        var args=System.Environment.GetCommandLineArgs();
        int i=System.Array.IndexOf(args,"-metroStudy");if(i<0||i+1>=args.Length)return;
        string m=args[i+1];
        if(!new[]{"matrix","paired","diagnosis","walk","quick","boundary","up","matched","rates","crowdwalk","support","devices","switch","visits","capacity","staff","density","teams","balance","corridor","handoff","stress"}.Contains(m))return;
        GameSettings.SetTesting(true);Application.runInBackground=true;
        var go=new GameObject("Study");DontDestroyOnLoad(go);
        var r=go.AddComponent<StudyRunner>();r.mode=m;
        r.dir=Path.Combine(GameSettings.DirectoryPath,m+"_"+System.DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff"));
        GameSettings.BatchFolder=r.dir;
        Directory.CreateDirectory(r.dir);
        r.rate=m=="walk"||m=="crowdwalk"||m=="paired"||m=="diagnosis"?1:3;
    }
    // 每次追加进度，便于从报告中定位未通过的轮次。
    void Report(string msg){File.AppendAllText(Path.Combine(dir,"study.txt"),msg+"\n");}
    // 每项任务按固定顺序保存车站、灾情、人数、出口、种子、策略和分布参数。
    void Queue(int station,int scenario,int count,int exit,int seed=42,int policy=0,int spread=0){
        jobs.Add(new[]{station,scenario,count,exit,seed,policy,spread});
    }
    // 只在命令行压力测试中启用。用与以往近距抽查相同的根节点欧氏距离，
    // 同时检查相邻帧内相对位移的最近点，以区分穿行和瞬时挤靠。
    sealed class Audit {
        readonly CrowdManager crowd;
        readonly Vector3[] previous,now;
        readonly int staffStart,playerIndex;
        readonly bool[] known;
        readonly int[] ids;
        readonly System.Text.StringBuilder samples=new System.Text.StringBuilder(
            "frame,time_s,id1,id2,gap_m,linear_min_m,x1,y1,z1,x2,y2,z2,state1,state2\n");
        static readonly System.Globalization.CultureInfo ci=System.Globalization.CultureInfo.InvariantCulture;
        int frames,close,sweep,watch;
        float nearest=float.MaxValue,minStaff=float.MaxValue,minPC=float.MaxValue;
        public Audit(CrowdManager owner){
            crowd=owner;staffStart=owner.TotalCrowd;playerIndex=staffStart+owner.Response.workers.Count;
            int size=playerIndex+1;
            previous=new Vector3[size];now=new Vector3[size];known=new bool[size];ids=new int[size];
        }
        string Label(int id)=>id==playerIndex?"PC":id>=staffStart?"STAFF_"+(id-staffStart+1):"NPC_"+id;
        string State(int id){
            if(id==playerIndex)return "player";
            if(id>=staffStart)return crowd.Response.workers[id-staffStart].State;
            foreach(var a in crowd.ActiveAgents)if(a.Id==id)return a.State;
            return "";
        }
        public void Sample(){
            if(!crowd||crowd.PastLimit||crowd.Flow.IsFinished||!crowd.AlarmTriggered||Time.timeScale==0)return;
            int count=0;
            var agents=crowd.ActiveAgents;
            for(int k=0;k<agents.Count;k++){
                var a=agents[k];ids[count++]=a.Id;now[a.Id]=a.transform.position;
            }
            for(int k=0;k<crowd.Response.workers.Count;k++){
                var w=crowd.Response.workers[k];
                if(!w.Safe){ids[count++]=staffStart+k;now[staffStart+k]=w.nav.transform.position;}
            }
            if(crowd.Flow.PlayerPresent&&!crowd.Flow.PlayerArrived){
                ids[count++]=playerIndex;now[playerIndex]=crowd.Flow.player.transform.position;
            }
            frames++;
            for(int i=0;i<count;i++){
                int a=ids[i];
                for(int j=i+1;j<count;j++){
                    int b=ids[j];
                    Vector3 d=now[b]-now[a];
                    float square=d.sqrMagnitude;
                    if(b==playerIndex)minPC=Mathf.Min(minPC,square);
                    else if(b>=staffStart)minStaff=Mathf.Min(minStaff,square);
                    else nearest=Mathf.Min(nearest,square);
                    float swept=square;
                    if(known[a]&&known[b]){
                        Vector3 old=previous[b]-previous[a],change=d-old;
                        float len=change.sqrMagnitude;
                        if(len>1e-8f&&square<2*len+.5f)
                            swept=(old+change*Mathf.Clamp01(-Vector3.Dot(old,change)/len)).sqrMagnitude;
                    }
                    if(square<.5f*.5f)watch++;
                    if(square<.35f*.35f)close++;
                    if(swept>=.35f*.35f&&square>=.35f*.35f)continue;
                    sweep++;
                    if(sweep<=2000)samples.AppendFormat(ci,"{0},{1:F4},{2},{3},{4:F5},{5:F5},{6:F3},{7:F3},{8:F3},{9:F3},{10:F3},{11:F3},{12},{13}\n",
                        frames,crowd.Seconds,Label(a),Label(b),Mathf.Sqrt(square),Mathf.Sqrt(swept),
                        now[a].x,now[a].y,now[a].z,now[b].x,now[b].y,now[b].z,State(a),State(b));
                }
            }
            for(int i=0;i<count;i++){int a=ids[i];previous[a]=now[a];known[a]=true;}
        }
        static string Metres(float squared)=>squared==float.MaxValue?"":Mathf.Sqrt(squared).ToString("F5",ci);
        public bool Save(string dir,int index){
            string name=ExperimentLog.LastStem??("round_"+index);
            string path=Path.Combine(dir,"density.csv");
            if(!File.Exists(path))File.WriteAllText(path,"run,record,station,seed,npc,staff,frames,min_npc_m,min_staff_m,min_pc_m,pair_frames_under_050,pair_frames_under_035,sweeps_under_035,npc_arrived,staff_arrived,time_s\n");
            File.AppendAllText(path,string.Format(ci,"{0},{1},{2},{3},{4},{5},{6},{7},{8},{9},{10},{11},{12},{13},{14},{15:F3}\n",
                index,name,GameSettings.StationIndex,GameSettings.Seed,crowd.TotalCrowd,crowd.Response.workers.Count,frames,
                Metres(nearest),Metres(minStaff),Metres(minPC),watch,close,sweep,crowd.EvacuatedCrowd,crowd.Response.Evacuated,crowd.Seconds));
            File.WriteAllText(Path.Combine(dir,name+"_contacts.csv"),samples.ToString());
            return frames>0&&nearest<float.MaxValue&&close==0&&sweep==0;
        }
    }
    Audit audit;
    void LateUpdate(){audit?.Sample();}

    // 按模式展开实验组合，配对实验用相同种子比较不同出口配置。
    void Plan(){
        // 同种子同起点，将距离最短与动态分流配对。接应组还会关闭、恢复首个开放出口。
        // 复跑同一种子。第六轮在第一名乘客登梯时临停，最后一轮在站务接应期间封闭、恢复出口。
        if(mode=="handoff"){
            Queue(0,0,80,1,42,1,1);Queue(0,0,80,1,42,1,1);
            Queue(2,2,80,1,777,1,1);Queue(1,2,80,1,777,1,1);
            Queue(0,0,80,1,137,1,1);Queue(0,0,80,1,42,1,1);Queue(0,0,80,1,42,1,1);
        }
        if(mode=="stress")for(int i=0;i<3;i++){
            Queue(i,0,80,1,137,1,1);
            Queue(i,2,40,1,999,1,1);
        }
        if(mode=="balance")for(int i=0;i<3;i++)for(int policy=0;policy<2;policy++)Queue(i,0,80,-1,42,policy,1);
        if(mode=="corridor")for(int i=0;i<3;i++)Queue(i,0,80,-1,777,1,1);
        if(mode=="density"||mode=="teams")for(int i=0;i<3;i++){
            Queue(i,0,80,1,42,1,1);
            if(mode=="density")Queue(i,2,80,1,777,1,1);
        }
        if(mode=="staff"){
            for(int i=0;i<3;i++)Queue(i,0,20,-1);
            Queue(0,0,20,-1);Queue(1,1,10,-1);Queue(2,0,10,-1);Queue(0,0,10,-1);
        }
        if(mode=="support"||mode=="capacity")for(int i=0;i<4;i++)Queue(0,0,20,-1);
        if(mode=="devices")for(int i=0;i<3;i++)Queue(i,1,10,-1);
        if(mode=="switch"){Queue(1,0,10,-1);Queue(0,0,10,1);}
        if(mode=="visits")Queue(0,0,10,-1);
        if(mode=="up")for(int i=0;i<3;i++)for(int j=0;j<2;j++)Queue(i,0,j==0?40:80,j==0?-1:1,42,j,j);
        if(mode=="matched")for(int i=0;i<3;i++)for(int j=0;j<7;j++)Queue(i,j,20,-1,42,0,0);
        if(mode=="matrix")for(int i=0;i<3;i++)for(int j=0;j<7;j++)Queue(i,j,20,-1,42,j%2,j%2);
        if(mode=="paired")for(int i=0;i<10;i++)for(int j=0;j<2;j++)Queue(1,0,80,(i+j)%2==0?-1:1,42+i);
        if(mode=="diagnosis")for(int z=0;z<2;z++)for(int p=0;p<2;p++)for(int s=0;s<2;s++)Queue(2,0,40,-1,42,p,s+2*z);
        if(mode=="rates")for(int i=0;i<RateOrder.Length;i++)Queue(2,0,80,1,42,1,1);
        if(mode=="crowdwalk")for(int i=0;i<3;i++)Queue(i,0,80,-1);
        if(mode=="walk")for(int i=0;i<3;i++)Queue(i,0,10,-1);
        if(mode=="quick"){Queue(0,0,40,-1);Queue(1,2,80,1);Queue(2,5,80,-1,42,1,1);}
        if(mode=="boundary"){Queue(0,0,10,1);Queue(1,1,80,-1,999,1,1);Queue(2,2,80,1,1,1,1);}
    }
    // 按队列逐场加载，每轮先重置配置，再写入本轮变量。
    IEnumerator Start(){
        Plan();yield return null;
        bool walking=mode=="walk"||mode=="crowdwalk";
        Report(mode+" v"+Application.version+" "+jobs.Count);
        int index=0;
        foreach(int[] j in jobs){
            GameSettings.Preset(-1);
            GameSettings.StationIndex=j[0];GameSettings.Scenario=j[1];GameSettings.Count=j[2];GameSettings.Exit=j[3];
            GameSettings.Seed=j[4];GameSettings.Balanced=j[5]>0;GameSettings.Spread=j[6]%2==1;GameSettings.Baseline=j[6]>=2;
            GameSettings.AllowUp=mode=="up"||mode=="rates"||mode=="density"||mode=="teams";
            if(mode=="rates")rate=RateOrder[index++];
            var support=GameSettings.Support;
            bool extra=mode=="handoff"||mode=="stress";
            if(extra){
                GameSettings.AllowUp=j[1]==0;
                rate=mode=="stress"?4:1;
                if(mode=="stress")GameSettings.Pace=1.6f;
                if(mode=="handoff"&&(index==1||index==6)){
                    support.Preset(3);
                    if(index==6){support.closure=2;support.changeAt=8;}
                }
            }
            if(mode=="teams")support.Preset(3);
            if(mode=="corridor"){
                support.Preset(3);support.closure=1;support.changeAt=8;
            }
            if(mode=="support"||mode=="capacity"){
                support.Preset(index++);GameSettings.Limit=240;
                if(mode=="capacity"){support.injured=15;support.chair=10;}
            }
            if(mode=="devices"||mode=="switch"){
                support.Preset(2);support.chair=support.child=support.injured=support.bags=support.senior=0;
                if(mode=="devices")support.fault=++index;
                else {support.closure=++index;support.changeAt=5;}
                GameSettings.Limit=180;
            }
            if(mode=="staff"){
                support.Preset(2);support.injured=support.chair=0;
                if(index==0)support.senior=support.child=support.bags=0;
                if(index==2){support.closure=2;support.changeAt=3;}
                if(index==3){support.injured=5;support.chair=5;support.staff=8;}
                if(index==4)support.fault=1;
                if(index==6){support.staff=1;support.child=support.senior=support.bags=0;}
                GameSettings.Limit=index==5?1:index==6?90:210;index++;
            }
            GameSettings.FixedClock=!walking;
            GameSettings.Manual=true;GameSettings.Observer=!walking;GameSettings.Trace=!(mode=="staff"&&(index==5||index==7));
            if(mode=="boundary"&&j[0]==1){GameSettings.Toggle(0);GameSettings.Toggle(2);GameSettings.Toggle(4);}
            Report("RUN "+string.Join(" ",j)+" "+GameSettings.OpenExits+" x"+rate);
            yield return SceneManager.LoadSceneAsync(GameSettings.SceneName);
            yield return null;yield return null;
            var f=FindObjectOfType<GameFlowManager>();var c=f.crowd;
            // 通过正式问答接口确认放行，使实验与手动操作共用计时起点。
            if(!walking){Application.targetFrameRate=-1;QualitySettings.vSyncCount=0;MetroControl.SetStep(rate);}
            c.Trigger();var quiz=c.GetComponent<IncidentExercise>();quiz.Respond(quiz.CorrectFirst);quiz.AcknowledgeRescue();quiz.Release();
            Time.timeScale=rate;
            if(extra||mode=="density"||mode=="teams"||mode=="crowdwalk"||mode=="balance"||mode=="corridor"){
                audit=new Audit(c);audit.Sample();
            }
            if(!walking){
                Application.targetFrameRate=-1;QualitySettings.vSyncCount=0;
                MetroControl.SetStep(rate);
            }
            if(mode=="stress"){
                // 指定低帧率输入，使用与实时演练相同的每帧仿真时间上限。
                Time.captureDeltaTime=Mathf.Min(1f/23f,MetroControl.MaxStep/rate);
                Report("requested_hz=23 cap="+MetroControl.MaxStep+" pace="+GameSettings.Pace);
            }
            var env=f.GetComponent<StationEnvironment>();
            if(j[1]!=1&&j[1]!=6&&!GameSettings.Baseline&&!env.Restricted){problems++;Report("FAIL no zone");}
            if(walking){Time.timeScale=1;yield return Walk(f);}
            else{
                // 第七轮仅在自动测试中模拟一名站务受阻，确认乘客全到后仍继续计时。
                if(mode=="staff"&&index==7)c.Response.workers[0].nav.isStopped=true;
                if(mode=="visits"){
                    var control=f.GetComponent<MetroControl>();
                    while(c.Seconds<3)yield return null;
                    control.ToggleView();
                    while(c.Seconds<8)yield return null;
                    control.ToggleView();
                }
                if(mode=="handoff"&&index==5){
                    while(!f.IsFinished&&c.EscalatorTrips==0&&c.Seconds<80)yield return null;
                    var rider=c.ActiveAgents.FirstOrDefault(a=>a.State=="escalator");
                    if(!rider||!c.Escalators.SetSuspended(true)){problems++;Report("FAIL no rider");}
                    else{
                        float start=c.Seconds;var point=rider.transform.position;int trips=c.EscalatorTrips;
                        while(!f.IsFinished&&c.Seconds<start+4)yield return null;
                        if(!rider||Vector3.Distance(point,rider.transform.position)>.005f||
                            trips!=c.EscalatorTrips){problems++;Report("FAIL movement during stop");}
                        c.Escalators.SetSuspended(false);Report("resume after temporary stop "+start);
                    }
                }
                while(!f.IsFinished&&c.Seconds<RoutePolicy.Limit+1)yield return null;
            }
            if(!f.IsFinished)f.EndObservation();
            // 同时检查生成数量、日志落盘、到达条件和实际出口是否合法。
            bool pass=c.TotalCrowd==GameSettings.Count&&ExperimentLog.Written&&
                (walking?f.UsedExit>=0:c.RemainingCrowd==0)&&c.ArrivalExits.All(GameSettings.IsOpen);
            // 上行组还需验证有可用扶梯且确有乘客登梯。
            if(support.enabled){
                var response=c.Response;
                Report("staff="+response.workers.Count+" jobs="+response.Completed+"/"+response.Requested+" riders="+c.Rescue.Assisted+"/"+c.Rescue.Count+" changes="+response.Revision);
                if((mode=="support"||mode=="capacity")&&support.Staff==0)pass=f.TimedOut&&c.RemainingCrowd==response.Requested&&response.Requested>0&&response.Completed==0&&ExperimentLog.Written;
                else pass&=response.Completed==response.Requested;
                if(mode=="staff"&&index==7){
                    pass=f.TimedOut&&c.RemainingCrowd==0&&response.Remaining==1&&response.Requested==0&&
                        f.Routes.failures.Count==1&&f.Routes.failures[0].id==-2&&ExperimentLog.Written;
                }else if(mode=="staff"&&index==6){
                    pass=f.TimedOut&&response.Remaining==support.Staff&&ExperimentLog.Written&&
                        f.Routes.failures.Count(t=>t.id<-1)==support.Staff&&response.Requested==0;
                }else{
                    pass&=response.Remaining==0&&response.workers.All(w=>w.Safe&&w.actual>=0);
                    if(mode=="staff")pass&=response.Requested==(index==4?2:index==5?1:0)&&
                        response.workers.Sum(w=>w.assignments)==response.Requested;
                }
                Report("staff-safe="+response.Evacuated+"/"+response.workers.Count+" last="+response.LastExit);
                pass&=response.workers.Count==support.Staff;
                if(mode=="devices")pass&=c.Rescue.Assisted==c.Rescue.Count&&c.Rescue.Count==(support.fault==3?3:1);
                if(mode=="switch")pass&=response.Revision==2&&GameSettings.BlockedMask==0;
                if(!pass)foreach(var a in c.ActiveAgents.Take(6))Report(a.State+" "+a.Id+" "+a.transform.position);
            }
            if(mode=="visits")pass&=!f.Participating&&!f.Visiting&&f.JoinedAt>=3&&!f.PlayerFailed;
            if(mode=="up"||mode=="rates"||((extra||mode=="density"||mode=="teams")&&j[1]==0)){
                Report("open="+c.OpenEscalators+" boardings="+c.EscalatorTrips);
                if(c.OpenEscalators==0||c.EscalatorTrips==0)pass=false;
                foreach(var a in c.ActiveAgents.Take(4))Report(a.State+" "+a.transform.position);
            }
            if(audit!=null){
                if(mode=="teams"||mode=="corridor")pass&=support.Staff==8&&c.Response.Requested==8;
                if(mode=="corridor")pass&=c.Response.Revision==2&&GameSettings.BlockedMask==0;
                if(mode=="balance")pass&=c.ArrivalExits.Distinct().Count()>1;
                pass&=c.Spacing.RigCount>=c.TotalCrowd&&c.Load.Samples>0;
                Report("outlines="+c.Spacing.Corrections+" residual="+c.Spacing.Residual.Sum()+" deep="+c.Spacing.DeepContacts+
                    " yields="+c.Spacing.YieldCount+" peak="+c.Load.Peak+" changes="+c.Load.Switches);
                if(extra)pass&=c.Passage.Trips>0;
                if(mode=="handoff"&&index==6)pass&=c.Response.Revision==2&&GameSettings.BlockedMask==0;
                if((extra||mode=="density")&&j[1]==2)pass&=c.EscalatorTrips==0;
                bool clear=audit.Save(dir,++index);audit=null;
                if(!clear)Report("CONTACT see density.csv and *_contacts.csv");
                pass&=clear;
            }
            if(!pass)problems++;
            Report((pass?"OK ":"FAIL ")+ExperimentLog.LastStem+" "+ExperimentLog.Reason+" "+c.EvacuatedCrowd+"/"+c.TotalCrowd+" "+c.Seconds);
            yield return null;
        }
        Report("DONE failures="+problems);Application.Quit(problems);
    }
    // 行走测试使用玩家控制器沿蓝线前进，检查导航提示与实际碰撞是否相容。
    // Follow the moving blue guide with the same CharacterController as a user.
    IEnumerator Walk(GameFlowManager f){
        var player=f.player;player.touchMode=true;var last=player.transform.position;
        float stagnant=0;
        var route=GameObject.Find("EscapeRouteLine").GetComponent<LineRenderer>();
        while(!f.IsFinished&&!f.PlayerArrived&&f.crowd.Seconds<f.crowd.LimitSeconds){
            Vector3 p=player.transform.position;
            if((last-p).sqrMagnitude>.12f){last=p;stagnant=0;}else stagnant+=Time.deltaTime;
            if(stagnant>7){
                bool transit=f.crowd.Rescue.PlayerHeld||f.crowd.Escalators.Boarding(p);
                bool queue=f.crowd.ActiveAgents.Any(a=>(a.transform.position-p).sqrMagnitude<2.25f);
                if(stagnant>(transit||queue?60:20)){
                    Report("BLOCKED "+p+" stationary_s="+stagnant+" equipment="+transit+" queue="+queue);
                    break;
                }
            }
            Vector3 look=Vector3.zero;
            // 从最近的路线顶点向前找一个足够远的点，避免在当前点原地转向。
            int nearest=0;float d=999;
            for(int k=0;k<route.positionCount;k++){var delta=route.GetPosition(k)-p;if(delta.sqrMagnitude<d){d=delta.sqrMagnitude;nearest=k;}}
            for(int k=nearest;k<route.positionCount;k++){
                look=route.GetPosition(k)-p;look.y=0;if(look.magnitude>.63f)break;
            }
            // 世界方向换算成玩家局部摇杆输入，短暂停滞时加入横向摆动尝试绕开。
            var dir=player.transform.InverseTransformDirection(look.normalized);
            player.virtualMove=new Vector2(dir.x,dir.z)*.55f;
            if(stagnant>1)player.virtualMove+=new Vector2(Mathf.Sin(stagnant*4),0)*.45f;
            yield return null;
        }
        player.virtualMove=Vector2.zero;
    }
}
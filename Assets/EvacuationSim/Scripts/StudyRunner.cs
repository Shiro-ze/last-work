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
        if(!new[]{"matrix","paired","diagnosis","walk","quick","boundary","up","matched","rates","crowdwalk","support","devices","switch","visits","capacity","staff"}.Contains(m))return;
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
    // 按模式展开实验组合，配对实验用相同种子比较不同出口配置。
    void Plan(){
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
            GameSettings.AllowUp=mode=="up"||mode=="rates";
            if(mode=="rates")rate=RateOrder[index++];
            var support=GameSettings.Support;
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
            if(!walking){
                Application.targetFrameRate=-1;QualitySettings.vSyncCount=0;
                MetroControl.SetStep(rate);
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
            if(mode=="up"||mode=="rates"){
                Report("open="+c.OpenEscalators+" boardings="+c.EscalatorTrips);
                if(c.OpenEscalators==0||c.EscalatorTrips==0)pass=false;
                foreach(var a in c.ActiveAgents.Take(4))Report(a.State+" "+a.transform.position);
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
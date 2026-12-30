#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using System.Collections;
using System.IO;
using System.Linq;

// 仅由编辑器菜单显式启动。在隔离目录中运行，退出播放后恢复此前打开的场景。
public class TimedChecks:MonoBehaviour
{
    const string Key="Metro.RunTimedChecks";
    string report;
    int failures;
    bool wasBackground;
    float oldStep;

    [MenuItem("Tools/Evacuation/Test Timed Exercise")]
    static void Run()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode||SceneManager.GetActiveScene().isDirty)
            throw new System.InvalidOperationException("请先保存场景并退出播放模式。");
        SessionState.SetBool(Key,true);
        EditorApplication.isPlaying=true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        if(!SessionState.GetBool(Key,false))return;
        SessionState.EraseBool(Key);
        GameSettings.SetTesting(true);
        GameSettings.BatchFolder=Path.GetFullPath("work/V290/QA");
        Directory.CreateDirectory(GameSettings.DirectoryPath);
        var obj=new GameObject("TimedChecks");
        DontDestroyOnLoad(obj);
        obj.AddComponent<TimedChecks>();
    }

    void OnDestroy()
    {
        GameSettings.BatchFolder=null;
        GameSettings.SetTesting(false);
        Time.captureDeltaTime=oldStep;
        Application.runInBackground=wasBackground;
    }

    void Log(string s)=>File.AppendAllText(report,s+"\n");
    void Check(bool ok,string text)
    {
        if(!ok)failures++;
        Log((ok?"PASS ":"FAIL ")+text);
    }

    static void Click(string id)=>GameObject.Find(id).GetComponent<Button>().onClick.Invoke();

    // 受助时控制器暂停物理运动，按角色身体尺寸主动检查仍启用的挡板。
    static bool TouchingBarrier(Vector3 p)
    {
        return Physics.OverlapCapsule(p+Vector3.up*.32f,p+Vector3.up*1.43f,
            .32f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
            .Any(hit=>hit.name=="EmergencyBarrier");
    }

    IEnumerator Start()
    {
        wasBackground=Application.runInBackground;
        oldStep=Time.captureDeltaTime;
        Application.runInBackground=true;
        Time.captureDeltaTime=.1f;
        report=Path.Combine(GameSettings.DirectoryPath,"timed-checks.txt");
        File.WriteAllText(report,"START "+System.DateTime.Now.ToString("s")+"\n");
        yield return null;
        yield return SceneManager.LoadSceneAsync("MainMenu");
        yield return null;
        Click("调整参数");
        var input=GameObject.Find("LimitSeconds").GetComponent<InputField>();
        MetroSmokeTest.Capture(GameSettings.DirectoryPath,"parameters");
        input.text="9999";input.onEndEdit.Invoke(input.text);
        Check(GameSettings.Limit==3600,"limit upper bound");
        input.text="0";input.onEndEdit.Invoke(input.text);
        Check(GameSettings.Limit==1,"limit lower bound");
        Click("保存并返回");
        for(int k=0;k<12;k++){
            GameSettings.Preset(-1);
            int station=k%3;
            GameSettings.StationIndex=station;
            GameSettings.Count=k==0?80:10;
            GameSettings.Trace=k==7;
            GameSettings.Manual=true;
            GameSettings.Observer=k==1;
            GameSettings.Scenario=k==5?0:k%7;
            GameSettings.AllowUp=k==5;
            GameSettings.Ride=k==2||k==7||k==10?1:k==3||k==8?3:k==4||k==5?2:0;
            GameSettings.Exit=k==6?1:-1;
            Log("RUN "+k+" "+GameSettings.SceneName+" preset="+GameSettings.Ride);
            yield return SceneManager.LoadSceneAsync(GameSettings.SceneName);
            yield return null;yield return null;
            var f=FindObjectOfType<GameFlowManager>();
            var c=f.crowd;
            var ctl=f.GetComponent<MetroControl>();
            if(k==9){
                var lift=FindObjectOfType<ElevatorInteract>();
                f.player.Teleport(lift.stops[0].position+Vector3.up*.06f,0);
                Check(lift.TryUseElevator(),"ride in progress");
            }
            if(k==11){
                var run=FindObjectsOfType<Transform>().First(t=>t.name=="EscalatorDown"&&t.parent.name.StartsWith("StairBank_"));
                f.player.Teleport((run.Find("EscBottomLanding").position+run.Find("EscTopLanding").position)*.5f+Vector3.up*.08f,0);
            }
            c.Trigger();
            var quiz=c.GetComponent<IncidentExercise>();
            Check(IncidentExercise.Pending&&Time.timeScale==0&&c.Seconds==0,"briefing frozen");
            int limit=k==5?25:k==3||k==4||k==8?16:k==2||k==7||k==9||k==10?8:4;
            GameObject.Find("LimitSeconds").GetComponent<InputField>().text=limit.ToString();
            quiz.Respond(quiz.CorrectFirst);
            if(GameSettings.Ride>0||k==9||k==11){
                Check(c.Rescue.Count==(k==9||k==11?1:2)&&quiz.AwaitingRescue,"rider decision "+c.Rescue.Count);
                if(k==2)MetroSmokeTest.Capture(GameSettings.DirectoryPath,"riders");
                quiz.Release();
                Check(!c.AlarmTriggered,"premature release blocked");
                quiz.AcknowledgeRescue();
            }
            GameObject obstruction=null;
            if(k==10){
                obstruction=new GameObject("TestBlockedLanding");
                obstruction.transform.position=f.player.transform.position;
                obstruction.AddComponent<BoxCollider>().size=new Vector3(8,4,8);
            }
            quiz.Release();
            Check(c.AlarmTriggered&&c.LimitSeconds==limit,"time at release");
            if(k==10){
                Check(c.Rescue.PlayerHeld&&c.ActiveAgents[0].State=="rescue"&&ctl.Observing,"blocked landing waits");
                for(int i=0;i<14;i++)yield return null;
                Check(c.Rescue.WaitTime(-1)>1&&c.Rescue.Assisted==0,"blocked time recorded");
                obstruction.SetActive(false);
            }
            if(c.Rescue.Count>0&&k!=5&&k!=11){
                var last=f.player.transform.position;
                float largest=0;
                bool intersects=false;
                for(int i=0;i<limit*10-6&&!f.IsFinished&&c.Rescue.Assisted<c.Rescue.Count;i++){
                    yield return null;
                    var curr=f.player.transform.position;
                    largest=Mathf.Max(largest,Vector3.Distance(curr,last));
                    intersects|=TouchingBarrier(curr)||TouchingBarrier(c.ActiveAgents[0].transform.position);
                    last=curr;
                }
                Check(c.Rescue.Assisted==c.Rescue.Count&&c.Rescue.MoveTime(-1)>0&&largest<.32f,
                    "continuous transfer step="+largest+" assisted="+c.Rescue.Assisted);
                Check(!intersects,"assisted transfer clear of closed barriers");
                if(k==10)Check(!ctl.Observing&&c.Rescue.Assisted==2,"landing rechecked");
            }
            if(c.Rescue.Count>0){
                Log(c.Rescue.Message+" "+f.player.transform.position);
                if(k==11)Check(c.Rescue.PlayerHeld,"short deadline during transfer");
                else Check(!c.Rescue.PlayerHeld&&!c.ActiveAgents.Any(a=>a.State=="rescue"),"cleared landing");
                Check(FindObjectsOfType<ElevatorInteract>().All(l=>l.Closed&&!l.TryUseElevator()),"no lift boarding");
            }
            yield return null;yield return null;
            Check(GameObject.Find("Countdown")!=null,"visible countdown");
            if(k==0){
                MetroSmokeTest.Capture(GameSettings.DirectoryPath,"timer");
                float saved=c.Seconds;
                Time.timeScale=0;
                yield return null;yield return null;
                Check(c.Seconds==saved,"pause holds clock");
                Time.timeScale=2;
                ctl.ToggleView();
            }
            if(k==5){
                var pc=f.player.transform;
                var npc=c.ActiveAgents[0];
                bool onRun=c.Escalators.FindRide(pc.position,0,out var first);
                Check(onRun&&first.running,"initial running escalator");
                float minimum=float.MaxValue;
                for(int n=0;n<180&&!f.IsFinished;n++){
                    minimum=Mathf.Min(minimum,Vector3.Distance(pc.position,npc.transform.position));
                    yield return null;
                }
                Check(minimum>.5f,"belt headway "+minimum);
                Log("first upper="+first.upper+" pc="+pc.position+" npc="+npc.transform.position);
                Check(c.OpenEscalators>0&&c.EscalatorTrips>0,"upward clearance");
                Check(pc.position.y>=first.upper.y-.3f&&pc.position.z>=first.upper.z+.75f,"player disembark");
                Check(npc.transform.position.y>=first.upper.y-.3f&&npc.Target>=0,"NPC disembark and route");
                f.EndObservation();
                Check(!f.TimedOut&&f.Routes.failures.Count==0&&ExperimentLog.Reason=="manual_stop","early stop");
                continue;
            }
            if(k==6||k==7){
                if(k==6){
                    f.player.Teleport(f.exitPoints[0].position,0);
                    yield return null;yield return null;
                    Check(!f.PlayerArrived,"closed gate ignored");
                }
                f.player.Teleport(f.exitPoints[k==6?1:0].position,0);
                yield return null;yield return null;
                Check(f.PlayerArrived&&!f.IsFinished&&ctl.Observing,"player arrived first");
                if(k==7){
                    foreach(var a in c.ActiveAgents.ToArray())c.OnEvacuated(a,0);
                    yield return null;yield return null;
                    Check(f.IsFinished&&!f.TimedOut&&ExperimentLog.Reason=="all_arrived","everyone arrived");
                    var path=Path.Combine(GameSettings.DirectoryPath,ExperimentLog.LastStem+"_player.csv");
                    Check(File.Exists(path)&&File.ReadLines(path).Last().EndsWith(",arrived"),"player arrival trace");
                    continue;
                }
            }
            if(k==8)foreach(var a in c.ActiveAgents.ToArray())c.OnEvacuated(a,0);
            for(int frame=0;frame<limit*10+15&&!f.IsFinished;frame++)yield return null;
            int expected=c.RemainingCrowd+(k==1||k==6?0:1);
            Check(f.IsFinished&&f.TimedOut&&f.ElapsedTime==limit&&ExperimentLog.Reason=="timeout","deadline");
            Check(f.Routes.failures.Count==expected&&f.PlayerFailed==(k!=1&&k!=6),"failed count "+expected);
            Check(ExperimentLog.Written&&File.Exists(Path.Combine(GameSettings.DirectoryPath,ExperimentLog.LastStem+"_failed_routes.csv")),"export without trace");
            string stem=Path.Combine(GameSettings.DirectoryPath,ExperimentLog.LastStem);
            string json=File.ReadAllText(stem+".json");
            Check(File.ReadLines(stem+"_release.csv").Skip(1).Count()==c.TotalCrowd+(k==1?0:1),"release positions");
            Check(!File.Exists(stem+"_player.csv")&&!File.Exists(stem+"_trace.csv"),"optional traces disabled");
            var final=File.ReadLines(stem+"_failed_routes.csv").Skip(1).Select(x=>x.Split(','))
                .Where(x=>x[10]=="1").ToDictionary(x=>x[0]);
            Check(File.ReadLines(stem+"_agents.csv").Skip(1).Select(x=>x.Split(','))
                .Where(x=>x[13]=="timeout").All(x=>{
                    var pt=final["NPC_"+x[0]];
                    return pt[3]==x[16]&&pt[5]==x[2]&&pt[6]==x[3]&&pt[7]==x[4];
                }),"same final positions and timestamps");
            Check(json.Contains("\"all_arrived_seconds\": null")&&json.Contains("\"format_version\": 3"),"no overall completion on timeout");
            if(k==8)Check(!json.Contains("\"npc_all_arrived_seconds\": null")&&f.PlayerFailed,"NPC-only end time");
            if(k==11)Check(c.Rescue.PlayerHeld&&c.Rescue.MoveTime(-1)>0&&f.PlayerFailed,"assisted timeout counted");
            Check(File.ReadLines(stem+"_agents.csv").Skip(1).All(row=>{
                var cols=row.Split(',');
                return cols[5]==cols[12]&&(cols[13]=="arrived"?cols[5]!="":cols[5]=="");
            }),"actual exits distinct from intended");
            if(k==2&&GameObject.Find("FailedRoutes"))MetroSmokeTest.Capture(GameSettings.DirectoryPath,"history");
            if(k==0&&GameObject.Find("FailedRoutes")){
                MetroSmokeTest.Capture(GameSettings.DirectoryPath,"failed");
                Click("Next");Click("Route0");
                Check(GameObject.Find("BackToList"),"individual history");
                Click("BackToList");Click("Previous");Click("ToggleReport");
                Check(GameObject.Find("Charts"),"original charts");
                Click("ToggleReport");
                Check(GameObject.Find("FailedRoutes"),"return to failures");
                Click("Filter");
                Check(GameObject.Find("Route0")&&!GameObject.Find("Route1"),"PC-only failure filter");
                Click("Route0");Click("BackToList");
            }
        }
        Log("DONE failures="+failures);
        EditorApplication.isPlaying=false;
    }
}
#endif

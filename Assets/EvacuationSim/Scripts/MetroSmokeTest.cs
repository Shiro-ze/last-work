using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using System.Collections;
using System.IO;
using System.Linq;

// Opt in with -metroCheck. The test never writes to the participant's settings or results.
public class MetroSmokeTest:MonoBehaviour
{
    string dir;
    int failures;
#if UNITY_EDITOR
    const string EditorTestKey="MetroSmokeTest.StartOnPlay";
    [UnityEditor.MenuItem("Tools/Evacuation/Test Passengers in Editor")]
    static void RunEditorTest()
    {
        if(UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode ||
           SceneManager.GetActiveScene().name!="MainMenu" || SceneManager.GetActiveScene().isDirty)
            throw new System.InvalidOperationException("请在已保存的 MainMenu 场景中运行测试。");
        UnityEditor.PlayerSettings.bundleVersion="2.2.0";
        UnityEditor.SessionState.SetBool(EditorTestKey,true);
        UnityEditor.EditorApplication.isPlaying=true;
    }
    void OnDestroy(){GameSettings.SetTesting(false);}
#endif
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
#if UNITY_EDITOR
        if(!UnityEditor.SessionState.GetBool(EditorTestKey,false))return;
        UnityEditor.SessionState.EraseBool(EditorTestKey);
#else
        if(!System.Environment.GetCommandLineArgs().Contains("-metroCheck"))return;
#endif
        GameSettings.SetTesting(true);Application.runInBackground=true;
        var go=new GameObject("ReleaseCheck");DontDestroyOnLoad(go);
        go.AddComponent<MetroSmokeTest>();
    }
    void Report(string s){File.AppendAllText(Path.Combine(dir,"report.txt"),s+"\n");}
    void Check(bool b,string label){Report((b?"OK ":"FAIL ")+label);if(!b)failures++;}
    IEnumerator Shot(string n)
    {
        if(Application.isEditor){yield return null;yield return null;yield break;}
        yield return null;yield return new WaitForEndOfFrame();
        // A hidden Windows swap chain can be black. Capture the same scene and UI
        // into a temporary render target without relying on desktop compositing.
        Camera cam=Camera.allCameras.First(x=>x.enabled);
        var rt=RenderTexture.GetTemporary(1280,720,24);
        var prev=RenderTexture.active;
        var shot=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        cam.targetTexture=rt;
        var layers=FindObjectsOfType<Canvas>().Where(x=>x.enabled&&x.renderMode==RenderMode.ScreenSpaceOverlay).ToArray();
        var order=layers.Select(x=>x.sortingOrder).ToArray();
        for(int i=0;i<layers.Length;i++)
        {
            var l=layers[i];l.renderMode=RenderMode.ScreenSpaceCamera;l.worldCamera=cam;
            l.planeDistance=cam.nearClipPlane+.04f;l.sortingOrder=order[i];
        }
        Canvas.ForceUpdateCanvases();cam.Render();RenderTexture.active=rt;
        shot.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);shot.Apply();
        for(int i=0;i<layers.Length;i++){layers[i].renderMode=RenderMode.ScreenSpaceOverlay;layers[i].worldCamera=null;layers[i].sortingOrder=order[i];}
        cam.targetTexture=null;RenderTexture.active=prev;RenderTexture.ReleaseTemporary(rt);
        File.WriteAllBytes(Path.Combine(dir,n+".jpg"),shot.EncodeToJPG(92));Destroy(shot);
    }
    // Run separately with -metroCheck -metroLiftCheck to keep study runs independent.
    IEnumerator CheckLandings()
    {
        int tested=0;
        for(int i=0;i<3;i++)
        {
            GameSettings.StationIndex=i;GameSettings.Observer=false;GameSettings.Manual=true;
            GameSettings.ControlMode=0;GameSettings.Count=20;GameSettings.Exit=-1;
            FindObjectOfType<MainMenuUI>().StartGame();
            while(SceneManager.GetActiveScene().name!=GameSettings.SceneName)yield return null;
            yield return null;yield return null;
            var f=FindObjectOfType<GameFlowManager>();
            var player=f.player;
            foreach(var lift in FindObjectsOfType<ElevatorInteract>())
            {
                for(int k=0;k<lift.stops.Length;k++)
                {
                    var from=lift.stops[k];var to=lift.stops[k==0?1:k-1];
                    string id=GameSettings.SceneName+" "+from.name;
                    player.Teleport(from.position+new Vector3(2.16f,0,-1.49f),180);
                    yield return null;
                    Check(!lift.TryUseElevator(),"side rejected "+id);
                    player.Teleport(from.position+new Vector3(0,0,.28f),180);
                    yield return null;
                    Check(lift.TryUseElevator(),"boarded "+id);
                    float deadline=Time.realtimeSinceStartup+5f;
                    while(player.InputLocked&&Time.realtimeSinceStartup<deadline)yield return null;
                    yield return null;
                    Check(!player.InputLocked&&Vector3.Distance(player.transform.position,to.position)<.33f,
                          "arrived "+id+" => "+to.name+" "+player.transform.position);
                    tested++;
                }
            }
            if(i<2){yield return SceneManager.LoadSceneAsync("MainMenu");yield return null;}
        }
        Check(tested==16,"tested "+tested+" stops");
        Report("DONE failures="+failures);
        Application.Quit(failures==0?0:1);
    }

    IEnumerator CheckGates()
    {
        int total=0;
        for(int i=0;i<3;i++)
        {
            GameSettings.StationIndex=i;GameSettings.Observer=false;GameSettings.Manual=true;
            GameSettings.ControlMode=0;GameSettings.Count=20;GameSettings.Exit=-1;
            FindObjectOfType<MainMenuUI>().StartGame();
            while(SceneManager.GetActiveScene().name!=GameSettings.SceneName)yield return null;
            yield return null;yield return null;
            var player=FindObjectOfType<GameFlowManager>().player;
            var agents=new System.Collections.Generic.List<UnityEngine.AI.NavMeshAgent>();
            var goals=new System.Collections.Generic.List<Vector3>();
            foreach(var row in FindObjectsOfType<FareGateRow>())
            {
                for(int lane=-row.halfCount;lane<=row.halfCount;lane++){
                    var a=row.From(lane);var b=row.To(lane);
                    string id=GameSettings.SceneName+" "+row.name+" "+lane;
                    player.Teleport(a+Vector3.up*.05f,0);
                    player.MoveChecked(b-a);
                    Check(Vector3.Distance(player.transform.position,b)<.19f,"forward "+id);
                    player.Teleport(b+Vector3.up*.05f,0);
                    player.MoveChecked(a-b);
                    Check((player.transform.position.z-row.transform.position.z)*row.Direction(lane)>.20f,"reverse blocked "+id);
                    var marker=new GameObject("GateProbe_"+id);
                    marker.transform.position=a;
                    var nav=marker.AddComponent<UnityEngine.AI.NavMeshAgent>();
                    nav.speed=1.6f;nav.acceleration=6;nav.radius=.315f;nav.height=1.65f;
                    nav.autoTraverseOffMeshLink=true;nav.stoppingDistance=.08f;
                    var reverse=new UnityEngine.AI.NavMeshPath();
                    Check(nav.isOnNavMesh&&nav.Warp(b)&&nav.CalculatePath(a,reverse)&&
                          reverse.status==UnityEngine.AI.NavMeshPathStatus.PathComplete&&
                          reverse.corners.Any(v=>Mathf.Abs(v.x-b.x)>1.3f),"reverse rerouted "+id);
                    Check(nav.Warp(a)&&nav.SetDestination(b),"agent ready "+id);
                    agents.Add(nav);goals.Add(b);
                    total++;
                }
                foreach(int side in new[]{-1,1}){
                    float x=side*(row.Edge+(row.halfHall-row.Edge)*.48f);
                    var pos=row.transform.position+new Vector3(x,.05f,-1.1f);
                    player.Teleport(pos,0);player.MoveChecked(Vector3.forward*2.2f);
                    Check(player.transform.position.z<row.transform.position.z-.2f,"end closed "+row.name+" "+side);
                }
            }
            float end=Time.realtimeSinceStartup+10;
            while(Time.realtimeSinceStartup<end&&agents.Where((a,k)=>Vector3.Distance(a.transform.position,goals[k])>.29f).Any())yield return null;
            for(int k=0;k<agents.Count;k++)Check(Vector3.Distance(agents[k].transform.position,goals[k])<.29f,"agent arrived "+agents[k].name);
            if(i<2){yield return SceneManager.LoadSceneAsync("MainMenu");yield return null;}
        }
        Check(total==122,"tested "+total+" lanes");
        Report("DONE failures="+failures);
        Application.Quit(failures==0?0:1);
    }

    IEnumerator Start()
    {
        dir=GameSettings.DirectoryPath;
        Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,"report.txt"),Application.version+"\n");
        yield return null;
        if(System.Environment.GetCommandLineArgs().Contains("-metroGateCheck"))
        {
            yield return CheckGates();
            yield break;
        }
        if(System.Environment.GetCommandLineArgs().Contains("-metroLiftCheck"))
        {
            yield return CheckLandings();
            yield break;
        }
        yield return Shot("menu");
        GameObject.Find("演示预设").GetComponent<Button>().onClick.Invoke();
        yield return Shot("presets");
        GameObject.Find("取消").GetComponent<Button>().onClick.Invoke();
        GameObject.Find("调整参数").GetComponent<Button>().onClick.Invoke();
        yield return Shot("parameters");
        GameObject.Find("保存并返回").GetComponent<Button>().onClick.Invoke();
        MetroAtlas.Show(0); yield return Shot("library");
        var input=FindObjectOfType<InputField>();input.text="闸机";
        Check(GameObject.Find("02      楼梯与换层")==null&&GameObject.Find("03      站厅与闸机")!=null,"keyword search");
        FindObjectOfType<MetroAtlas>().Close();
        yield return null;
        for(int k=0;k<11;k++)
        {
            int i=k%3;
            GameSettings.StationIndex=i;GameSettings.Observer=k==4;GameSettings.Manual=k!=1;GameSettings.Count=k==4?80:40;
            GameSettings.Exit=k>=3?1:-1;
            int mode=k<5?0:k-4;
            var menu=FindObjectOfType<MainMenuUI>();
            menu.OpenScenarios();
            GameObject.Find("Scenario"+mode).GetComponent<Button>().onClick.Invoke();
            Check(GameSettings.Scenario==mode,"scenario "+IncidentExercise.Current.id);
            if(k==5)yield return Shot("scenarios");
            GameObject.Find("确认灾情").GetComponent<Button>().onClick.Invoke();
            if(k>=5){
                GameSettings.Observer=true;GameSettings.Count=20;GameSettings.Manual=k!=5;
                GameSettings.Exit=-1;
                if(mode==2)Check(!GameSettings.IsOpen(0)&&GameSettings.OpenExits=="BC","flood blocks A");
            }
            GameSettings.ControlMode=k==3?1:0;
            Report("RUN "+i+" "+GameSettings.Count+" "+GameSettings.OpenExits);
            FindObjectOfType<MainMenuUI>().StartGame();
            while(SceneManager.GetActiveScene().name!=GameSettings.SceneName)yield return null;
            yield return null;yield return null;
            var f=FindObjectOfType<GameFlowManager>();
            var c=f.crowd;
            var ctl=FindObjectOfType<MetroControl>();
            Check(c.TotalCrowd==GameSettings.Count,"spawn "+c.TotalCrowd);
            var passengers=c.ActiveAgents.ToArray();
            var origins=passengers.Select(p=>p.transform.position).ToArray();
            var animators=passengers.Select(p=>p.GetComponent<Animator>()).ToArray();
            int configured=animators.Count(a=>a && a.isActiveAndEnabled && a.runtimeAnimatorController &&
                a.parameters.Any(p=>p.name=="Speed" && p.type==AnimatorControllerParameterType.Float));
            Check(configured==GameSettings.Count && passengers.Any(p=>p.name=="Passenger_0"),
                "Passenger_0 and configured animators "+configured+"/"+GameSettings.Count);
            if(i==2&&k<5)Check(c.ActiveAgents.Select(a=>f.FloorOf(a.transform.position.y)).Distinct().Count()==3,"three interchange platforms");
            MetroAtlas.Show(-1);yield return Shot("plan"+k);
            FindObjectOfType<MetroAtlas>().Close();yield return null;
            if(GameSettings.Manual)c.Trigger();
            float deadline=Time.realtimeSinceStartup+20;
            while(!IncidentExercise.Pending&&Time.realtimeSinceStartup<deadline)yield return null;
            var exercise=c.GetComponent<IncidentExercise>();
            Check(exercise&&IncidentExercise.Pending&&Time.timeScale==0&&!c.AlarmTriggered,"await clearance");
            if(!exercise){Report("FAIL missing exercise");Application.Quit(2);yield break;}
            if(k==0||k>=5)yield return Shot("quiz"+mode);
            GameObject.Find(exercise.CorrectFirst?"ResponseB":"ResponseA").GetComponent<Button>().onClick.Invoke();
            exercise.Release();
            Check(!exercise.Ready&&!c.AlarmTriggered&&exercise.Corrections==1&&c.Seconds==0,"incorrect response held");
            GameObject.Find(exercise.CorrectFirst?"ResponseA":"ResponseB").GetComponent<Button>().onClick.Invoke();
            Check(exercise.Ready&&!c.AlarmTriggered,"requires staff clearance");
            if(k==6||k==10)yield return Shot("release"+mode);
            GameObject.Find("Clearance").GetComponent<Button>().onClick.Invoke();
            Check(exercise.Released&&!IncidentExercise.Pending&&c.AlarmTriggered&&Time.timeScale>0,"released");
            if(k==0)
            {
                var settings=FindObjectOfType<SettingsPanelUI>();
                settings.Open();yield return Shot("settings");
                Check(Time.timeScale==0,"settings pause");
                settings.Close();
            }
            yield return new WaitForSeconds(4.8f);
            int walking=0;
            for(int j=0;j<passengers.Length;j++)
                if(passengers[j] && animators[j] && animators[j].isInitialized &&
                   animators[j].GetFloat("Speed")>.05f &&
                   animators[j].GetCurrentAnimatorClipInfoCount(0)>0 &&
                   (passengers[j].transform.position-origins[j]).sqrMagnitude>.01f)
                    walking++;
            int moving=passengers.Count(p=>p&&p.GetComponentInParent<UnityEngine.AI.NavMeshAgent>().velocity.magnitude>.05f);
            Check(walking>0&&walking+2>=moving,"moving with active animation "+walking+"/"+passengers.Length);
            if(mode!=1&&mode!=6)Check(f.GetComponent<StationEnvironment>().Restricted,"zone active");
            if(k==0){
                f.ConfirmLeave(true);yield return null;
                Check(Time.timeScale==0&&GameFlowManager.Confirming,"confirm before restart");
                GameObject.Find("Cancel").GetComponent<Button>().onClick.Invoke();yield return null;
                Check(Time.timeScale>0&&!GameFlowManager.Confirming,"cancel restart");
            }
            if(k==0){var map=FindObjectOfType<MiniMapUI>();map.ToggleExpanded();yield return Shot("map");map.ToggleExpanded();}
            yield return Shot("walk"+k);
            Check(c.AlarmTriggered,"alarm");
            var es=FindObjectOfType<EscalatorSystem>();
            Check(es && es.Stopped && FindObjectsOfType<EscalatorRideZone>().All(z=>!z.GetComponent<Collider>().enabled),"stopped escalators");
            Check(FindObjectsOfType<ElevatorInteract>().All(e=>!e.TryUseElevator()),"lift refused");
            Check(GameObject.Find("EmergencyBarrier")!=null,"physical barriers");
            if(!MetroControl.IsWatching){
                var route=GameObject.Find("EscapeRouteLine");
                var line=route?route.GetComponent<LineRenderer>():null;
                Check(line&&line.positionCount>2&&f.exitPoints.Select((goal,id)=>GameSettings.IsOpen(id)&&
                    Vector3.Distance(goal.position,line.GetPosition(line.positionCount-1))<1.6f).Any(v=>v),"guide reaches open exit");
            }
            ctl.Pause();float seconds=c.Seconds;yield return null;yield return null;
            Check(c.Seconds==seconds,"pause");ctl.Pause();
            if(k==3)
            {
                // Physically traverse the central staircase via the character controller.
                f.player.Teleport(new Vector3(0,-4.35f,-21.6f),0);
                f.player.virtualMove=Vector2.up;float began=Time.time;
                while(f.player.transform.position.z< -7.7f && Time.time-began<7f)yield return null;
                f.player.virtualMove=Vector2.zero;
                Check(f.FloorOf(f.player.transform.position.y)==2,"walked stairs "+f.player.transform.position);
                f.player.Teleport(f.exitPoints[0].position,0);
                yield return null;yield return null;
                Check(!f.IsFinished,"closed A ignored");
                f.player.Teleport(f.exitPoints[1].position,0);
                yield return null;yield return null;
                Check(f.IsFinished&&f.UsedExit==1,"player at B");
            }
            else
            {
                if(!ctl.Observing)ctl.ToggleView();
                yield return Shot("overview"+k);
                ctl.ChangeFloor(-1);
                if(k==2){ctl.ChangeFloor(-6);yield return Shot("exits");}
                Check(ctl.Observing,"observer");
                Time.timeScale=6;
                float last=0;
                while(!f.IsFinished&&c.Seconds<RoutePolicy.Limit)
                {
                    if(c.Seconds>last+30)
                    {
                        last=c.Seconds; Report("t="+last.ToString("F1")+" arrived="+c.EvacuatedCrowd);
                    }
                    yield return null;
                }
                if(!f.IsFinished)f.EndObservation();
                Check(c.TotalCrowd==c.EvacuatedCrowd,"arrived "+c.EvacuatedCrowd+" in "+c.Seconds.ToString("F2"));
                foreach(var a in c.ActiveAgents.Take(5))
                {
                    var nav=a.GetComponentInParent<UnityEngine.AI.NavMeshAgent>();
                    Report("stranded "+a.name+" "+a.transform.position+" "+nav.pathStatus+" "+nav.remainingDistance+" "+nav.destination);
                }
            }
            Check(f.Stats.HasResult&&ExperimentLog.Written&&File.Exists(Path.Combine(dir,ExperimentLog.LastStem+".json")),"export");
            yield return Shot("result"+k);
            GameObject.Find("Menu").GetComponent<Button>().onClick.Invoke();
            yield return null;yield return null;
        }
        Report("DONE failures="+failures);
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying=false;
#else
        Application.Quit(failures);
#endif
    }
}


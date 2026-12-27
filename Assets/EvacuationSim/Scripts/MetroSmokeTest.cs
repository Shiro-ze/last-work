using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using System.Collections;
using System.IO;
using System.Linq;

// Opt in with -metroCheck. The test never writes to the participant's settings or results.
// 自动回归入口，按选定模式检查界面、场景设施、演练流程和结果文件。
public class MetroSmokeTest:MonoBehaviour
{
    string dir;
    int failures;
#if UNITY_EDITOR
    const string EditorTestKey="MetroSmokeTest.StartOnPlay";
    // 编辑器菜单只安排一次测试，已在播放或切换状态时避免重复启动。
    [UnityEditor.MenuItem("Tools/Evacuation/Test Passengers in Editor")]
    static void RunEditorTest()
    {
        if(UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode ||
           SceneManager.GetActiveScene().name!="MainMenu" || SceneManager.GetActiveScene().isDirty)
            throw new System.InvalidOperationException("请在已保存的 MainMenu 场景中运行测试。");
        UnityEditor.PlayerSettings.bundleVersion="2.4.0";
        UnityEditor.SessionState.SetBool(EditorTestKey,true);
        UnityEditor.EditorApplication.isPlaying=true;
    }
    // 测试对象销毁时清除测试模式，使后续普通运行重新读取用户配置。
    void OnDestroy(){GameSettings.SetTesting(false);}
#endif
    // 编辑器通过会话标志启动，独立运行版通过命令行显式启动。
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
    // 各项断言写入同一报告，累计失败数供批量运行时判断结果。
    void Report(string s){File.AppendAllText(Path.Combine(dir,"report.txt"),s+"\n");}
    // 断言失败时累加计数并保留检查项名称，便于汇总多项故障。
    void Check(bool b,string label){Report((b?"OK ":"FAIL ")+label);if(!b)failures++;}
    // 在帧末采集画面，编辑器分支只等待界面稳定。
    IEnumerator Shot(string n)
    {
        if(Application.isEditor){yield return null;yield return null;yield break;}
        yield return null;yield return new WaitForEndOfFrame();
        Capture(dir,n);
    }

    internal static void Capture(string dir,string n)
    {
        // 隐藏窗口可能无法直接截屏，因此将场景和界面临时绘制到离屏目标。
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
        // 恢复画布原来的覆盖显示方式，防止截图影响后续交互检查。
        for(int i=0;i<layers.Length;i++){layers[i].renderMode=RenderMode.ScreenSpaceOverlay;layers[i].worldCamera=null;layers[i].sortingOrder=order[i];}
        cam.targetTexture=null;RenderTexture.active=prev;RenderTexture.ReleaseTemporary(rt);
        File.WriteAllBytes(Path.Combine(dir,n+".jpg"),shot.EncodeToJPG(92));Destroy(shot);
    }
    // Run separately with -metroCheck -metroLiftCheck to keep study runs independent.
    // 逐个验证电梯停靠点，覆盖侧面拒绝、门前允许及到站后的玩家解锁。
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
        // 同时核对已测试的停靠点总数，防止漏掉整组设备却误报通过。
        Check(tested==16,"tested "+tested+" stops");
        Report("DONE failures="+failures);
        Application.Quit(failures==0?0:1);
    }

    // 遍历三站闸机，分别验证玩家控制器和导航代理的单向通行。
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
                    // 逆向尝试后应仍停在原侧，避免只验证正向通过就认定闸机正确。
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
        // 用预期通道总数检查场景覆盖范围。
        Check(total==122,"tested "+total+" lanes");
        Report("DONE failures="+failures);
        Application.Quit(failures==0?0:1);
    }

    // 对照不同车站与灾情下的设备提示、实际开关、登梯输送和闸机放行。
    IEnumerator CheckEmergencyEquipment(){
        for(int k=0;k<10;k++){
            int station=k%3;
            int mode=k<3?0:k-3;
            GameSettings.Preset(-1);GameSettings.StationIndex=station;GameSettings.Manual=true;
            GameSettings.Count=20;GameSettings.Observer=false;
            var menu=FindObjectOfType<MainMenuUI>();menu.OpenScenarios();
            GameObject.Find("Scenario"+mode).GetComponent<Button>().onClick.Invoke();
            if(k<3)GameObject.Find("EscalatorPolicy").GetComponent<Button>().onClick.Invoke();
            Check(GameSettings.AllowUp==(k<3),"scenario switch "+k);
            if(k==0||k==4)yield return Shot("select"+k);
            GameObject.Find("确认灾情").GetComponent<Button>().onClick.Invoke();
            menu.StartGame();
            while(SceneManager.GetActiveScene().name!=GameSettings.SceneName)yield return null;
            yield return null;yield return null;
            var flow=FindObjectOfType<GameFlowManager>();
            var crowd=flow.crowd;var player=flow.player;
            if(k==3){
                var lift=FindObjectOfType<ElevatorInteract>();
                player.Teleport(lift.stops[0].position+Vector3.up*.05f,0);
                Check(lift.TryUseElevator(),"normal lift before alarm");
            }
            crowd.Trigger();
            var quiz=crowd.GetComponent<IncidentExercise>();
            // 问答期间需保持计时未开始、玩家已解锁且直梯不可用。
            Check(IncidentExercise.Pending&&!crowd.AlarmTriggered&&!player.InputLocked,"decision held "+k);
            var esc=GameObject.Find("EscalatorStatus").GetComponent<Text>();
            var liftStatus=GameObject.Find("LiftStatus").GetComponent<Text>();
            Report("equipment "+k+" open="+crowd.OpenEscalators);
            Check(esc.text==(k<3?"待指令":"停用")&&liftStatus.text=="停用","hint before "+k);
            Check(FindObjectsOfType<ElevatorInteract>().All(l=>l.Closed&&!l.TryUseElevator()),"lift blocked "+k);
            Check((crowd.OpenEscalators>0)==(k<3),"up plan "+k);
            Check(FindObjectsOfType<EscalatorRideZone>().All(z=>!z.GetComponent<Collider>().enabled),"hold all "+k);
            if(k==0||k>=3)yield return Shot(k==0?"quizUp":"quiz"+mode);
            quiz.Respond(!quiz.CorrectFirst);quiz.Release();
            // 先故意答错再纠正，验证暂停状态、纠错次数与放行条件。
            Check(!quiz.Ready&&!crowd.AlarmTriggered&&quiz.Corrections==1&&Time.timeScale==0,"retry held "+k);
            quiz.Respond(quiz.CorrectFirst);
            Check(quiz.Ready&&esc.text==(k<3?"限上行":"停用")&&liftStatus.text=="停用","hint cleared "+k);
            if(k==0||k>=3)yield return Shot(k==0?"releaseUp":"release"+mode);
            quiz.AcknowledgeRescue();
            quiz.Release();yield return null;yield return null;
            var es=crowd.Escalators;
            // 放行后检查可乘梯数与启用的触发区数量一致。
            Check(es.Released&&FindObjectsOfType<EscalatorRideZone>().Count(z=>z.GetComponent<Collider>().enabled)==es.OpenCount,"zones "+k);
            Check(FindObjectsOfType<Transform>().Where(t=>t.name=="EscalatorDown").All(t=>t.Find("EmergencyBarrier").gameObject.activeSelf),"down blocked "+k);
            Check(GameObject.Find("ReleasedGateSignals")&&!GameObject.Find("NormalGateSignals"),"signs "+k);
            if(k<3){
                foreach(var row in FindObjectsOfType<FareGateRow>()){
                    for(int j=-row.halfCount;j<=row.halfCount;j++){
                        var a=row.From(j);var b=row.To(j);player.Teleport(a+Vector3.up*.06f,0);player.MoveChecked(b-a);
                        var path=new UnityEngine.AI.NavMeshPath();
                        Check(row.Released&&row.Direction(j)==row.Side&&Vector3.Distance(player.transform.position,b)<.2f&&
                            UnityEngine.AI.NavMesh.CalculatePath(a,b,UnityEngine.AI.NavMesh.AllAreas,path)&&path.status==UnityEngine.AI.NavMeshPathStatus.PathComplete&&
                            path.corners.All(v=>Mathf.Abs(v.x-b.x)<.8f),"free lane "+station+" "+row.name+" "+j);
                    }
                }
                if(k==0){
                    player.Teleport(new Vector3(5.4f,.08f,15),0);
                    yield return Shot("gates");
                }
                var run=FindObjectsOfType<Transform>().FirstOrDefault(t=>t.name=="EscalatorUp"&&!t.Find("EmergencyBarrier").gameObject.activeSelf);
                if(run){
                    var low=run.Find("EscBottomLanding").position;
                    var high=run.Find("EscTopLanding").position;
                    player.Teleport(low+Vector3.up*.08f-Vector3.forward*3.4f,0);
                    yield return Shot("boarding"+k);
                    player.Teleport(high+Vector3.up*.12f+Vector3.forward*.63f,180);
                    for(int j=0;j<15;j++)player.MoveChecked(Vector3.back*.1f);
                    // 到达上端平台后继续验证逆向输入不能把玩家带回梯段。
                    Check(player.transform.position.z>=high.z+.20f,"no reverse "+k);
                    player.Teleport(low+Vector3.up*.12f+Vector3.forward*.14f,0);
                    player.touchMode=true;
                    float start=Time.time;
                    Time.timeScale=3;
                    while(Time.time-start<21f&&player.transform.position.z<high.z+.16f)yield return null;
                    Time.timeScale=1;
                    Check(player.transform.position.z>=high.z+.12f&&Mathf.Abs(player.transform.position.y-high.y)<.25f,"assisted up "+k+" "+player.transform.position+" goal "+high);
                }
            }
            yield return SceneManager.LoadSceneAsync("MainMenu");yield return null;
        }
        Report("DONE failures="+failures);Application.Quit(failures);
    }

    // 先分派设备专项测试，未指定专项时运行完整的菜单与场景流程。
    IEnumerator Start()
    {
        dir=GameSettings.DirectoryPath;
        Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,"report.txt"),Application.version+"\n");
        yield return null;
        if(System.Environment.GetCommandLineArgs().Contains("-metroEquipmentCheck")){
            yield return CheckEmergencyEquipment();yield break;
        }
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
        // 先覆盖菜单、图册等页面，再进入各车站的演练用例。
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
        // 前几轮覆盖火灾的不同操作方式，其余轮次轮换车站并覆盖其他灾情。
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
            // 除生成总数外还要核对乘客模型和动画控制器，防止外观异常被人数检查漏掉。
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
            // 沿实际答题与确认接口推进，分阶段检查暂停、计时和放行。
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
            // 比较已移动与有步行动画的乘客数量，允许少量状态切换延迟。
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
                // 检查路线末端是否对应开放出口，并验证暂停期间模拟秒数保持不变。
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
                Check(f.PlayerArrived&&f.UsedExit==1,"player at B");
                if(!f.IsFinished)f.EndObservation();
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
                while(!f.IsFinished&&c.RemainingCrowd>0&&c.Seconds<RoutePolicy.Limit)
                {
                    if(c.Seconds>last+30)
                    {
                        last=c.Seconds; Report("t="+last.ToString("F1")+" arrived="+c.EvacuatedCrowd);
                    }
                    yield return null;
                }
                if(!f.IsFinished)f.EndObservation();
                // 未能全员到达时记录在途代理的目标等状态，方便定位卡住的路径。
                Check(c.TotalCrowd==c.EvacuatedCrowd,"arrived "+c.EvacuatedCrowd+" in "+c.Seconds.ToString("F2"));
                foreach(var a in c.ActiveAgents.Take(5))
                {
                    var nav=a.GetComponentInParent<UnityEngine.AI.NavMeshAgent>();
                    Report("stranded "+a.name+" "+a.transform.position+" "+nav.pathStatus+" "+nav.remainingDistance+" "+nav.destination);
                }
            }
            // 结算必须同时产生统计结果和落盘文件。
            Check(f.Stats.HasResult&&ExperimentLog.Written&&File.Exists(Path.Combine(dir,ExperimentLog.LastStem+".json")),"export");
            yield return Shot("result"+k);
            GameObject.Find("Menu").GetComponent<Button>().onClick.Invoke();
            yield return null;yield return null;
        }
        // 最后输出失败计数，编辑器结束播放，独立运行版返回测试结果。
        Report("DONE failures="+failures);
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying=false;
#else
        Application.Quit(failures);
#endif
    }
}


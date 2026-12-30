using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using System.Collections.Generic;

// Runtime controls shared by the three stations. Observation uses a horizontal
// slice through the 3D scene so the upper decks never cover the selected floor.
// 协调玩家视角和按楼层观察的俯视相机，管理演练倍速、暂停与数据叠加。
public class MetroControl:MonoBehaviour
{
    static MetroControl current;
    GameFlowManager flow;
    Camera first,overhead;
    TouchControls touch;
    SettingsPanelUI settings;
    MiniMapUI map;
    AudioSource speaker;
    Canvas hud;
    RectTransform overlay;
    Text countdown;
    int shownSecond=-1;
    Text supportInfo;
    Text status,summary,viewText,pauseLabel,speedLabel;
    Button start;
    GameObject floors;
    int floor;
    float zoom=1f;
    Vector2 focus;
    bool heat=true;
    Text heatLabel;
    GameObject[] badges;
    bool minimal;
    // 紧凑模式减少常驻信息，让俯视图留出更多可观察区域。
    public void Compact(){
        minimal=!minimal;flow.ui.Compact(minimal);
        status.transform.parent.gameObject.SetActive(!minimal);
    }
    // 热力显示只切换绘制方式，统计模块仍按原来的间隔采样。
    void Heat(){heat=!heat;heatLabel.text=heat?"H 热力图 开":"H 热力图 关";}
    float rate=1;
    bool paused;
    readonly List<Image> dots=new List<Image>();
    // 其他输入组件通过这些状态判断当前是否由观察视图或弹窗接管。
    public bool Observing{get;private set;}
    public static bool IsWatching=>current&&current.Observing;
    public static bool Blocked=>GameFlowManager.Confirming||IncidentExercise.Pending||MetroAtlas.Visible||(current&&(current.paused||current.Observing||current.settings&&current.settings.IsOpen||current.flow.IsFinished));
    static Color teal=new Color32(92,237,204,255);
    static Color navy=new Color32(11,36,47,248);
    // 创建工具栏按钮并关闭自动焦点导航，避免游戏方向键切换按钮。
    Button Tool(Transform parent,string msg,float x,float y,float w,UnityEngine.Events.UnityAction act)
    {
        var btn=UIUtility.CreateButton(parent,msg,msg,new Vector2(w,50),Vector2.zero,21,act);
        UIUtility.AnchorTopRight(btn.GetComponent<RectTransform>(),x,y);
        btn.image.color=navy;
        var n=btn.navigation;n.mode=Navigation.Mode.None;btn.navigation=n;
        return btn;
    }
    // 同一播报通道按索引播放提示音，新提示到来时结束上一次播报。
    public static void Say(int i)
    {
        if(!current||!current.speaker)return;
        var clip=Resources.Load<AudioClip>("Metro/Voice"+i);
        if(clip){current.speaker.Stop();current.speaker.clip=clip;current.speaker.Play();}
    }
    // 初始化相机、声音、操作栏和观察视图的标记层。
    void Awake()
    {
        current=this;flow=GetComponent<GameFlowManager>();
        first=flow.player.cameraPitch.GetComponent<Camera>();
        speaker=gameObject.AddComponent<AudioSource>();speaker.ignoreListenerPause=false;
        settings=FindObjectOfType<SettingsPanelUI>();
        touch=FindObjectOfType<TouchControls>();
        map=FindObjectOfType<MiniMapUI>();
        overhead=new GameObject("ObservationCamera").AddComponent<Camera>();
        overhead.enabled=false;
        overhead.orthographic=true;
        overhead.clearFlags=CameraClearFlags.SolidColor;
        overhead.backgroundColor=new Color32(18,40,50,255);
        overhead.transform.rotation=Quaternion.LookRotation(Vector3.down,Vector3.left);
        hud=UIUtility.CreateCanvas("ExerciseTools",55);
        // This is created after the adapter may already have scanned the canvases.
        hud.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1600,900);
        overlay=UIUtility.CreateBox(hud.transform,"Dots",Vector2.zero,Vector2.zero); UIUtility.Stretch(overlay);
        viewText=Tool(hud.transform,"V  俯视",-168,-26,137,ToggleView).GetComponentInChildren<Text>();
        pauseLabel=Tool(hud.transform,"暂停",-316,-26,100,Pause).GetComponentInChildren<Text>();
        speedLabel=Tool(hud.transform,"1 ×",-427,-26,94,Speed).GetComponentInChildren<Text>();
        Tool(hud.transform,"K  图册",-532,-26,132,()=>MetroAtlas.Show(-1));
        start=Tool(hud.transform,"G   启动演练",-26,-91,205,()=>flow.crowd.Trigger());
        start.image.color=new Color32(8,128,115,255);
        var clock=UIUtility.CreateBoxImage(hud.transform,"Countdown",new Vector2(268,52),Vector2.zero,navy);
        UIUtility.AnchorTopRight(clock.rectTransform,-26,-91);
        countdown=UIUtility.CreateText(clock.transform,"Remaining","",26,teal,TextAnchor.MiddleCenter,new Vector2(268,52),Vector2.zero);
        clock.gameObject.SetActive(false);
        var strip=UIUtility.CreateBoxImage(hud.transform,"Metrics",new Vector2(560,56),Vector2.zero,navy);
        UIUtility.AnchorTopLeft(strip.rectTransform,26,-297);
        strip.raycastTarget=false;
        status=UIUtility.CreateText(strip.transform,"Density","",20,teal,TextAnchor.MiddleCenter,new Vector2(550,48),Vector2.zero);
        floors=UIUtility.CreateBox(hud.transform,"ObserverPanel",Vector2.zero,Vector2.zero).gameObject;
        UIUtility.Stretch(floors.GetComponent<RectTransform>());
        Tool(floors.transform,"上一层",-26,-158,138,()=>ChangeFloor(-1));
        Tool(floors.transform,"下一层",-176,-158,138,()=>ChangeFloor(1));
        Tool(floors.transform,"结束观察",-325,-158,169,()=>{if(flow.crowd.AlarmTriggered) flow.ConfirmLeave(false);});
        heatLabel=Tool(floors.transform,"H 热力图 开",-512,-158,158,Heat).GetComponentInChildren<Text>();
        Tool(floors.transform,"I  信息",-176,-222,138,Compact);
        Tool(floors.transform,"＋",-26,-222,65,()=>zoom=Mathf.Min(2.4f,zoom+.25f));
        Tool(floors.transform,"－",-99,-222,65,()=>zoom=Mathf.Max(1,zoom-.25f));
        badges=new GameObject[flow.exitPoints.Length];
        // 为每个出口预建编号与开放状态标记，随俯视相机更新屏幕位置。
        for(int i=0;i<badges.Length;i++){
            var mark=UIUtility.CreateText(overlay,"Gate"+i,((char)(65+i)).ToString()+(GameSettings.IsOpen(i)?"":"×"),22,GameSettings.IsOpen(i)?Color.yellow:Color.white,TextAnchor.MiddleCenter,new Vector2(58,30),Vector2.zero);
            mark.gameObject.AddComponent<Outline>().effectColor=Color.black;badges[i]=mark.gameObject;
        }
        var legend=UIUtility.CreateBoxImage(floors.transform,"Legend",new Vector2(966,62),Vector2.zero,navy);
        UIUtility.AnchorBottomCenter(legend.rectTransform,0,88);
        summary=UIUtility.CreateText(legend.transform,"Summary","",21,Color.white,TextAnchor.MiddleCenter,new Vector2(950,56),Vector2.zero);
        if(GameSettings.Support.enabled){
            var board=UIUtility.CreateBoxImage(floors.transform,"StationStaff",new Vector2(477,109),Vector2.zero,navy);
            board.raycastTarget=false;UIUtility.AnchorBottomLeft(board.rectTransform,26,163);
            supportInfo=UIUtility.CreateText(board.transform,"Dispatch","",19,Color.white,TextAnchor.MiddleLeft,new Vector2(446,101),Vector2.zero);
        }
        floors.SetActive(false);
        // 在场景内补充关闭出口的提示，便于从站厅和出口层识别。
        for(int i=0;i<flow.exitPoints.Length;i++)
        {
            if(GameSettings.IsOpen(i))continue;
            var point=flow.exitPoints[i].position;
            float dir=Mathf.Sign(point.z);
            foreach(int f in new[]{1,2})
            {
                var pos=new Vector3(point.x,flow.FloorHeight(f)+1.6f,point.z-dir*(f==2?15.9f:.4f));
                UIUtility.CreateWorldLabel("Closed",IncidentExercise.Flood&&i==0?"积水封闭   ×":"本轮关闭   ×",pos,Quaternion.Euler(0,dir<0?180:0,0),.42f,new Color(1,.25f,.18f),940,130);
            }
        }
    }
    // 等场景组件完成初始化后再应用开局观察选项。
    void Start()
    {
        priorMaximum=Time.maximumDeltaTime;
        Time.maximumDeltaTime=Mathf.Min(priorMaximum,Mathf.Max(Time.fixedDeltaTime,MaxStep));
        if(GameSettings.FixedClock&&!GameSettings.Testing){
            priorStep=Time.captureDeltaTime;
            priorFps=Application.targetFrameRate;
            controlledClock=true;
            ApplyClock();
        }
        if(GameSettings.Observer)ToggleView();
        else flow.player.LockCursor(GameSettings.ControlMode==0);
    }
    // 限制观察楼层范围，同步楼层名和观察提示。
    public void ChangeFloor(int by)
    {
        floor=Mathf.Clamp(floor+by,1,flow.FloorCount);
        if(Observing){if((floor==1)!=minimal)Compact();flow.ui.SetFloor(floor); flow.ui.SetObjective("俯视观察    /    "+(GameSettings.Mask==0?"暂无开放出口":"开放出口 "+GameSettings.OpenExits));}
    }
    // 切换视角时同时转交相机、光标、触控层和玩家移动权限。
    public void WatchRemainder()
    {
        if(!Observing)ToggleView();
        viewText.text=flow.PlayerArrived?"已到达":"等待救援";
    }

    public void ToggleView()
    {
        if(GameFlowManager.Confirming||IncidentExercise.Pending||flow.IsFinished||MetroAtlas.Visible||settings&&settings.IsOpen||!Observing&&flow.player.InputLocked)return;
        if(Observing&&(flow.PlayerArrived||flow.crowd.Rescue.PlayerHeld))return;
        if(minimal)Compact();
        Observing=!Observing;
        if(flow.crowd.AlarmTriggered)flow.crowd.Log.LogEvent("observer",Observing?1:0);
        if(!Observing&&flow.crowd.AlarmTriggered)flow.JoinPlayer();
        else if(Observing)flow.LeaveVisit();
        overhead.enabled=Observing; first.enabled=!Observing;
        floors.SetActive(Observing);overlay.gameObject.SetActive(Observing);
        flow.player.InputLocked=Observing;
        if(touch){if(Observing)touch.Enable(false);else touch.ApplyControlMode();}
        flow.player.LockCursor(!Observing&&!paused&&GameSettings.ControlMode==0);
        if(flow.ui)flow.ui.ViewHint(Observing);
        viewText.text=Observing?"V  漫游":"V  俯视";
        // 俯视期间使用独立的楼层标记，返回第一人称后恢复玩家所在层的路线。
        if(map){if(map.IsExpanded)map.ToggleExpanded();map.enabled=!Observing;}
        if(Observing)
        {
            if(flow.routeGuide)flow.routeGuide.gameObject.SetActive(false);
            flow.ui.ClearPrompt();
            floor=flow.FloorOf(flow.player.transform.position.y);
            ChangeFloor(0);
            if(!flow.crowd.AlarmTriggered&&GameSettings.Manual)Say(2);
        }
        else {if(flow.routeGuide)flow.routeGuide.gameObject.SetActive(true);flow.RestoreFloor();}
    }
    // 暂停同步冻结模拟时钟和音频，恢复时沿用手动选择的倍速。
    // 切至后台时冻结演练，回到前台仍由用户主动继续，不能覆盖问答、地图或结算暂停。
    void OnApplicationPause(bool background){
        if(!background||GameSettings.Testing||!flow||!flow.crowd||!flow.crowd.AlarmTriggered||
            flow.IsFinished||paused||Time.timeScale<=0||GameFlowManager.Confirming||
            IncidentExercise.Pending||MetroAtlas.Visible||(settings&&settings.IsOpen)||!pauseLabel)return;
        Pause();
    }

    public void Pause()
    {
        paused=!paused;Time.timeScale=paused?0:rate; AudioListener.pause=paused;
        pauseLabel.text=paused?"继续":"暂停";
        flow.player.LockCursor(!paused&&!Observing&&GameSettings.ControlMode==0);
    }
    // 在一倍、两倍和四倍间循环，暂停时只更新待恢复的倍率。
    // 固定实验步长时只改变每秒请求的帧数。低性能设备可降低演示速度，模拟步长不变。
    // 倍速和低帧率组合时限制仿真时间推进量，避免一帧跨过排队线。
    internal const float MaxStep=1f/30f;
    float priorStep,priorMaximum;
    int priorFps;
    bool controlledClock;
    internal static void SetStep(float multiplier)
    {
        Time.captureDeltaTime=1f/(60*multiplier);
    }
    void ApplyClock()
    {
        if(!controlledClock)return;
        SetStep(rate);
        Application.targetFrameRate=Mathf.RoundToInt(60*rate);
        speedLabel.text=rate+"×定";
    }
    void OnDestroy()
    {
        if(priorMaximum>0)Time.maximumDeltaTime=priorMaximum;
        if(!controlledClock)return;
        Time.captureDeltaTime=priorStep;
        Application.targetFrameRate=priorFps;
    }
    public void Speed(){
        rate=rate==1?2:rate==2?4:1;
        speedLabel.text=rate+" ×";
        ApplyClock();
        if(!paused)Time.timeScale=rate;
    }
    // 弹窗优先处理输入，正常演练时再响应视角、暂停、倍速和警报快捷键。
    void Update()
    {
        if(GameFlowManager.Confirming||IncidentExercise.Pending||flow.IsFinished||MetroAtlas.Visible||settings&&settings.IsOpen)return;
        if(Input.GetKeyDown(KeyCode.Tab)){if(settings)settings.Open();return;}
        if(Input.GetKeyDown(KeyCode.V))ToggleView();
        if(Input.GetKeyDown(KeyCode.K)){MetroAtlas.Show(-1);return;}
        if(Input.GetKeyDown(KeyCode.Space))Pause();
        if(Input.GetKeyDown(KeyCode.F))Speed();
        if(Input.GetKeyDown(KeyCode.F8)&&flow.crowd.AlarmTriggered&&!paused){
            var e=flow.crowd.Escalators;
            if(e&&e.SetSuspended(!e.Suspended)){
                flow.crowd.Log.LogEvent("escalator_pause",e.Suspended?1:0);
                flow.ui.FlashWarning(e.Suspended?"演练临时停梯，暂停登梯，按 F8 恢复":"演练恢复指定上行扶梯，按序登梯",4);
            }
        }
        if(Input.GetKeyDown(KeyCode.G))flow.crowd.Trigger();
        if(Observing)
        {
            if(Input.GetKeyDown(KeyCode.I))Compact();
            if(Input.GetKeyDown(KeyCode.H))Heat();
            zoom=Mathf.Clamp(zoom+Input.mouseScrollDelta.y*.2f,1,2.4f);
            // 放大后可拖动观察中心，平移范围和移动灵敏度随缩放比例调整。
            if(Input.GetMouseButton(1))focus+=new Vector2(Input.GetAxis("Mouse Y"),-Input.GetAxis("Mouse X"))*(2/zoom);
            float pan=1-1/zoom;
            focus=new Vector2(Mathf.Clamp(focus.x,-30*pan,30*pan),Mathf.Clamp(focus.y,-54*pan,54*pan));
            if(Input.GetKeyDown(KeyCode.PageUp))ChangeFloor(-1);
            if(Input.GetKeyDown(KeyCode.PageDown))ChangeFloor(1);
        }
        var c=flow.crowd;
        start.gameObject.SetActive(!c.AlarmTriggered);
        if(c.AlarmTriggered&&c.Rescue.PlayerHeld)viewText.text=c.Rescue.PlayerState=="assisted"?"协助离梯":"等待救援";
        int level=Observing?floor:flow.FloorOf(flow.player.transform.position.y);
        status.text=c.AlarmTriggered?"本层当前 "+flow.Stats.Current(level).ToString("F2")+"    峰值 "+flow.Stats.PeakDensity(level).ToString("F2")+" 人/m²    累计拥堵格 "+flow.Stats.CongestionCount:
            (GameSettings.Manual?"漫游中    /    按 G 启动演练":"准备演练    /    先完成避险判断");
        if(c.AlarmTriggered){
            int seconds=Mathf.CeilToInt(c.LimitSeconds-c.Seconds);
            if(seconds!=shownSecond){
                shownSecond=seconds;
                countdown.transform.parent.gameObject.SetActive(true);
                countdown.color=seconds<=10?new Color32(255,157,116,255):teal;
                countdown.text=$"倒计时    {seconds/60:00}:{seconds%60:00}";
            }
        }
    }
    // 复用标记对象，把世界位置投影到归一化视口坐标后设置界面锚点。
    void Dot(int i,Vector3 pos,Color color,float size)
    {
        if(i>=dots.Count)
        {
            var dot=UIUtility.CreateBoxImage(overlay,"Marker",Vector2.one*size,Vector2.zero,color);
            dot.raycastTarget=false;dots.Add(dot);
        }
        var p=overhead.WorldToViewportPoint(pos);
        Image d=dots[i];d.enabled=true;d.color=color;
        d.rectTransform.anchorMin=d.rectTransform.anchorMax=new Vector2(p.x,p.y);
        d.rectTransform.sizeDelta=Vector2.one*size;
    }
    // 在人物移动后更新正交相机，用近远裁剪面隔离当前观察层。
    void LateUpdate()
    {
        if(!Observing||flow.IsFinished)return;
        float height=flow.FloorHeight(floor);
        overhead.transform.position=new Vector3(focus.x,height+10,focus.y);
        overhead.orthographicSize=Mathf.Max(60f/overhead.aspect,(map?map.levels[floor-1].halfX:30)+5)/zoom;
        overhead.nearClipPlane=7.6f;overhead.farClipPlane=12.2f;
        int used=0,total=0;
        // 将本次采样的网格人数映射成颜色，独立于下方的历史拥堵标记。
        if(heat){
            foreach(var cell in flow.Stats.Live){
                if(cell.Key.y!=floor)continue;
                float size=flow.Stats.cellSize;
                var p=new Vector3((cell.Key.x+.5f)*size,height,(cell.Key.z+.5f)*size);
                Dot(used++,p,cell.Value>=5?new Color(1,.26f,.16f,.77f):cell.Value>=3?new Color(1,.72f,.12f,.63f):new Color(.1f,.58f,1,.33f),Mathf.Max(12,overlay.rect.height*size/(2*overhead.orthographicSize)));
            }
        }
        var zone=flow.GetComponent<StationEnvironment>();
        if(zone&&zone.Restricted&&zone.ZoneLevel==floor)Dot(used++,zone.Zone,zone.Tint,32);
        for(int i=0;i<badges.Length;i++){
            badges[i].SetActive(floor==1);
            if(flow.crowd.Response!=null&&flow.crowd.Response.Revision>0){
                var label=badges[i].GetComponent<Text>();
                label.text=((char)(65+i)).ToString()+(GameSettings.IsOpen(i)?"":"×");
                label.color=GameSettings.IsOpen(i)?Color.yellow:Color.white;
            }
            if(floor!=1)continue;
            var pt=overhead.WorldToViewportPoint(flow.exitPoints[i].position);
            var rect=(RectTransform)badges[i].transform;
            rect.anchorMin=rect.anchorMax=new Vector2(pt.x,pt.y);
            rect.anchoredPosition=new Vector2(0,24);
            rect.SetAsLastSibling();
        }
        // 只画当前楼层的热点和在途乘客，出口层另标出开放出口。
        for(int i=0;i<flow.Stats.CongestionCount;i++)
            if(flow.Stats.HotFloor(i)==floor)Dot(used++,flow.Stats.HotPoint(i),new Color(1,.18f,.11f,.76f),28);
        foreach(var a in flow.crowd.ActiveAgents)
            if(a&&flow.FloorOf(a.transform.position.y)==floor){Dot(used++,a.transform.position,flow.crowd.Response.Enabled?flow.crowd.Response.Colour(a):teal,11);total++;}
        if(floor==1)for(int i=0;i<flow.exitPoints.Length;i++)
            if(GameSettings.IsOpen(i))Dot(used++,flow.exitPoints[i].position,Color.yellow,20);
        // 隐藏本帧没有复用的标记，防止切层后残留上一层的人群。
        for(int k=used;k<dots.Count;k++)dots[k].enabled=false;
        var help=flow.crowd.Response;
        if(help.Enabled){
            if(supportInfo){
                supportInfo.transform.parent.gameObject.SetActive(!minimal);
                supportInfo.text=help.Board();
            }
            foreach(var w in help.workers)if(!w.Safe&&flow.FloorOf(w.nav.transform.position.y)==floor)Dot(used++,w.nav.transform.position,new Color(.25f,.57f,1),16);
            summary.text=help.Status+"     蓝 站务    金 特殊乘客    橙 接应    红 受困";
        }else summary.text="本层在途 "+total+" 人    /    青点 乘客   蓝黄红 当前密度   红点 历史拥堵   黄点 出口";
    }
    // 结算时冻结模拟并收起游戏操作层，为结果面板让出输入。
    public void Finish()
    {
        Time.timeScale=0; AudioListener.pause=false;
        hud.gameObject.SetActive(false);
        if(touch)touch.Enable(false);
        if(map)map.enabled=false;
        Cursor.lockState=CursorLockMode.None;Cursor.visible=true;
        if(flow.TimedOut||ExperimentLog.Reason!="all_arrived")speaker.Stop();else Say(1);
    }
}

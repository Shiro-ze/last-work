using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 游戏流程：计时、楼层切换（支持 2–5 层）、出口判定、重新开始、结算。
/// 楼层数据由场景构建器写入 floorHeights / floorNames / floorGoals，
/// 关卡使用 1..N 的层号（1 = 最上面一层，N = 最下面一层）。
/// </summary>
public class GameFlowManager : MonoBehaviour
{
    public PlayerController player;
    public RouteGuide routeGuide;
    public GameplayUI ui;
    public ElevatorInteract elevator;
    public CrowdManager crowd;
    EvacStats stats;
    public Transform exitPoint;
    /// <summary>多个出口（每个地面出口都可结算；为空时回退到 exitPoint）。</summary>
    public Transform[] exitPoints = new Transform[0];
    public float exitRadius = 2.4f;

    /// <summary>各层地面高度（从上层到下层，单位 m）。空数组=沿用旧版两层默认值。</summary>
    public float[] floorHeights = new float[0];
    /// <summary>各层显示名称。</summary>
    public string[] floorNames = new string[0];
    /// <summary>各层目标文案。</summary>
    public string[] floorGoals = new string[0];
    /// <summary>出口所在层号（1 起）。</summary>
    public int exitFloor = 1;
    public string exitLabelText = "出口  EXIT";

    public EvacStats Stats=>stats;
    // 区分观察结束与玩家到达，未记录玩家出口时 UsedExit 保持 -1。
    public bool Observed { get; private set; }
    public int UsedExit { get; private set; }=-1;
    MetroControl control;
    float elapsed;
    // 进入场景时清除上一轮退出确认、时间暂停和音频暂停状态。
    void Awake()
    {
        GameSettings.SyncScene();
        Confirming=false;Time.timeScale=1;
        AudioListener.pause=false;
    }
    // 返回第一人称或放行时，即使层号未变也要重新生成目标文案。
    public void RestoreFloor(){UpdateFloor(true);}
    public bool Participating { get; private set; }
    public float PlayerSeconds { get; private set; }=-1;
    public bool PlayerArrived=>PlayerSeconds>=0;
    public bool TimedOut { get; private set; }
    public bool PlayerFailed=>TimedOut&&Participating&&!PlayerArrived;
    public RoundRoutes Routes { get; private set; }

    // 纯观察轮次不计虚拟玩家。参加过的玩家切到俯视后仍须到达出口。
    internal void BeginRound()
    {
        Participating=!GameSettings.Observer||!MetroControl.IsWatching;
        Routes=new RoundRoutes(this);
        Routes.Sample();
    }

    // 放行瞬间冻结统计口径。观察者仍可体验第一人称，单独记载进入与离开时刻。
    public bool Visiting {get;private set;}
    public bool PlayerPresent=>Participating||Visiting;
    public float JoinedAt {get;private set;}=-1;
    public void JoinPlayer(){
        if(crowd.PastLimit||Participating||Visiting)return;
        Visiting=true;if(JoinedAt<0)JoinedAt=crowd.Seconds;
        crowd.Log.LogEvent("visit_enter",1);
        if(ui)ui.FlashWarning("临时漫游    本轮按观察模式统计，个人不计入成绩",4);
    }
    public void LeaveVisit(){
        if(!Visiting)return;
        crowd.Log.PlayerPoint(player.transform.position,-1,"visit_end",true);
        crowd.Log.LogEvent("visit_leave",0);Visiting=false;
    }

    public void EndObservation()
    {
        if(finished||!crowd||!crowd.AlarmTriggered)return;
        if(crowd.Seconds>=crowd.LimitSeconds){ResolveRound();return;}
        ExperimentLog.ForcedReason="manual_stop";
        Finish();
    }
    bool finished;
    int currentFloor;

    // 连接场景中预置的玩家、出口和统计组件，并为缺少统计组件的场景补齐引用。
    void Start()
    {
        AudioListener.volume = GameSettings.Testing?0:GameSettings.Volume;
        if (ui != null) ui.SetStation(GameSettings.Stops[GameSettings.StationIndex]+"站    /    "+IncidentExercise.Current.label);
        if (stats == null) stats = GetComponent<EvacStats>();
        if (stats == null) stats = gameObject.AddComponent<EvacStats>();
        stats.flow = this;
        stats.crowd = crowd;
        if(crowd!=null && player!=null && exitPoints.Length>0)
        {
            // 指定单一出口时只保留对应引导点，清空可能指向其他出口的旧主路线。
            if(routeGuide!=null&&routeGuide.levels.Length>=2 && GameSettings.Exit>=0)
            {
                var r=routeGuide.levels[1];
                int k=GameSettings.Exit;
                if(k<r.stairGuides.Length)r.stairGuides=new[]{r.stairGuides[k]};
                if(k<r.escalatorGuides.Length)r.escalatorGuides=new[]{r.escalatorGuides[k]};
                r.mainRoute=new Vector3[0];
                routeGuide.levels[0].mainRoute=new Vector3[0];
            }
            control=gameObject.AddComponent<MetroControl>();
            gameObject.AddComponent<StationEnvironment>().Init(this);
        }
        UpdateFloor(true);
    }

    // 结算后仍允许重新开始，暂停或查阅地图时暂缓更新游戏流程。
    void Update()
    {
        if (finished)
        {
            if (Input.GetKeyDown(KeyCode.R)) ReloadScene();
            return;
        }

        if(MetroAtlas.Visible||Time.timeScale==0)return;
        // 有人群管理器时统一从放行时刻计时，旧场景沿用逐帧累加。
        if(crowd!=null)elapsed=crowd.Seconds;
        else elapsed+=Time.deltaTime;
        if (ui != null) ui.SetTime(elapsed);

        if(!MetroControl.IsWatching)UpdateFloor(false);

        if (Input.GetKeyDown(KeyCode.R))
        {
            ReloadScene();
            return;
        }

    }

    // 等所有乘客执行完本帧移动后统一判定；到达时间与整轮耗时独立。
    void LateUpdate()
    {
        if(finished||Time.timeScale==0)return;
        if(!crowd){CheckPlayer();return;}
        if(crowd.AlarmTriggered)ResolveRound();
    }

    void ResolveRound()
    {
        if(Participating&&!PlayerArrived&&!crowd.Rescue.PlayerHeld&&!crowd.PastLimit)
            CheckPlayer();
        Routes.Sample();
        bool all=crowd.RemainingCrowd==0&&crowd.Response.Remaining==0&&(!Participating||PlayerArrived);
        if(!all&&crowd.Seconds<crowd.LimitSeconds)return;
        TimedOut=!all;
        if(TimedOut)Routes.CollectFailures();
        Finish();
    }

    void CheckPlayer()
    {
        if (player != null && FloorOf(player.transform.position.y) == exitFloor)
        {
            Vector2 a = new Vector2(player.transform.position.x, player.transform.position.z);
            bool reached = false;
            if (exitPoints != null && exitPoints.Length > 0)
            {
                for (int i = 0; i < exitPoints.Length; i++)
                {
                    if (exitPoints[i] == null) continue;
                    Vector2 b = new Vector2(exitPoints[i].position.x, exitPoints[i].position.z);
                    // 先用平面距离筛选附近出口，再核对开放状态和实际过门位置。
                    if (Vector2.Distance(a,b)<=Mathf.Max(exitRadius,3.2f))
                    {
                        if(GameSettings.IsOpen(i)){ if(RoutePolicy.Arrived(player.transform.position,exitPoints[i].position)){ UsedExit=i; reached=true; break; } continue; }
                        if(ui && Time.frameCount%60==0)ui.FlashWarning("此出口本轮关闭，请前往 "+GameSettings.OpenExits+" 口",2);
                    }
                }
            }
            else if (exitPoint != null)
            {
                Vector2 b = new Vector2(exitPoint.position.x, exitPoint.position.z);
                reached = Vector2.Distance(a, b) <= exitRadius;
            }
            if(!reached)return;
            if(!crowd){Finish();return;}
            PlayerSeconds=crowd.Seconds;
            crowd.Log.PlayerPoint(player.transform.position,UsedExit,"arrived",true);
            if(crowd.RemainingCrowd>0||crowd.Response.Remaining>0){
                control.WatchRemainder();
                if(ui)ui.FlashWarning("你已到达 "+(char)('A'+UsedExit)+" 口，继续观察其余人员",4);
            }
        }
    }

    /// <summary>按高度求层号（1 起）。无楼层表时沿用旧版两层判定。</summary>
    public int FloorOf(float y)
    {
        if (floorHeights == null || floorHeights.Length == 0)
        {
            return y < -2.25f ? 2 : 1;
        }

        // 用最近的楼面高度归层，楼梯上的位置也能映射到相邻楼层之一。
        int best = 1;
        float bestDist = float.MaxValue;
        for (int i = 0; i < floorHeights.Length; i++)
        {
            float d = Mathf.Abs(y - floorHeights[i]);
            if (d < bestDist)
            {
                bestDist = d;
                best = i + 1;
            }
        }
        return best;
    }

    public int FloorCount
    {
        get { return (floorHeights != null && floorHeights.Length > 0) ? floorHeights.Length : 2; }
    }

    // 对外层号从 1 开始，访问高度表前先换算为从 0 开始的数组下标。
    public float FloorHeight(int floor)
    {
        if (floorHeights != null && floorHeights.Length > 0)
        {
            int idx = Mathf.Clamp(floor - 1, 0, floorHeights.Length - 1);
            return floorHeights[idx];
        }
        return floor >= 2 ? -4.5f : 0f;
    }

    // 优先显示构建场景时写入的楼层名，缺少配置时提供旧版双层名称。
    public string FloorName(int floor)
    {
        if (floorNames != null && floor > 0 && floor <= floorNames.Length) return floorNames[floor - 1];
        return floor >= 2 ? "地下二层（乘车层）" : "地下一层（检票层）";
    }

    // 仅在换层或强制刷新时同步路线、楼层标签和当前目标。
    void UpdateFloor(bool force)
    {
        if (player == null) return;
        int floor = FloorOf(player.transform.position.y);
        if (force || floor != currentFloor)
        {
            currentFloor = floor;
            if (routeGuide != null) routeGuide.SetLevel(floor);
            if (ui != null)
            {
                ui.SetFloor(floor);
                string goal;
                if (floorGoals != null && floor > 0 && floor <= floorGoals.Length && !string.IsNullOrEmpty(floorGoals[floor - 1]))
                {
                    goal = floorGoals[floor - 1];
                }
                else
                {
                    goal = floor >= 2
                        ? "沿蓝色路线走固定楼梯前往站厅"
                        : "跟随颜色线条穿过闸机，从车站出口撤离";
                }
                // 放行后按出口层、实验组别和实际可用扶梯数覆盖常规漫游提示。
                if(crowd && crowd.AlarmTriggered)goal=floor==exitFloor?"前往开放出口":GameSettings.Baseline?"对照组 · 仅走固定楼梯":
                    crowd.OpenEscalators>0?(floor==2?"沿指引过闸，走固定楼梯出站":"走固定楼梯或指定上行扶梯"):IncidentExercise.Current.goal;
                else if(GameSettings.Manual)goal="漫游中，按 G 开始避险判断";
                ui.SetObjective(floor<=2?"开放出口 "+GameSettings.OpenExits+"  ·  "+goal:goal);
            }
        }
    }

    // 先锁定输入并停止日志，再用同一时刻的数据生成报告和结算界面。
    void Finish()
    {
        finished = true;
        if(crowd){Observed=!Participating;elapsed=crowd.Seconds;}
        if (player != null)
        {
            player.InputLocked = true;
            player.LockCursor(false);
        }
        if(crowd!=null)crowd.Log?.Stop();if(control)control.Finish();
        string statsInfo=stats!=null?stats.FinishAndExport(elapsed):"";
        if(ui!=null)
        {
            ui.ClearPrompt();
            string info=crowd?"乘客到达  "+crowd.EvacuatedCrowd+" / "+crowd.TotalCrowd+" 人       在途  "+crowd.RemainingCrowd+" 人":"";
            ui.ShowFinish(elapsed,info,statsInfo,Observed,UsedExit,crowd&&crowd.RemainingCrowd==0&&crowd.Response.Remaining==0);
        }
    }

    public static bool Confirming;
    // 仅对正在计时且尚未结束的演练询问是否保存，防止重复创建弹窗。
    public void ConfirmLeave(bool restart)
    {
        if(!crowd||!crowd.AlarmTriggered||finished){Leave(restart);return;}
        if(GameObject.Find("ConfirmLeave"))return;
        // 暂存倍速、声音和光标状态，取消退出时可恢复原来的操作环境。
        float rate=Time.timeScale;bool pause=AudioListener.pause,locked=player.CursorLocked;
        Time.timeScale=0;AudioListener.pause=true;player.LockCursor(false);
        Confirming=true;var canvas=UIUtility.CreateCanvas("ConfirmLeave",280);
        var root=canvas.transform;
        UIUtility.CreateFullImage(root,"Backdrop",new Color(.025f,.085f,.13f,.9f),true);
        UIUtility.CreateText(root,"Title","演练尚未结束，是否保存当前进度？",40,Color.white,TextAnchor.MiddleCenter,new Vector2(1500,100),new Vector2(0,105));
        // 手动保存会标记终止原因，统计时可以区分中止与全员到达。
        UIUtility.CreateButton(root,"Save","保存并结束",new Vector2(325,96),new Vector2(-360,-65),29,()=>{
            Confirming=false;Destroy(canvas.gameObject);EndObservation();});
        UIUtility.CreateButton(root,"Leave",restart?"放弃并重来":"放弃并返回",new Vector2(325,96),new Vector2(0,-65),29,()=>Leave(restart));
        UIUtility.CreateButton(root,"Cancel","取消",new Vector2(325,96),new Vector2(360,-65),29,()=>{
            Confirming=false;Destroy(canvas.gameObject);Time.timeScale=rate;AudioListener.pause=pause;player.LockCursor(locked);});
    }
    // 重开复用当前场景名称，返回选站则加载主菜单。
    void Leave(bool restart){SceneManager.LoadScene(restart?SceneManager.GetActiveScene().name:"MainMenu");}
    // 重新开始同样经过退出确认，未结束的记录可先保存。
    void ReloadScene()
    {
        ConfirmLeave(true);
    }

    public float ElapsedTime
    {
        get { return elapsed; }
    }

    public bool IsFinished
    {
        get { return finished; }
    }
}

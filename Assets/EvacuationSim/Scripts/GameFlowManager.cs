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
    public bool Observed { get; private set; }
    public int UsedExit { get; private set; }=-1;
    MetroControl control;
    float elapsed;
    void Awake()
    {
        GameSettings.SyncScene();
        Confirming=false;Time.timeScale=1;
        AudioListener.pause=false;
    }
    public void RestoreFloor(){UpdateFloor(true);}
    public void EndObservation(){if(!finished){Observed=true;elapsed=crowd.Seconds;Finish();}}
    bool finished;
    int currentFloor;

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

    void Update()
    {
        if (finished)
        {
            if (Input.GetKeyDown(KeyCode.R)) ReloadScene();
            return;
        }

        if(MetroAtlas.Visible||Time.timeScale==0)return;
        if(crowd!=null)elapsed=crowd.Seconds;
        else elapsed+=Time.deltaTime;
        if (ui != null) ui.SetTime(elapsed);

        if(!MetroControl.IsWatching)UpdateFloor(false);

        if (Input.GetKeyDown(KeyCode.R))
        {
            ReloadScene();
            return;
        }

        if(MetroControl.IsWatching||crowd&&!crowd.AlarmTriggered)return;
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
                    if (Vector2.Distance(a,b)<=exitRadius)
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
            if (reached) Finish();
        }
    }

    /// <summary>按高度求层号（1 起）。无楼层表时沿用旧版两层判定。</summary>
    public int FloorOf(float y)
    {
        if (floorHeights == null || floorHeights.Length == 0)
        {
            return y < -2.25f ? 2 : 1;
        }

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

    public float FloorHeight(int floor)
    {
        if (floorHeights != null && floorHeights.Length > 0)
        {
            int idx = Mathf.Clamp(floor - 1, 0, floorHeights.Length - 1);
            return floorHeights[idx];
        }
        return floor >= 2 ? -4.5f : 0f;
    }

    public string FloorName(int floor)
    {
        if (floorNames != null && floor > 0 && floor <= floorNames.Length) return floorNames[floor - 1];
        return floor >= 2 ? "地下二层（乘车层）" : "地下一层（检票层）";
    }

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
                if(crowd && crowd.AlarmTriggered)goal=floor==exitFloor?"前往开放出口":GameSettings.Baseline?"对照组 · 仅走固定楼梯":IncidentExercise.Current.goal;
                else if(GameSettings.Manual)goal="漫游中，按 G 开始避险判断";
                ui.SetObjective(floor<=2?"开放出口 "+GameSettings.OpenExits+"  ·  "+goal:goal);
            }
        }
    }

    void Finish()
    {
        finished = true;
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
            ui.ShowFinish(elapsed,info,statsInfo,Observed,UsedExit,crowd&&crowd.RemainingCrowd==0);
        }
    }

    public static bool Confirming;
    public void ConfirmLeave(bool restart)
    {
        if(!crowd||!crowd.AlarmTriggered||finished){Leave(restart);return;}
        if(GameObject.Find("ConfirmLeave"))return;
        float rate=Time.timeScale;bool pause=AudioListener.pause,locked=player.CursorLocked;
        Time.timeScale=0;AudioListener.pause=true;player.LockCursor(false);
        Confirming=true;var canvas=UIUtility.CreateCanvas("ConfirmLeave",280);
        var root=canvas.transform;
        UIUtility.CreateFullImage(root,"Backdrop",new Color(.025f,.085f,.13f,.9f),true);
        UIUtility.CreateText(root,"Title","演练尚未结束，是否保存当前进度？",40,Color.white,TextAnchor.MiddleCenter,new Vector2(1500,100),new Vector2(0,105));
        UIUtility.CreateButton(root,"Save","保存并结束",new Vector2(325,96),new Vector2(-360,-65),29,()=>{
            Confirming=false;Destroy(canvas.gameObject);ExperimentLog.ForcedReason="manual_stop";EndObservation();});
        UIUtility.CreateButton(root,"Leave",restart?"放弃并重来":"放弃并返回",new Vector2(325,96),new Vector2(0,-65),29,()=>Leave(restart));
        UIUtility.CreateButton(root,"Cancel","取消",new Vector2(325,96),new Vector2(360,-65),29,()=>{
            Confirming=false;Destroy(canvas.gameObject);Time.timeScale=rate;AudioListener.pause=pause;player.LockCursor(locked);});
    }
    void Leave(bool restart){SceneManager.LoadScene(restart?SceneManager.GetActiveScene().name:"MainMenu");}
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

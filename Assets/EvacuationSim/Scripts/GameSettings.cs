using UnityEngine;
using System.IO;
using UnityEngine.SceneManagement;

// 集中管理跨场景的演练参数，菜单、寻路和导出共用同一份配置。
public static class GameSettings
{
    // 各数组按车站索引一一对应，Codes 中的字母顺序同时决定出口位编号。
    public static readonly string[] SceneNames={"Game_B1B2","Game_Xixi","Game_WestLake"};
    public static readonly string[] Stops={"小和山","西溪湿地南","西湖文化广场"};
    public static readonly string[] Lines={"3 号线支线","3 号线","1 / 3 / 19 号线"};
    public static readonly string[] StationNames={"小和山站  ·  3 号线支线","西溪湿地南站  ·  3 号线","西湖文化广场站  ·  1 / 3 / 19 号线"};
    public static readonly string[] StationDescs={"单岛站台    /    站厅 B1    站台 B2","双岛站台    /    站厅 B2    站台 B3","换乘车站    /    站台 B2、B3、B5"};
    public static readonly string[] Codes={"ABC","ABCDE","ABCDEFGH"};
    public static bool Testing {get; private set;}
    // 切换测试状态时丢弃内存缓存，避免上一轮配置带入测试或反向写回。
    public static void SetTesting(bool enabled)
    {
        Testing=enabled;
        prefs=null;
    }
    // 批量实验可单独指定输出目录，普通运行时根据平台选择可写位置。
    public static string BatchFolder;
    public static string DirectoryPath => BatchFolder ?? Path.Combine(Application.isMobilePlatform ? Application.persistentDataPath : Path.GetFullPath(Path.Combine(Application.dataPath,"..")),Testing ? "QA":"Logs");
    // 这些字段名也是 settings.json 的键，初始值用于首次运行和读取失败时的回退。
    [System.Serializable] class Prefs
    {
        public float volume=.72f,speed=1;
        public int scenario;
        public int limit=600,ride;
        public SupportPlan support=new SupportPlan();
        public int control=Application.isMobilePlatform?1:0, station, count=40,seed=42,exit=-1;
        public float pace=1;
        public bool allowUp,observer,manual,balanced,spread,low,baseline,fixedClock,trace=true; public int mask;
    }
    static Prefs prefs;
    static string FilePath=>Path.Combine(DirectoryPath,"settings.json");
    // 首次访问才读取文件，测试模式直接使用内存中的默认参数。
    static Prefs P
    {
        get {
            if(prefs==null)
            {
                try{if(!Testing && File.Exists(FilePath))prefs=JsonUtility.FromJson<Prefs>(File.ReadAllText(FilePath));}
                catch(System.Exception e){Debug.LogWarning(e.Message);}
                if(prefs==null)prefs=new Prefs();
            }
            return prefs;
        }
    }
    // 仅持久化普通会话的设置，让自动测试不影响用户偏好。
    public static void Save()
    {
        if(Testing)return;
        try{Directory.CreateDirectory(DirectoryPath); File.WriteAllText(FilePath,JsonUtility.ToJson(P,true));}
        catch(System.Exception e){Debug.LogWarning(e.Message);}
    }
    // 换站后出口数量和布局会变化，因此清空上一站的出口选择。
    public static int StationIndex {get=>Mathf.Clamp(P.station,0,2);set{P.station=Mathf.Clamp(value,0,2);P.exit=-1;P.mask=0;}}
    // 允许从编辑器直接运行车站场景，旧场景 1 沿用小和山的配置。
    public static void SyncScene()
    {
        int i=System.Array.IndexOf(SceneNames,SceneManager.GetActiveScene().name);
        if(SceneManager.GetActiveScene().name=="1")i=0;
        if(i>=0&&StationIndex!=i) StationIndex=i;
    }
    public static string StationName=>StationNames[StationIndex];
    public static string StationDesc=>StationDescs[StationIndex];
    public static string SceneName=>SceneNames[StationIndex];
    // 同时约束读写范围，防止手工编辑的配置超出人数、种子和步速范围。
    public static SupportPlan Support=>P.support??(P.support=new SupportPlan());
    // 临时封控只影响当前演练，不写入用户的出口选择。
    public static int BlockedMask;
    public static int Count { get=>Mathf.Clamp(P.count,10,80); set=>P.count=Mathf.Clamp(value,10,80); }
    // 旧版设置没有时限字段，沿用原来观察模式的 600 秒。
    public static int Limit {get=>P.limit<=0?600:Mathf.Clamp(P.limit,1,3600); set=>P.limit=Mathf.Clamp(value,1,3600);}
    public static int Ride {get=>Mathf.Clamp(P.ride,0,3);set=>P.ride=value;}
    public static int Seed { get=>Mathf.Clamp(P.seed,1,999); set=>P.seed=Mathf.Clamp(value,1,999); }
    public static float Pace {get=>Mathf.Clamp(P.pace,.6f,1.6f);set=>P.pace=Mathf.Clamp(value,.6f,1.6f);}
    public static bool Observer {get=>P.observer;set=>P.observer=value;}
    public static bool Manual {get=>P.manual;set=>P.manual=value;}
    // 切换灾情会收回不适用的扶梯许可，并移除已完全失效的出口选择。
    public static int Scenario {
        get=>Mathf.Clamp(P.scenario,0,IncidentExercise.Lessons.Length-1);
        set{P.scenario=Mathf.Clamp(value,0,IncidentExercise.Lessons.Length-1);if(P.scenario!=0)P.allowUp=false;if(P.mask!=0 && (P.mask&Allowed)==0)P.mask=0;}
    }
    public static bool Balanced {get=>P.balanced;set=>P.balanced=value;}
    public static bool Spread {get=>P.spread;set=>P.spread=value;}
    // 上行扶梯仅限火灾情境的实验组，对照组始终使用固定楼梯。
    // Training assumption only. No real station's fire certification is inferred.
    public static bool AllowUp{get=>Scenario==0&&!Baseline&&P.allowUp&&(!Support.enabled||Support.fault<2);set=>P.allowUp=value;}
    public static bool Baseline{get=>P.baseline&&Scenario==0;set{P.baseline=value;if(value)P.allowUp=false;}}
    public static bool Low {get=>P.low;set=>P.low=value;}
    public static bool FixedClock {get=>P.fixedClock;set=>P.fixedClock=value;}
    public static bool Trace {get=>P.trace;set=>P.trace=value;}
    // 最低位代表 A 口，内涝情境先清除该位，再与用户所选出口取交集。
    public static int Allowed => ((1<<Codes[StationIndex].Length)-1) & (Scenario==2?~1:-1);
    public static int Mask => ((P.mask&Allowed)!=0 ? P.mask&Allowed : Allowed)&~BlockedMask;
    // 只有恰好一个开放出口时才返回其索引，多出口用 -1 表示。
    public static int Exit {get{int m=Mask;for(int i=0;i<8;i++)if(m==(1<<i))return i;return -1;}set{P.mask=value>=0&&value<8?(1<<value):0;P.exit=-1;}}
    // 切换单个出口时保留至少一个通道，配置值 0 表示使用全部允许的出口。
    public static void Toggle(int i){int bit=1<<i;if((Allowed&bit)==0)return;int m=Mask^bit;if(m!=0)P.mask=m==Allowed?0:m;}
    // 验证编号范围后检查对应位，非法索引一律按关闭处理。
    public static bool IsOpen(int i)=>i>=0&&i<8&&(Mask&(1<<i))!=0;
    public static string OpenExits{get{string s="";for(int i=0;i<8;i++)if(IsOpen(i))s+=(char)(65+i);return s;}}
    // 预设覆盖演练参数，同时保留音量、控制方式和画质偏好。
    public static void Preset(int n){
        var old=P; prefs=new Prefs{volume=old.volume,control=old.control,low=old.low};if(n<0)return;
        P.limit=old.limit;
        StationIndex=n==0?0:n==3?2:1;Observer=n!=0;Manual=n==0;Count=n==0||n==3?40:80;
        Scenario=n==4?2:0;Exit=n==2?1:-1;Balanced=n==3;Spread=n==3;
    }
    // 控制、音量和移动速度由设置面板即时保存。
    public static int ControlMode {get=>P.control==1?1:0;set{P.control=value;Save();}}
    public static string ControlModeText =>ControlMode==1?"触屏摇杆":"键盘鼠标";
    public static float Volume {get=>Mathf.Clamp01(P.volume);set{P.volume=Mathf.Clamp01(value);Save();}}
    public static float MoveSpeed {get=>Mathf.Clamp(P.speed,.6f,2f);set{P.speed=Mathf.Clamp(value,.6f,2f);Save();}}
    public static string VolumeText=>Mathf.RoundToInt(Volume*100)+"%";
    public static string MoveSpeedText=>MoveSpeed.ToString("0.0")+"x";
    // 普通会话应用音量并保存，测试会话保持静音。
    public static void Apply(){AudioListener.volume=Testing?0:Volume;Save();}
}

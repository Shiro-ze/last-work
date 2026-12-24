using UnityEngine;
using System.IO;
using UnityEngine.SceneManagement;

public static class GameSettings
{
    public static readonly string[] SceneNames={"Game_B1B2","Game_Xixi","Game_WestLake"};
    public static readonly string[] Stops={"小和山","西溪湿地南","西湖文化广场"};
    public static readonly string[] Lines={"3 号线支线","3 号线","1 / 3 / 19 号线"};
    public static readonly string[] StationNames={"小和山站  ·  3 号线支线","西溪湿地南站  ·  3 号线","西湖文化广场站  ·  1 / 3 / 19 号线"};
    public static readonly string[] StationDescs={"单岛站台    /    站厅 B1    站台 B2","双岛站台    /    站厅 B2    站台 B3","换乘车站    /    站台 B2、B3、B5"};
    public static readonly string[] Codes={"ABC","ABCDE","ABCDEFGH"};
    public static bool Testing {get; private set;}
    public static void SetTesting(bool enabled)
    {
        Testing=enabled;
        prefs=null;
    }
    public static string BatchFolder;
    public static string DirectoryPath => BatchFolder ?? Path.Combine(Application.isMobilePlatform ? Application.persistentDataPath : Path.GetFullPath(Path.Combine(Application.dataPath,"..")),Testing ? "QA":"Logs");
    [System.Serializable] class Prefs
    {
        public float volume=.72f,speed=1;
        public int scenario;
        public int control=Application.isMobilePlatform?1:0, station, count=40,seed=42,exit=-1;
        public float pace=1;
        public bool observer,manual,balanced,spread,low,baseline,trace=true; public int mask;
    }
    static Prefs prefs;
    static string FilePath=>Path.Combine(DirectoryPath,"settings.json");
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
    public static void Save()
    {
        if(Testing)return;
        try{Directory.CreateDirectory(DirectoryPath); File.WriteAllText(FilePath,JsonUtility.ToJson(P,true));}
        catch(System.Exception e){Debug.LogWarning(e.Message);}
    }
    public static int StationIndex {get=>Mathf.Clamp(P.station,0,2);set{P.station=Mathf.Clamp(value,0,2);P.exit=-1;P.mask=0;}}
    public static void SyncScene()
    {
        int i=System.Array.IndexOf(SceneNames,SceneManager.GetActiveScene().name);
        if(SceneManager.GetActiveScene().name=="1")i=0;
        if(i>=0&&StationIndex!=i) StationIndex=i;
    }
    public static string StationName=>StationNames[StationIndex];
    public static string StationDesc=>StationDescs[StationIndex];
    public static string SceneName=>SceneNames[StationIndex];
    public static int Count { get=>Mathf.Clamp(P.count,10,80); set=>P.count=Mathf.Clamp(value,10,80); }
    public static int Seed { get=>Mathf.Clamp(P.seed,1,999); set=>P.seed=Mathf.Clamp(value,1,999); }
    public static float Pace {get=>Mathf.Clamp(P.pace,.6f,1.6f);set=>P.pace=Mathf.Clamp(value,.6f,1.6f);}
    public static bool Observer {get=>P.observer;set=>P.observer=value;}
    public static bool Manual {get=>P.manual;set=>P.manual=value;}
    public static int Scenario {
        get=>Mathf.Clamp(P.scenario,0,IncidentExercise.Lessons.Length-1);
        set{P.scenario=Mathf.Clamp(value,0,IncidentExercise.Lessons.Length-1);if(P.mask!=0 && (P.mask&Allowed)==0)P.mask=0;}
    }
    public static bool Balanced {get=>P.balanced;set=>P.balanced=value;}
    public static bool Spread {get=>P.spread;set=>P.spread=value;}
    public static bool Baseline{get=>P.baseline&&Scenario==0;set=>P.baseline=value;}
    public static bool Low {get=>P.low;set=>P.low=value;}
    public static bool Trace {get=>P.trace;set=>P.trace=value;}
    public static int Allowed => ((1<<Codes[StationIndex].Length)-1) & (Scenario==2?~1:-1);
    public static int Mask => (P.mask&Allowed)!=0 ? P.mask&Allowed : Allowed;
    public static int Exit {get{int m=Mask;for(int i=0;i<8;i++)if(m==(1<<i))return i;return -1;}set{P.mask=value>=0&&value<8?(1<<value):0;P.exit=-1;}}
    public static void Toggle(int i){int bit=1<<i;if((Allowed&bit)==0)return;int m=Mask^bit;if(m!=0)P.mask=m==Allowed?0:m;}
    public static bool IsOpen(int i)=>i>=0&&i<8&&(Mask&(1<<i))!=0;
    public static string OpenExits{get{string s="";for(int i=0;i<8;i++)if(IsOpen(i))s+=(char)(65+i);return s;}}
    public static void Preset(int n){
        var old=P; prefs=new Prefs{volume=old.volume,control=old.control,low=old.low};if(n<0)return;
        StationIndex=n==0?0:n==3?2:1;Observer=n!=0;Manual=n==0;Count=n==0||n==3?40:80;
        Scenario=n==4?2:0;Exit=n==2?1:-1;Balanced=n==3;Spread=n==3;
    }
    public static int ControlMode {get=>P.control==1?1:0;set{P.control=value;Save();}}
    public static string ControlModeText =>ControlMode==1?"触屏摇杆":"键盘鼠标";
    public static float Volume {get=>Mathf.Clamp01(P.volume);set{P.volume=Mathf.Clamp01(value);Save();}}
    public static float MoveSpeed {get=>Mathf.Clamp(P.speed,.6f,2f);set{P.speed=Mathf.Clamp(value,.6f,2f);Save();}}
    public static string VolumeText=>Mathf.RoundToInt(Volume*100)+"%";
    public static string MoveSpeedText=>MoveSpeed.ToString("0.0")+"x";
    public static void Apply(){AudioListener.volume=Testing?0:Volume;Save();}
}

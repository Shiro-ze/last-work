using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

// 选站页负责组合车站、灾情和实验参数，最终把当前配置交给游戏场景。
public partial class MainMenuUI:MonoBehaviour
{
    Transform root;
    RawImage cover;
    Text nameLabel,desc,exits;
    Button[] stations=new Button[3];
    Text[] values=new Text[6];
    GameObject options,scenarios;
    Text incidentLabel,description,advice;
    Button[] choices=new Button[IncidentExercise.Lessons.Length];
    bool loading;
    Button[] pins=new Button[8];
    Button route,spread,low,trace,baseline,upPolicy,clock;
    InputField seed,limit;
    Text ride;
    GameObject presets;
    static Color Ink=new Color32(14,36,47,255),Soft=new Color32(164,194,200,255),Teal=new Color32(89,228,199,255);
    static Color Panel=new Color32(31,58,71,255);
    // 先解除上一场景的时间与音频暂停，再搭建选站页及弹窗。
    void Awake()
    {
        Time.timeScale=1; AudioListener.pause=false;
        Cursor.lockState=CursorLockMode.None; Cursor.visible=true;
        Application.targetFrameRate=60;
        var c=UIUtility.CreateCanvas("Departure",10);
        UIUtility.CreateFullImage(c.transform,"Backdrop",Ink,true);
        root=UIUtility.CreateBox(c.transform,"Board",new Vector2(1920,1080),Vector2.zero);
        UIUtility.CreateBoxImage(root,"Line",new Vector2(1760,2),new Vector2(0,412),Panel);
        UIUtility.CreateBoxImage(root,"Mark",new Vector2(12,39),new Vector2(-868,471),Teal);
        T("杭州地铁    /    应急演练", -836,470,590,30,Color.white).fontStyle=FontStyle.Bold;
        T("HANGZHOU    /    METRO LAB       "+Application.version, -352,468,720,19,Soft);
        B("演示预设",253,471,198,62,()=>presets.SetActive(true));
        B("知识索引",486,471,205,62,()=>MetroAtlas.Show(0));
        B("人员与救援",704,471,196,62,OpenSupport);
        B("退出",858,471,96,62,()=>Application.Quit());
        var img=UIUtility.CreateBox(root,"Preview",new Vector2(990,604),new Vector2(-384,51));
        cover=img.gameObject.AddComponent<RawImage>();
        cover.raycastTarget=false;
        UIUtility.CreateBoxImage(root,"Edge",new Vector2(990,6),new Vector2(-384,-252),Teal);
        nameLabel=T("",-878,-327,650,54,Color.white);
        nameLabel.fontStyle=FontStyle.Bold;
        desc=T("",-876,-404,780,25,Soft);
        B("查看站内图   ↗",-14,-345,246,70,()=>MetroAtlas.Show(-1));
        T("选择车站",195,319,620,36,Color.white).fontStyle=FontStyle.Bold;
        // 每个车站按钮单独保存循环索引，点击时只选中对应车站。
        for(int i=0;i<3;i++)
        {
            int n=i;
            stations[i]=B("",540,217-i*96,688,82,()=>{GameSettings.StationIndex=n;Refresh();});
            var label=stations[i].GetComponentInChildren<Text>();
            label.alignment=TextAnchor.MiddleLeft;
            label.fontSize=27;
        }
        incidentLabel=B("选择灾情",426,-84,464,68,OpenScenarios).GetComponentInChildren<Text>();
        incidentLabel.color=Teal;incidentLabel.fontSize=26;
        B("调整参数",794,-82,176,56,()=>{options.SetActive(true);Refresh();});
        exits=T("",198,-205,695,22,Soft);
        var start=B("开始演练                                      →",540,-350,688,104,StartGame);
        start.image.color=Teal;start.GetComponentInChildren<Text>().color=Ink;
        start.GetComponentInChildren<Text>().fontSize=33;
        T("先完成避险判断    /    查看本轮扶梯、直梯提示，按模拟指令转移    /    实际通行请以车站广播和工作人员指引为准",-878,-488,1740,20,Soft);
        BuildOptions();BuildScenarios();BuildPresets();Refresh();
    }
    // 菜单文字和按钮共用当前根节点，构建弹窗时可临时切换父对象。
    Text T(string s,float x,float y,float w,int size,Color c)=>UIUtility.CreateText(root,"Text",s,size,c,TextAnchor.MiddleLeft,new Vector2(w,94),new Vector2(x+w/2,y));
    // 以按钮中心为定位点，先赋予常规底色，再由刷新逻辑处理选中状态。
    Button B(string s,float x,float y,float w,float h,UnityEngine.Events.UnityAction click)
    {
        var b=UIUtility.CreateButton(root,s,s,new Vector2(w,h),new Vector2(x,y),24,click);
        b.image.color=Panel;
        return b;
    }
    // 根据题库生成灾情列表，题干、设备策略和放行提示随选择联动。
    void BuildScenarios(){
        var old=root;
        scenarios=UIUtility.CreateFullImage(root.parent,"Scenarios",Ink,true).gameObject;
        root=scenarios.transform;
        T("选择灾情",-790,430,950,45,Color.white).fontStyle=FontStyle.Bold;
        T("站内疏散训练    /    选择后可查看初始情境和通行限制",-790,349,1400,24,Soft);
        UIUtility.CreateBoxImage(root,"Line",new Vector2(1580,2),new Vector2(0,291),Panel);
        for(int k=0;k<choices.Length;k++){
            int i=k;
            choices[i]=B("0"+(k+1)+"     "+IncidentExercise.Lessons[k].label,-510,219-95*k,560,77,()=>{GameSettings.Scenario=i;Refresh();});
            choices[i].name="Scenario"+i;
        }
        T("本轮情境",-80,220,800,32,Teal).fontStyle=FontStyle.Bold;
        description=T("",-80,93,838,28,Color.white);
        advice=T("",-80,-73,857,24,Soft);
        advice.rectTransform.sizeDelta=new Vector2(857,154);
        upPolicy=B("",340,-215,840,74,()=>{GameSettings.AllowUp=!GameSettings.AllowUp;Refresh();});
        upPolicy.name="EscalatorPolicy";
        var done=B("确认灾情",340,-350,840,88,CloseScenarios);
        done.image.color=Teal;done.GetComponentInChildren<Text>().color=Ink;
        scenarios.SetActive(false);root=old;
    }
    // 每次重新打开灾情页，都按最新参数刷新设备策略和题目。
    public void OpenScenarios(){scenarios.SetActive(true);Refresh();}
    // 确认选择后保存配置，并将最新灾情同步到主菜单摘要。
    void CloseScenarios(){scenarios.SetActive(false);GameSettings.Apply();Refresh();}
    // 参数面板同时提供数值步进、策略开关和单独选择出口的按钮。
    void BuildOptions()
    {
        var old=root;
        options=UIUtility.CreateFullImage(root.parent,"Options",Ink,true).gameObject;
        root=options.transform;
        UIUtility.CreateBoxImage(root,"Line",new Vector2(1470,2),new Vector2(0,292),Panel);
        UIUtility.CreateBoxImage(root,"Divider",new Vector2(2,527),new Vector2(53,0),Panel);
        T("应急演练参数",-736,414,800,43,Color.white);
        T("点击数值可输入时限（1 至 3600 秒）和随机种子（1 至 999）。",-734,341,1040,23,Soft);
        ride=B("",459,399,544,74,()=>{if(GameSettings.Support.enabled&&GameSettings.Support.fault!=0)GameSettings.Support.fault=0;else GameSettings.Ride=(GameSettings.Ride+1)%4;Refresh();}).GetComponentInChildren<Text>();
        T("切换警报时的乘梯情景，含一名模拟乘客。",250,338,530,21,Soft);
        string[] labels={"参与方式","站内乘客","乘客步速","开放出口","警报触发","随机种子"};
        for(int i=0;i<labels.Length;i++)
        {
            int k=i;
            float y=225-i*91;
            T(labels[i],-730,y,300,27,Color.white);
            B("−",-452,y,70,64,()=>Change(k,-1));
            values[i]=T("",-395,y,302,25,Teal);
            values[i].alignment=TextAnchor.MiddleCenter;
            B("+",-36,y,70,64,()=>Change(k,1));
        }
        T("操作方式",135,225,300,27,Color.white);
        B("键鼠 / 触屏",546,225,380,68,()=>{GameSettings.ControlMode=1-GameSettings.ControlMode;Refresh();}).name="InputChoice";
        T("音量",135,134,240,27,Color.white);
        T("体验者移速",135,43,240,27,Color.white);
        for(int i=0;i<2;i++)
        {
            int k=i+6;
            B("−",391,134-91*i,70,64,()=>Change(k,-1));
            B("+",701,134-91*i,70,64,()=>Change(k,1));
            T("",426,134-91*i,240,25,Teal).name="Value"+k;
        }
        route=B("",285,-63,305,67,()=>{GameSettings.Balanced=!GameSettings.Balanced;Refresh();});
        spread=B("",615,-63,305,67,()=>{GameSettings.Spread=!GameSettings.Spread;Refresh();});
        low=B("",285,-150,305,67,()=>{GameSettings.Low=!GameSettings.Low;Refresh();});
        trace=B("",615,-150,305,67,()=>{GameSettings.Trace=!GameSettings.Trace;Refresh();});
        T("逐口开关    /    须保留至少一个出口",135,-223,650,21,Soft);
        // 出口按钮按 A 到 H 预建，显示范围由车站的实际出口数决定。
        for(int j=0;j<8;j++){
            int id=j;
            pins[j]=B(((char)(65+j)).ToString(),165+j*79,-285,66,58,()=>{GameSettings.Toggle(id);Refresh();});
        }
        seed=values[5].gameObject.AddComponent<InputField>();
        values[5].raycastTarget=true;
        seed.textComponent=values[5];seed.contentType=InputField.ContentType.IntegerNumber;seed.characterLimit=3;
        // 完成输入后才尝试解析种子，无效输入由当前有效设置覆盖。
        seed.onEndEdit.AddListener(v=>{if(int.TryParse(v,out var n))GameSettings.Seed=n;Refresh();});
        T("疏散时限 / 秒",-730,-321,235,27,Color.white);
        B("−",-452,-321,70,64,()=>{GameSettings.Limit-=15;Refresh();});
        limit=DrillControls.TimeField(root,new Vector2(-244,-321));
        B("+",-36,-321,70,64,()=>{GameSettings.Limit+=15;Refresh();});
        B("恢复默认",-581,-415,295,68,()=>{GameSettings.Preset(-1);Refresh();});
        baseline=B("",-213,-415,390,68,()=>{GameSettings.Baseline=!GameSettings.Baseline;Refresh();});
        clock=B("",182,-415,338,68,()=>{GameSettings.FixedClock=!GameSettings.FixedClock;Refresh();});
        var done=B("保存并返回",596,-415,342,68,Close);
        done.image.color=Teal;done.GetComponentInChildren<Text>().color=Ink;
        options.SetActive(false);
        root=old;
    }
    // 行号对应面板参数，sign 表示增加或减少，数值边界由 GameSettings 约束。
    void Change(int i,int sign)
    {
        if(i==0) GameSettings.Observer=!GameSettings.Observer;
        if(i==1) GameSettings.Count+=10*sign;
        if(i==2) GameSettings.Pace+=.1f*sign;
        // 出口选择在全开与各单口之间循环，内涝时跳过 A 口。
        if(i==3){int c=GameSettings.Codes[GameSettings.StationIndex].Length+1; int next=(GameSettings.Exit+1+c+sign)%c-1;
            if(IncidentExercise.Flood&&next==0)next=sign>0?1:-1;
            GameSettings.Exit=next;}
        if(i==4) GameSettings.Manual=!GameSettings.Manual;
        if(i==5) GameSettings.Seed+=sign;
        if(i==6) GameSettings.Volume+=sign*.1f;
        if(i==7) GameSettings.MoveSpeed+=sign*.1f;
        Refresh();
    }
    // 每次修改后从同一份设置回读显示值，保持主界面和各弹窗一致。
    void Refresh()
    {
        int selected=GameSettings.StationIndex;
        int mode=GameSettings.Scenario;
        incidentLabel.text="灾情    /    "+IncidentExercise.Current.label+"     〉";
        description.text=IncidentExercise.Current.scene;
        // 火灾实验组才显示扶梯选项，是否实际开放还需进站后检查。
        upPolicy.gameObject.SetActive(mode==0&&!GameSettings.Baseline);
        upPolicy.image.color=GameSettings.AllowUp?new Color32(27,99,87,255):Panel;
        upPolicy.GetComponentInChildren<Text>(true).text=GameSettings.AllowUp?
            "火灾推演    /    站务放行指定上行扶梯      ·      点击切换":"火灾推演    /    仅固定楼梯      ·      点击切换";
        advice.text=(IncidentExercise.Hold?"等待明确指令，获准后再转移。":"完成避险判断，按模拟指令转移。")+"\n"
            +StationEnvironment.Effect+"。本轮普通直梯停用。\n"
            +(GameSettings.AllowUp?"假设指定上行扶梯符合疏散条件，固定楼梯仍开放。\n该设定仅用于教学，不代表实际车站的设备状态。":
              GameSettings.Baseline?"对照组只走固定楼梯。关闭对照模式可切换扶梯方案。":
              mode==0?"未获准时只走固定楼梯，停运扶梯不能自行当楼梯。":"本轮扶梯停用，按现场指令走指定的固定楼梯。");
        for(int j=0;j<choices.Length;j++){
            choices[j].image.color=j==mode?new Color32(28,90,91,255):Panel;
            choices[j].GetComponentInChildren<Text>().color=j==mode?Teal:Color.white;
        }
        for(int i=0;i<3;i++)
        {
            bool on=i==selected;
            stations[i].image.color=on?new Color32(28,90,91,255):Panel;
            var t=stations[i].GetComponentInChildren<Text>();
            t.text="    0"+(i+1)+"      "+GameSettings.Stops[i]+"站      <size=22>"+GameSettings.Lines[i]+"</size>";
            t.color=on?Teal:Color.white;
        }
        // 用同一个站点索引更新预览图、站名、站型说明和出口数量。
        cover.texture=Resources.Load<Texture2D>("Metro/Cover"+selected);
        nameLabel.text=GameSettings.Stops[selected]+"站";
        desc.text=GameSettings.StationDesc+"    /    "+GameSettings.Codes[selected].Length+" 个模拟出口";
        values[0].text=GameSettings.Observer?"俯视观察":"第一人称";
        values[1].text=GameSettings.Count+" 人";
        values[2].text=GameSettings.Pace.ToString("0.0")+" 倍";
        values[3].text=GameSettings.Mask==GameSettings.Allowed?(IncidentExercise.Flood?"除 A 口外开放":"全部开放"):"仅 "+GameSettings.OpenExits+" 口";
        values[4].text=GameSettings.Manual?"先漫游再按 G":"自动警报";
        limit.SetTextWithoutNotify(GameSettings.Limit.ToString());
        ride.text=GameSettings.Support.enabled&&GameSettings.Support.fault>0?"救援设定    /    "+GameSettings.Support.Fault:"乘梯情景    /    "+new[]{"按实际位置","直梯内","上行扶梯上","下行扶梯上"}[GameSettings.Ride]+"     〉";
        seed.SetTextWithoutNotify(GameSettings.Seed.ToString("000"));
        baseline.gameObject.SetActive(mode==0);
        baseline.GetComponentInChildren<Text>(true).text=GameSettings.Baseline?"火灾对照  /  不设烟区":"火灾  /  烟区封控";
        route.GetComponentInChildren<Text>(true).text=GameSettings.Balanced?"路径  /  排队估时":"路径  /  距离最短";
        spread.GetComponentInChildren<Text>(true).text=GameSettings.Spread?"起点  /  分层分散":"起点  /  原始分布";
        low.GetComponentInChildren<Text>(true).text=GameSettings.Low?"画质  /  流畅":"画质  /  标准";
        clock.GetComponentInChildren<Text>(true).text=GameSettings.FixedClock?"实验计时  /  固定步长":"演示计时  /  实时";
        trace.GetComponentInChildren<Text>(true).text=GameSettings.Trace?"轨迹记录  /  开":"轨迹记录  /  关";
        // 隐藏本站不存在的出口，再按灾情限制与用户选择更新可用状态。
        for(int j=0;j<8;j++){
            pins[j].gameObject.SetActive(j<GameSettings.Codes[selected].Length);
            pins[j].interactable=(GameSettings.Allowed&(1<<j))!=0;
            pins[j].image.color=GameSettings.IsOpen(j)?new Color32(9,121,106,255):new Color32(97,58,55,255);
            pins[j].GetComponentInChildren<Text>(true).text=((char)(65+j)).ToString()+(GameSettings.IsOpen(j)?"":"×");
        }
        exits.text=values[0].text+"     /     "+values[1].text+"     /     "+values[2].text+"步速    /    "+GameSettings.Limit+" 秒\n"+values[3].text+"     /     "+values[4].text+"     /     种子 "+values[5].text+"\n"+(GameSettings.Balanced?"排队估时":"距离最短")+"   /   "+StationEnvironment.Effect+(GameSettings.Support.enabled?"   /   "+GameSettings.Support.Staff+"人"+GameSettings.Support.Policy:GameSettings.AllowUp?"   /   指定扶梯":"   /   固定楼梯");
        options.transform.Find("InputChoice").GetComponentInChildren<Text>(true).text=GameSettings.ControlModeText+"     ↔";
        for(int k=6;k<=7;k++){
            var v=options.transform.Find("Value"+k).GetComponent<Text>();
            v.alignment=TextAnchor.MiddleCenter;
            v.text=k==6?GameSettings.VolumeText:GameSettings.MoveSpeedText;
        }
    }
    // 每个演示预设一次配置完整的一组参数，方便重复展示相同情境。
    public void BuildPresets(){
        var old=root;
        presets=UIUtility.CreateFullImage(root.parent,"Presets",Ink,true).gameObject;
        root=presets.transform;
        T("演示预设",-730,405,1200,44,Color.white);
        T("选择后可继续调整参数。对照组固定为种子 042、步速 1.0。",-730,320,1450,24,Soft);
        string[] names={"小和山    /    40 人    ·    手动警报与第一人称漫游","西溪湿地南    /    80 人    ·    五口全开","西溪湿地南    /    80 人    ·    仅 B 口","西湖文化广场    /    40 人    ·    分层分散与排队估时","西溪湿地南    /    80 人    ·    暴雨内涝"};
        for(int i=0;i<5;i++){
            int n=i;B("0"+(n+1)+"      "+names[i],0,204-i*119,1460,94,()=>{GameSettings.Preset(n);GameSettings.Apply();presets.SetActive(false);Refresh();});
        }
        B("取消",540,-397,380,75,()=>presets.SetActive(false));
        presets.SetActive(false);root=old;
    }
    // 关闭参数面板时应用并保存配置，刷新选站页摘要。
    void Close(){options.SetActive(false);GameSettings.Apply();Refresh();}
    // 当前弹窗优先响应快捷键，防止确认选项时同时启动游戏。
    void Update()
    {
        if(MetroAtlas.Visible||loading||!scenarios||!options)return;
        if(supportPanel){if(Input.GetKeyDown(KeyCode.Escape))CloseSupport();return;}
        if(presets.activeSelf){if(Input.GetKeyDown(KeyCode.Escape))presets.SetActive(false);return;}
        if(scenarios.activeSelf){if(Input.GetKeyDown(KeyCode.Escape)||Input.GetKeyDown(KeyCode.Return))CloseScenarios();return;}
        if(Input.GetKeyDown(KeyCode.Escape)&&options.activeSelf) Close();
        if(Input.GetKeyDown(KeyCode.Return)&&!options.activeSelf)StartGame();
    }
    // 加载标志与遮罩共同防止连点，多次点击只发起一次场景切换。
    public void StartGame()
    {
        if(loading)return;
        loading=true; GameSettings.Apply();
        var shade=UIUtility.CreateFullImage(root.parent,"Loading",Ink,true);
        UIUtility.CreateText(shade.transform,"Loading","正在载入    /    "+GameSettings.StationName,38,Teal,TextAnchor.MiddleCenter,new Vector2(1500,100),Vector2.zero);
        SceneManager.LoadSceneAsync(GameSettings.SceneName);
    }
}


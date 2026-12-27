using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

// 管理从情境提问、纠错到确认放行的教学流程，人群移动由最后一步启动。
// This is an instructional pause. Only the staff-cleared walking phase is timed.
public sealed class IncidentExercise : MonoBehaviour
{
    // 每个题目把稳定标识、题干、两种选择、解释、放行指令和行动目标绑定在一起。
    public sealed class Lesson {
        public readonly string id,label,scene,choice,alternative,reason,release,goal;
        // 题目构造时保留正确选项和备选项的语义，显示顺序在出题时决定。
        public Lesson(string id,string label,string scene,string choice,string alternative,string reason,string release,string goal){
            this.id=id;this.label=label;this.scene=scene;this.choice=choice;this.alternative=alternative;
            this.reason=reason;this.release=release;this.goal=goal;
        }
    }
    // 数组顺序与设置中的灾情编号、设备提示和环境效果对应。
    public static readonly Lesson[] Lessons={
        new Lesson("fire_fixed_stairs","火灾与烟气",
            "站内出现烟气，工作人员正组织疏散。你发现前方通道已被浓烟遮挡。此时应如何处理？",
            "报告火情，避开浓烟，听从引导","仍按原来的最短路线走",
            "远离火源和浓烟，及时报告站务人员并在安全处拨打 119。列车内可用紧急通话装置联系司机，切勿擅自开门、破窗或进入轨道。",
            "站务人员已确认可用路线，请沿标识有序撤离。","避开烟气，沿开放楼梯撤离"),
        new Lesson("power_loss","停电",
            "站内照明中断，应急照明已开启。站台没有烟气或进水，广播要求乘客暂时等候。",
            "远离站台边缘，等候广播指令","自行寻找其他通道离开",
            "保持镇静，留意应急标识，按现场指令行动。若列车停在区间，切勿扒门、跳车或进入隧道。出现新的危险应及时报告。",
            "广播已通知疏散。请按应急标识和站务指引离站。","留意应急照明，按指引离站"),
        new Lesson("flooding","暴雨内涝",
            "本轮设定 A 口发生倒灌，车站已关闭该口，工作人员正引导乘客向未受淹的高处转移。",
            "避开积水，按指引向高处转移","返回原位置取回行李",
            "不涉水、不折返取物，不使用直梯。遇险及时告知工作人员，受困时拨打 110 或 119，说明站名、楼层和位置。",
            "A 口禁行。请沿工作人员指定的未受淹路线向上转移。","避开 A 口，向未受淹高处转移"),
        new Lesson("violent_incident","枪击与突发暴力",
            "站厅发生暴力事件，现场情况尚不明确。你已在远离事发点的位置，警方正组织处置。",
            "保护自己，安全时报警，听从警方指令","靠近事发点了解情况",
            "远离事发区域，切勿围观或接近。无法安全撤离时先躲避。在确保安全的情况下拨打 110，说明位置与所见情况。",
            "警方已确认当前区域可撤离，请跟随现场人员转移。","远离事发区，按警方指引撤离"),
        new Lesson("blast_or_arson","爆炸或纵火",
            "站内传来异常巨响并出现烟火。工作人员已要求乘客远离事发区域，现场仍有不明物品。",
            "远离烟火与可疑物，安全后报警","留在事发点附近拍摄",
            "不要接触可疑物品，不返回事发区域。安全时向工作人员报告并拨打 110，发现火情拨打 119。需要救治时联系 120。",
            "现场人员已划定通行路线，请避开封控区有序离站。","避开封控区，不围观、不折返"),
        new Lesson("suspected_chemical","疑似化学危害",
            "站内有乘客感到眼鼻刺激，附近存在来源不明的气体。现场人员正在引导大家远离该区域。",
            "远离异常区域，报告并寻求救助","凭气味自行判断是否安全",
            "不要接触、靠近或自行辨认不明物质。尽快离开受影响区域并报告，感到不适及时求医或拨打 120。普通衣物不能提供可靠的化学防护。",
            "救援人员已指定转移方向，请前往未受影响的区域。","远离异常区域，不适及时求助"),
        new Lesson("hostage","人质劫持",
            "发生劫持事件，当前没有安全撤离条件。此阶段只练习如何保护自己，不进行移动计时。",
            "保持冷静，避免刺激对方，等待救援","自行介入现场处置",
            "避免突然动作和主动对抗，保护自身安全。警方到场时听从指令，不妨碍救援。只有确认获救并获准转移后才进入疏散阶段。",
            "情境已切换至获救后。警方现已允许转移，请配合疏散。","已获救，跟随现场人员离站")
    };
    // 所有界面从同一索引取题，需等候指令的情境另有第二阶段文案。
    public static Lesson Current=>Lessons[GameSettings.Scenario];
    public static bool Flood=>GameSettings.Scenario==2;
    public static bool Hold=>GameSettings.Scenario==1||GameSettings.Scenario==3||GameSettings.Scenario==6;
    // active 用于拦截重复出题，Ready 表示已答对，Released 表示已确认转移。
    static IncidentExercise active;
    public static bool Pending=>active!=null;
    public int Corrections {get;private set;}
    public bool Released {get;private set;}
    public bool CorrectFirst{get;private set;}
    public bool Ready{get;private set;}
    CrowdManager crowd;
    Canvas panel;
    float rate;
    InputField limit;
    Text stage,prompt,explain,feedback;
    Button first,second,release;
    Text escalatorState,escalatorDetail;
    Image stateBar;
    static readonly Color caution=new Color32(255,204,134,255);
    // 两组提示按相同的灾情顺序排列，分别说明扶梯和普通直梯的限制。
    static readonly string[] escTips={
        "未获站务放行。只有符合疏散条件、持续同向运行的指定扶梯才可能开放。",
        "供电中断，停运扶梯不可自行当楼梯。留意应急照明和广播。",
        "积水可能影响设备和供电。避开进水的扶梯及出入口。",
        "事发区尚未排除危险。不要靠近扶梯口聚集，听从警方指令。",
        "烟火或冲击可能损坏设备。远离事发区，按指定路线转移。",
        "扶梯可能通向受影响区域。按救援人员指引避开污染区。",
        "警方未指定扶梯通行。获救并获准转移后，跟随现场人员撤离。"
    };
    static readonly string[] liftTips={
        "普通直梯不用于火场疏散。仅在救援人员组织下使用指定疏散电梯。",
        "停电可能导致困人。若已被困，用轿厢对讲求助，勿自行扒门。",
        "井道可能进水，勿乘直梯。按指引向未受淹的高处转移。",
        "本轮未开放直梯。远离事发区域，切勿自行前往电梯厅等候。",
        "勿等候普通直梯，避免断电受困。需要协助时联系站务人员。",
        "本轮未开放直梯。不要自行进入轿厢或前往受影响的楼层。",
        "本轮未开放直梯。获救后如有行动困难，请向现场人员求助。"
    };
    // 传入文字左边缘坐标，创建控件时换算到中心锚点。
    Text Detail(string id,string value,float x,float y,int size,float width,Color color){
        return UIUtility.CreateText(panel.transform,id,value,size,color,TextAnchor.MiddleLeft,new Vector2(width,66),new Vector2(x+width/2,y));
    }
    // 先以停用状态绘制两类设备，再按本轮扶梯检查结果更新第一行。
    void Equipment(){
        for(int k=0;k<2;k++){
            float y=38-k*83;
            UIUtility.CreateBoxImage(panel.transform,"EquipmentRow",new Vector2(1290,76),new Vector2(0,y),new Color32(24,52,64,255));
            var bar=UIUtility.CreateBoxImage(panel.transform,"StatusBar",new Vector2(5,76),new Vector2(-642,y),caution);
            Detail("Equipment",k==0?"自动扶梯":"普通直梯",-616,y,26,122,Color.white).fontStyle=FontStyle.Bold;
            var status=Detail(k==0?"EscalatorStatus":"LiftStatus","停用",-475,y,25,124,caution);
            var tip=Detail(k==0?"EscalatorAdvice":"LiftAdvice",k==0?escTips[GameSettings.Scenario]:liftTips[GameSettings.Scenario],-346,y,23,964,Color.white);
            if(k==0){escalatorState=status;escalatorDetail=tip;stateBar=bar;}
        }
        // 通过设备检查只说明具备候选条件，仍需等候放行指令。
        if(crowd.OpenEscalators>0){
            escalatorState.text="待指令";
            escalatorDetail.text="本轮假设部分上行扶梯符合疏散条件。等站务明确放行，只乘指定扶梯。";
        }
    }
    Color ink=new Color32(13,35,46,255), aqua=new Color32(94,232,203,255),soft=new Color32(182,207,215,255);
    // 题干、反馈和解释共用左对齐的文字区域。
    Text Line(string text,float y,int font,float height,Color color){
        return UIUtility.CreateText(panel.transform,"Brief",text,font,color,TextAnchor.MiddleLeft,new Vector2(1270,height),new Vector2(0,y));
    }
    // 关闭按钮自动导航，避免方向键改变当前答题焦点。
    Button ActionButton(string id,string text,float x,float y,float w,UnityEngine.Events.UnityAction callback){
        var b=UIUtility.CreateButton(panel.transform,id,text,new Vector2(w,86),new Vector2(x,y),27,callback);
        b.image.color=new Color32(37,78,91,255);
        var nav=b.navigation;nav.mode=Navigation.Mode.None;b.navigation=nav;
        return b;
    }
    // 记下当前模拟倍速并暂停时间与音频，释放光标以供作答。
    public void Present(CrowdManager owner){
        crowd=owner;active=this;rate=Time.timeScale;
        Time.timeScale=0; AudioListener.pause=true;
        crowd.Flow.player.LockCursor(false);
        if(crowd.Flow.routeGuide)crowd.Flow.routeGuide.gameObject.SetActive(false);
        panel=UIUtility.CreateCanvas("IncidentBriefing",250);
        var root=panel.transform;
        UIUtility.CreateFullImage(root,"Dim",new Color32(3,17,26,192),true);
        UIUtility.CreateBoxImage(root,"Card",new Vector2(1450,966),Vector2.zero,ink);
        UIUtility.CreateBoxImage(root,"Rule",new Vector2(1290,2),new Vector2(0,297),new Color32(63,94,105,255));
        stage=Line("01    /    避险判断          "+GameSettings.Stops[GameSettings.StationIndex]+"站      ·      推演暂停",418,24,54,aqua);
        Line(Current.label,350,44,70,Color.white).fontStyle=FontStyle.Bold;
        prompt=Line(Current.scene,216,30,139,Color.white);
        Line("本轮设备提示    /    实际通行请听从车站广播和工作人员指引",110,22,45,soft);
        Equipment();
        Detail("TimerTitle","时限 / 秒",65,397,23,118,soft);
        limit=DrillControls.TimeField(root,new Vector2(278,397));
        feedback=Line("请选择此时的应对方式。",-135,26,73,soft);
        // 用灾情、车站和种子共同决定正确选项的位置，相同实验参数可复现。
        CorrectFirst=(GameSettings.Scenario+GameSettings.StationIndex+GameSettings.Seed)%2==0;
        first=ActionButton("ResponseA","A    "+(CorrectFirst?Current.choice:Current.alternative),-324,-228,620,()=>Respond(true));
        second=ActionButton("ResponseB","B    "+(CorrectFirst?Current.alternative:Current.choice),324,-228,620,()=>Respond(false));
        release=ActionButton("Clearance","收到指令，开始转移    →",311,-228,648,Release);
        var action=Detail("RouteSummary","",-635,-228,25,592,Color.white);
        action.gameObject.SetActive(false);
        release.image.color=aqua;release.GetComponentInChildren<Text>().color=ink;release.gameObject.SetActive(false);
        explain=Line("《杭州市地铁乘车规则》第十八条    /    听从现场工作人员或广播指引，有序疏散。",-327,22,63,soft);
        Line("行动不便请联系站务人员协助，勿自行乘轮椅上扶梯。作答和等待时间不计入疏散用时。",-402,21,58,soft);
        if(crowd.Rescue.Count>0)feedback.text=crowd.Rescue.Alert;
        var back=ActionButton("LeaveExercise","返回选站",530,397,210,()=>{Time.timeScale=1;AudioListener.pause=false;SceneManager.LoadScene("MainMenu");});
        back.GetComponentInChildren<Text>().fontSize=23;
    }
    // 答错时累计纠错次数并保留题目，答对后才显示放行确认按钮。
    public void Respond(bool left){
        if(Ready||Released)return;
        if(left!=CorrectFirst){
            Corrections++;
            feedback.color=new Color32(255,211,119,255);
            feedback.text="请重新选择。建议"+Current.choice+"。";
            return;
        }
        Ready=true;
        stage.text=Hold?"02    /    等候阶段结束      ·      已收到模拟转移指令":"02    /    处置要点      ·      模拟疏散指令";
        prompt.text=Current.reason;
        feedback.color=aqua; feedback.text=Current.release;
        first.gameObject.SetActive(false);second.gameObject.SetActive(false);
        release.gameObject.SetActive(true);
        // 设备说明与路径摘要共用本轮可用扶梯数，避免给出互相冲突的指令。
        bool allowed=crowd.OpenEscalators>0;
        if(allowed){
            escalatorState.text="限上行";
            escalatorState.color=stateBar.color=aqua;
            escalatorDetail.text="站务已放行标有“疏散上行”的扶梯。握稳扶手，勿奔跑、逆行或在出口停留。";
        }
        var summary=panel.transform.Find("RouteSummary").GetComponent<Text>();
        summary.text=allowed?"可走固定楼梯或指定上行扶梯":"按指引走开放的固定楼梯";
        summary.gameObject.SetActive(true);
        if(crowd.Rescue.Count>0){
            AwaitingRescue=true;
            prompt.text=crowd.Rescue.Instruction;
            feedback.text="乘梯人员先完成求助与等候步骤。演练将模拟站务响应。";
            summary.text=crowd.Rescue.Count+" 人正在乘梯    /    计时尚未开始";
            release.gameObject.SetActive(false);
            ActionButton("ContactStaff","模拟求助，等候工作人员指引",311,-228,648,AcknowledgeRescue);
        }
        explain.text="开放出口  "+GameSettings.OpenExits+"    /    "+StationEnvironment.Effect+"    /    疏散闸机全部放行，请向外通行。";
    }
    // 仅允许确认一次，恢复进入问答前的倍速并按观察模式切换操作权限。
    public bool AwaitingRescue {get;private set;}

    public void AcknowledgeRescue()
    {
        if(!AwaitingRescue)return;
        AwaitingRescue=false;
        stage.text="03    /    模拟站务响应      ·      等待放行";
        prompt.text=crowd.Rescue.Instruction;
        feedback.text="已联系站务。仅在获准且平台可通行时离梯，否则继续等待救援。";
        panel.transform.Find("ContactStaff").gameObject.SetActive(false);
        release.gameObject.SetActive(true);
    }

    public void Release(){
        if(!Ready||Released||AwaitingRescue)return;
        DrillControls.Commit(limit);
        GameSettings.Save();
        Released=true;active=null;panel.gameObject.SetActive(false);Destroy(panel.gameObject);
        Time.timeScale=rate;AudioListener.pause=false;
        crowd.Flow.player.LockCursor(!MetroControl.IsWatching&&GameSettings.ControlMode==0);
        if(crowd.Flow.routeGuide)crowd.Flow.routeGuide.gameObject.SetActive(!MetroControl.IsWatching);
        // 停电情境叠加不拦截点击的暗色遮罩，保留界面操作。
        if(GameSettings.Scenario==1){
            var dim=UIUtility.CreateCanvas("EmergencyLighting",0);
            UIUtility.CreateFullImage(dim.transform,"LowLight",new Color32(2,11,28,93),false);
        }
        // 从此处才开始记录实际转移用时。
        crowd.StartMovement();
    }
    // 切换场景销毁面板时释放静态引用，避免阻塞下一轮问答。
    void OnDestroy(){if(active==this)active=null;}
}

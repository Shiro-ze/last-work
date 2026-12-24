using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

// This is an instructional pause. Only the staff-cleared walking phase is timed.
public sealed class IncidentExercise : MonoBehaviour
{
    public sealed class Lesson {
        public readonly string id,label,scene,choice,alternative,reason,release,goal;
        public Lesson(string id,string label,string scene,string choice,string alternative,string reason,string release,string goal){
            this.id=id;this.label=label;this.scene=scene;this.choice=choice;this.alternative=alternative;
            this.reason=reason;this.release=release;this.goal=goal;
        }
    }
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
    public static Lesson Current=>Lessons[GameSettings.Scenario];
    public static bool Flood=>GameSettings.Scenario==2;
    public static bool Hold=>GameSettings.Scenario==1||GameSettings.Scenario==3||GameSettings.Scenario==6;
    static IncidentExercise active;
    public static bool Pending=>active!=null;
    public int Corrections {get;private set;}
    public bool Released {get;private set;}
    public bool CorrectFirst{get;private set;}
    public bool Ready{get;private set;}
    CrowdManager crowd;
    Canvas panel;
    float rate;
    Text stage,prompt,explain,feedback;
    Button first,second,release;
    Color ink=new Color32(13,35,46,255), aqua=new Color32(94,232,203,255),soft=new Color32(182,207,215,255);
    Text Line(string text,float y,int font,float height,Color color){
        return UIUtility.CreateText(panel.transform,"Brief",text,font,color,TextAnchor.MiddleLeft,new Vector2(1270,height),new Vector2(0,y));
    }
    Button ActionButton(string id,string text,float x,float y,float w,UnityEngine.Events.UnityAction callback){
        var b=UIUtility.CreateButton(panel.transform,id,text,new Vector2(w,86),new Vector2(x,y),27,callback);
        b.image.color=new Color32(37,78,91,255);
        var nav=b.navigation;nav.mode=Navigation.Mode.None;b.navigation=nav;
        return b;
    }
    public void Present(CrowdManager owner){
        crowd=owner;active=this;rate=Time.timeScale;
        Time.timeScale=0; AudioListener.pause=true;
        crowd.Flow.player.LockCursor(false);
        if(crowd.Flow.routeGuide)crowd.Flow.routeGuide.gameObject.SetActive(false);
        panel=UIUtility.CreateCanvas("IncidentBriefing",250);
        var root=panel.transform;
        UIUtility.CreateFullImage(root,"Dim",new Color32(3,17,26,192),true);
        UIUtility.CreateBoxImage(root,"Card",new Vector2(1450,880),Vector2.zero,ink);
        UIUtility.CreateBoxImage(root,"Rule",new Vector2(1270,2),new Vector2(0,197),new Color32(63,94,105,255));
        stage=Line("01    /    避险判断          "+GameSettings.Stops[GameSettings.StationIndex]+"站      ·      推演暂停",348,25,60,aqua);
        Line(Current.label,260,47,80,Color.white).fontStyle=FontStyle.Bold;
        prompt=Line(Current.scene,104,31,144,Color.white);
        feedback=Line("请选择此时的应对方式。", -45,26,76,soft);
        CorrectFirst=(GameSettings.Scenario+GameSettings.StationIndex+GameSettings.Seed)%2==0;
        first=ActionButton("ResponseA","A    "+(CorrectFirst?Current.choice:Current.alternative),-324,-160,620,()=>Respond(true));
        second=ActionButton("ResponseB","B    "+(CorrectFirst?Current.alternative:Current.choice),324,-160,620,()=>Respond(false));
        release=ActionButton("Clearance","收到指令，开始转移    →",311,-189,648,Release);
        release.image.color=aqua;release.GetComponentInChildren<Text>().color=ink;release.gameObject.SetActive(false);
        explain=Line("《杭州市地铁乘车规则》第十八条    /    听从现场工作人员或广播指引，有序疏散。",-303,22,68,soft);
        Line("仅供教学。题目作答和等待指令的时间不计入模拟疏散用时。",-365,21,56,soft);
        var back=ActionButton("LeaveExercise","返回选站",530,344,210,()=>{Time.timeScale=1;AudioListener.pause=false;SceneManager.LoadScene("MainMenu");});
        back.GetComponentInChildren<Text>().fontSize=23;
    }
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
        explain.text="本轮开放出口  "+GameSettings.OpenExits+"    /    "+StationEnvironment.Effect+"    /    仅使用固定楼梯。";
    }
    public void Release(){
        if(!Ready||Released)return;
        Released=true;active=null;panel.gameObject.SetActive(false);Destroy(panel.gameObject);
        Time.timeScale=rate;AudioListener.pause=false;
        crowd.Flow.player.LockCursor(!MetroControl.IsWatching&&GameSettings.ControlMode==0);
        if(crowd.Flow.routeGuide)crowd.Flow.routeGuide.gameObject.SetActive(!MetroControl.IsWatching);
        if(GameSettings.Scenario==1){
            var dim=UIUtility.CreateCanvas("EmergencyLighting",0);
            UIUtility.CreateFullImage(dim.transform,"LowLight",new Color32(2,11,28,93),false);
        }
        crowd.StartMovement();
    }
    void OnDestroy(){if(active==this)active=null;}
}

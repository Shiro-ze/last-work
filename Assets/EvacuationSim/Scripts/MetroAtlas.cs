using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

// 在同一图册里显示站内知识和当前车站平面图，打开期间暂停演练。
public class MetroAtlas : MonoBehaviour
{
    static MetroAtlas active;
    public static bool Visible=>active!=null;
    static readonly string[] Titles={"站台门与候车","楼梯与换层","站厅与闸机","出口与地面","广播与引导","复盘与密度"};
    static readonly string[] Photos={"Door","Cover0","Gate","Exit","Cover1","Cover2"};
    static readonly string[] Notes={
        "站台门隔开候车区与轨道。正常候车时请勿倚靠站台门，开关门期间不要触摸车门或站台门。注意站台间隙。",
        "火灾时普通直梯不用于疏散。只有具备疏散条件、持续同向运行并经站务明确放行的指定扶梯才可使用。停运扶梯不可自行当楼梯。默认走固定楼梯，行动不便请向工作人员求助。",
        "安检和客服中心位于闸外。平时按箭头使用单向进、出站闸机。紧急疏散时所有闸机释放，按站务指引向外通行，不折返。",
        "字母用于辨认不同出入口。内涝演练模拟 A 口倒灌封闭，其他情境可选全部或单个出口，进入未开放的模拟出口不会结束计时。",
        "发生火灾、停电、内涝或突发暴力时，听从现场指挥。需要转移时按广播和工作人员的指引有序疏散。真实环境下设施可用状态由现场确定。请勿把模拟路线当成现场应急指令。",
        "每 0.5 秒统计一次在途乘客。每格面积 4 平方米。密度连续达到 1.2 人/平方米满 1 秒，记为一个拥堵格。参数仅服务于方案对照。"};
    GameObject info,plan;
    RawImage photo,chart;
    Text title,body,source,empty;
    Button[] entries=new Button[Titles.Length];
    int slot,zoom=1;
    Vector2 baseSize;
    float oldScale;
    bool oldAudio,wasLocked;
    PlayerController player;
    int openedFrame;
    // 图册统一从此入口打开，标签参数决定首先显示的内容。
    public static void Show(int tab)
    {
        if(active)return;
        active=UIUtility.CreateCanvas("StationLibrary",110).gameObject.AddComponent<MetroAtlas>();
        active.Open(tab);
    }
    // 为图册导航按钮统一设置宽度、位置和点击动作。
    Button Btn(Transform t,string s,float x,float y,float w,UnityEngine.Events.UnityAction act)
    {
        var b=UIUtility.CreateButton(t,s,s,new Vector2(w,66),new Vector2(x,y),23,act);
        b.image.color=new Color32(28,68,79,255);return b;
    }
    // 使用统一的文字区域排版，用于目录、说明及来源信息。
    Text Txt(Transform t,string s,float x,float y,float w,float h,int size)
    {
        return UIUtility.CreateText(t,"Caption",s,size,Color.white,TextAnchor.MiddleLeft,new Vector2(w,h),new Vector2(x,y));
    }
    // 暂存进入图册前的倍速、音频和光标状态，关闭时原样恢复。
    void Open(int tab)
    {
        openedFrame=Time.frameCount; oldScale=Time.timeScale; oldAudio=AudioListener.pause;
        Time.timeScale=0;AudioListener.pause=true;
        player=FindObjectOfType<PlayerController>();
        if(player){wasLocked=player.CursorLocked;player.LockCursor(false);}
        UIUtility.CreateFullImage(transform,"Sheet",new Color32(12,33,45,255),true);
        Txt(transform,"车站图册    /    "+GameSettings.Stops[GameSettings.StationIndex]+"站",-492,465,740,75,34);
        Btn(transform,"知识索引",305,465,194,()=>{info.GetComponentInChildren<InputField>(true).text="";Select(0);});
        Btn(transform,"站内平面图",531,465,224,()=>Select(-1));
        Btn(transform,"返回",780,465,170,Close);
        // 知识页由可过滤的目录和右侧图文详情组成。
        info=UIUtility.CreateBox(transform,"Topics",new Vector2(1800,790),Vector2.zero).gameObject;
        var search=UIUtility.CreateBoxImage(info.transform,"Search",new Vector2(474,80),new Vector2(-620,337),new Color32(40,71,84,255));
        var input=search.gameObject.AddComponent<InputField>();
        input.textComponent=Txt(search.transform,"",0,0,428,66,24);
        input.placeholder=Txt(search.transform,"输入关键词，如 闸机、楼梯",0,0,428,66,22);
        input.placeholder.color=new Color(.72f,.83f,.84f);
        input.characterLimit=15; input.onValueChanged.AddListener(Filter);
        empty=Txt(info.transform,"没有匹配的条目，请更换关键词。",-620,198,465,90,23);
        empty.gameObject.SetActive(false);
        for(int i=0;i<Titles.Length;i++)
        {
            int n=i;
            entries[i]=Btn(info.transform,"0"+(i+1)+"      "+Titles[i],-620,221-i*97,474,()=>Select(n));
        }
        photo=UIUtility.CreateBox(info.transform,"Photo",new Vector2(1030,536),new Vector2(276,136)).gameObject.AddComponent<RawImage>();
        title=Txt(info.transform,"",270,-195,1040,64,33);
        body=Txt(info.transform,"",270,-310,1040,151,25);
        source=Txt(info.transform,"",270,-451,1040,65,19);
        source.color=new Color(.54f,.82f,.8f);
        // 平面图使用独立视口，缩放和移动时限制图像的可见区域。
        plan=UIUtility.CreateBox(transform,"Plan",new Vector2(1800,900),Vector2.zero).gameObject;
        var viewport=UIUtility.CreateBoxImage(plan.transform,"Scroll",new Vector2(1280,873),new Vector2(-226,-45),new Color32(26,53,63,255));
        viewport.gameObject.AddComponent<RectMask2D>();
        var sc=viewport.gameObject.AddComponent<ScrollRect>();
        chart=UIUtility.CreateBox(viewport.transform,"Map",Vector2.zero,Vector2.zero).gameObject.AddComponent<RawImage>();
        chart.texture=Resources.Load<Texture2D>("Metro/Plan"+GameSettings.StationIndex);
        baseSize=chart.texture?new Vector2(870f*chart.texture.width/chart.texture.height,870):new Vector2(1000,800);
        chart.rectTransform.sizeDelta=baseSize;
        sc.content=chart.rectTransform;sc.viewport=viewport.rectTransform;sc.movementType=ScrollRect.MovementType.Clamped;sc.scrollSensitivity=65;
        Btn(plan.transform,"＋   放大",645,220,330,()=>Zoom(1));
        Btn(plan.transform,"－   缩小",645,130,330,()=>Zoom(-1));
        Btn(plan.transform,"复位",645,40,330,()=>Zoom(-5));
        Txt(plan.transform,"放大后拖动图片查看细节。\n\n图中“您的位置”是原图标记。模型保留楼层与出口编号，尺寸和通道经过简化。",650,-175,350,313,24);
        Select(tab);
    }
    // 以原始显示尺寸为基准缩放，回到一倍时同时居中。
    void Zoom(int n){zoom=Mathf.Clamp(zoom+n,1,4);chart.rectTransform.sizeDelta=baseSize*zoom;if(zoom==1)chart.rectTransform.anchoredPosition=Vector2.zero;}
    // 同时检索标题和正文，匹配项紧凑排列并自动展示第一项。
    void Filter(string query)
    {
        int count=0,first=-1;
        for(int i=0;i<Titles.Length;i++){
            bool match=(Titles[i]+Notes[i]).Contains(query.Trim());
            entries[i].gameObject.SetActive(match);
            if(!match)continue;
            if(first<0)first=i;
            entries[i].GetComponent<RectTransform>().anchoredPosition=new Vector2(-620,221-count++*97);
        }
        empty.gameObject.SetActive(first<0);
        if(first>=0)Select(first);
        else{title.text=body.text=source.text="";photo.enabled=false;}
    }
    // 负索引打开车站平面图，非负索引选择相应的知识条目。
    void Select(int i)
    {
        info.SetActive(i>=0);plan.SetActive(i<0);
        if(i<0)return;
        if(!entries[i].gameObject.activeSelf)return;
        slot=i; title.text=Titles[i];body.text=Notes[i];
        source.text=i==1?"《地铁设计防火标准》6.2.1    /    《杭州市地铁乘车规则》":i==2?"《城市轨道交通客运组织与服务管理办法》第二十四条":i==0||i==4?"依据《杭州市地铁乘车规则》    /    杭州市交通运输局":"本项目教学说明    /    画面取自工程内模拟车站";
        photo.enabled=true;
        // 图片资源缺失时保留可读文字，载入成功则按原始宽高比显示。
        photo.texture=Resources.Load<Texture2D>("Metro/"+Photos[i]);
        if(!photo.texture){photo.enabled=false;source.text="图片未载入，文字说明仍可查阅";return;}
        float r=(float)photo.texture.width/photo.texture.height;
        photo.rectTransform.sizeDelta=new Vector2(526*r,526);
        for(int k=0;k<entries.Length;k++)entries[k].image.color=k==slot?new Color32(8,127,120,255):new Color32(28,68,79,255);
    }
    // 忽略打开当帧的退出键，避免同一次输入立即关掉图册。
    void Update()
    {
        if(Time.frameCount!=openedFrame&&Input.GetKeyDown(KeyCode.Escape))Close();
    }
    // 还原上一个界面的操作环境，再销毁本次创建的图册对象。
    public void Close()
    {
        Time.timeScale=oldScale; AudioListener.pause=oldAudio;
        if(player)player.LockCursor(wasLocked);
        Destroy(gameObject);
    }
}

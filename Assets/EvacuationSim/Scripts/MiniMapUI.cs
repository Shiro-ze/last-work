using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>小地图中的一层（相对矩形的半宽/半长，单位 m）。</summary>
[System.Serializable]
public struct MiniMapLevel
{
    public string name;
    public float y;
    public float halfX;
    public float halfZ;
}

/// <summary>小地图上的一个出口（level 从 1 开始）。</summary>
[System.Serializable]
public struct MiniMapExit
{
    public string name;
    public int level;
    public float x;
    public float z;
}

/// <summary>
/// 右下角小地图：绘制当前楼层的平面轮廓、本层出口和玩家位置；
/// 点击小地图（或按 M 键）展开全站示意图，再次点击收起。
/// 全部 UI 运行时用 uGUI 生成，无需预制体。
/// </summary>
public class MiniMapUI : MonoBehaviour
{
    public PlayerController player;
    public GameFlowManager flow;
    public MiniMapLevel[] levels = new MiniMapLevel[0];
    public MiniMapExit[] exits = new MiniMapExit[0];

    public float smallWidth = 252f;
    public float smallHeight = 176f;
    public float bigWidth = 720f;
    public float bigHeight = 620f;

    Canvas canvas;
    RectTransform smallPanel;
    RectTransform bigPanel;
    RectTransform smallMap;
    RectTransform bigMap;
    Image smallFloorBorder;
    Image smallFloorFill;
    Image smallPlayerDot;
    Image bigPlayerDot;
    Text smallTitle;

    readonly List<Image> smallExitDots = new List<Image>();
    readonly List<Image> bigLevelRects = new List<Image>();
    readonly List<Text> bigLevelLabels = new List<Text>();
    readonly List<Image> bigExitDots = new List<Image>();
    readonly List<Text> bigExitLabels = new List<Text>();

    bool expanded;
    int lastFloor = int.MinValue;
    float smallMapW = 232f;
    float smallMapH = 114f;

    static readonly Color PanelBg = new Color(0.03f, 0.06f, 0.1f, 0.85f);
    static readonly Color FloorBorderColor = new Color(0.5f, 0.68f, 0.88f, 1f);
    static readonly Color FloorFillColor = new Color(0.19f, 0.29f, 0.38f, 0.98f);
    static readonly Color TitleColor = new Color(0.85f, 0.92f, 1f);
    static readonly Color HintColor = new Color(0.7f, 0.8f, 0.9f);
    static readonly Color ExitColor = new Color(0.25f, 0.95f, 0.45f);
    static readonly Color PlayerColor = new Color(1f, 0.85f, 0.2f);

    // 启动时创建单层小地图和多层总览，首次强制同步当前位置。
    void Start()
    {
        if (player == null) player = FindObjectOfType<PlayerController>();
        if (flow == null) flow = FindObjectOfType<GameFlowManager>();
        canvas = UIUtility.CreateCanvas("MiniMapCanvas", 50);
        canvas.transform.SetParent(transform, false);
        BuildSmallPanel();
        BuildBigPanel();
        bigPanel.gameObject.SetActive(false);
        RefreshSmall(true);
        RefreshBig();
    }

    // 用锚点、轴心和偏移共同定义地图元素在父区域内的定位方式。
    RectTransform NewRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
        Vector2 pos, Vector2 size, Color color, bool raycast)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        Image img = go.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = raycast;
        return rt;
    }

    // 为楼层名、图例和操作说明创建统一字体的文字节点。
    Text NewText(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, int fontSize, Color color)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        Text t = go.AddComponent<Text>();
        t.font = UIUtility.ChineseFont;
        t.fontSize = fontSize;
        t.color = color;
        t.alignment = TextAnchor.UpperLeft;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    // 小地图只显示当前楼层，底图、出口点和玩家点独立更新。
    void BuildSmallPanel()
    {
        smallMapW = smallWidth - 20f;
        smallMapH = smallHeight - 62f;

        smallPanel = NewRect("MiniMapSmall", canvas.transform, new Vector2(1f, 0f), new Vector2(1f, 0f),
            new Vector2(1f, 0f), new Vector2(-24f, 24f), new Vector2(smallWidth, smallHeight), PanelBg, true);
        Image bg = smallPanel.GetComponent<Image>();
        Button btn = smallPanel.gameObject.AddComponent<Button>();
        btn.targetGraphic = bg;
        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(0.85f, 0.92f, 1f);
        cb.pressedColor = new Color(0.7f, 0.8f, 1f);
        btn.colors = cb;
        btn.onClick.AddListener(ToggleExpanded);

        smallTitle = NewText("Title", smallPanel, new Vector2(0f, 1f), new Vector2(10f, -8f),
            new Vector2(smallWidth - 20f, 22f), 17, TitleColor);
        smallTitle.text = "小地图（点击展开）";

        NewText("Hint", smallPanel, new Vector2(0f, 0f), new Vector2(10f, 6f),
            new Vector2(smallWidth - 20f, 18f), 13, HintColor).text = "点击展开全站 · M 键切换";

        smallMap = NewRect("MapArea", smallPanel, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f),
            Vector2.zero, Vector2.zero, new Color(0.08f, 0.13f, 0.18f, 0.95f), false);
        smallMap.offsetMin = new Vector2(10f, 26f);
        smallMap.offsetMax = new Vector2(-10f, -34f);
        smallMapW = smallMap.rect.width;
        smallMapH = smallMap.rect.height;
        if (smallMapW < 10f) smallMapW = smallWidth - 20f;
        if (smallMapH < 10f) smallMapH = smallHeight - 60f;

        smallFloorBorder = NewRect("FloorBorder", smallMap, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10f, 10f), FloorBorderColor, false).GetComponent<Image>();
        smallFloorFill = NewRect("FloorFill", smallMap, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(8f, 8f), FloorFillColor, false).GetComponent<Image>();
        smallPlayerDot = NewRect("PlayerDot", smallMap, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(9f, 9f), PlayerColor, false).GetComponent<Image>();
    }

    RectTransform bigZone;
    // 总览为各层保留独立底图和标签，方便对照楼层间的位置。
    void BuildBigPanel()
    {
        bigWidth=1170;bigHeight=828;
        var center=Vector2.one*.5f;
        bigPanel=NewRect("MiniMapBig",canvas.transform,center,center,center,Vector2.zero,new Vector2(bigWidth,bigHeight),new Color(.035f,.105f,.15f,.99f),true);
        var btn=bigPanel.gameObject.AddComponent<Button>();
        btn.transition=Selectable.Transition.None;btn.targetGraphic=bigPanel.GetComponent<Image>();btn.onClick.AddListener(ToggleExpanded);
        NewText("BigTitle",bigPanel,center,new Vector2(-526,377),new Vector2(1040,50),30,Color.white).text="全站楼层    /    "+GameSettings.Stops[GameSettings.StationIndex]+"站";
        NewText("Legend",bigPanel,center,new Vector2(-526,-342),new Vector2(1080,50),21,Color.white).text="黄色  当前位置      青色  换层通道      绿色  开放出口      ×  关闭        示意图非等比例，点击收起";
        bigMap=UIUtility.CreateBox(bigPanel,"BigMap",new Vector2(1050,636),Vector2.zero);
        int n=Mathf.Max(1,levels.Length);
        float rowH=636f/n;
        for(int i=0;i<n;i++){
            float cy=318-rowH*(i+.5f);
            string nm=levels[i].name.Replace("（","\n").Replace("）","");
            var label=NewText("Deck_"+i,bigMap,center,new Vector2(-518,cy+37),new Vector2(260,92),22,Color.white);
            label.text=nm;bigLevelLabels.Add(label);
            float h=rowH-18;
            var rot=NewRect("LevelRect_"+i,bigMap,center,center,center,new Vector2(140,cy),new Vector2(h,750),Color.white,false);
            rot.localEulerAngles=Vector3.back*90;
            var layer=rot.GetComponent<Image>();
            if(flow&&flow.crowd)layer.sprite=Plan(i+1);
            bigLevelRects.Add(layer);
        }
        for(int i=0;exits!=null&&i<exits.Length;i++){
            var e=exits[i];int lv=Mathf.Clamp(e.level,1,n);
            var pt=Project(lv,new Vector3(e.x,0,e.z));
            bool on=GameSettings.IsOpen(i);
            var text=UIUtility.CreateText(bigMap,"Exit"+i,((char)(65+i)).ToString()+(on?"":"×"),20,on?new Color(.34f,1,.62f):new Color(1,.51f,.38f),TextAnchor.MiddleCenter,new Vector2(46,25),pt);
            var line=text.gameObject.AddComponent<Outline>();line.effectColor=Color.black;line.effectDistance=Vector2.one;
            bigExitLabels.Add(text);
        }
        bigZone=NewRect("Restricted",bigMap,center,center,center,Vector2.zero,Vector2.one*15,Color.red,false);
        bigZone.gameObject.SetActive(false);
        bigPlayerDot=NewRect("BigPlayerDot",bigMap,center,center,center,Vector2.zero,Vector2.one*13,PlayerColor,false).GetComponent<Image>();
    }
    // 总览将纵向映射到屏幕横轴，横向取反映射到纵轴，与旋转后的底图一致。
    Vector2 Project(int lv,Vector3 p){
        var r=bigLevelRects[lv-1].rectTransform;
        return r.anchoredPosition+new Vector2(p.z/GetHalfZ(lv)*r.sizeDelta.y*.5f,-p.x/GetHalfX(lv)*r.sizeDelta.x*.5f);
    }
    // 两张地图互斥显示，展开时立即刷新玩家与封控区的位置。
    public void ToggleExpanded()
    {
        expanded = !expanded;
        bigPanel.gameObject.SetActive(expanded);
        smallPanel.gameObject.SetActive(!expanded);
        if (expanded) RefreshBig();
    }

    public bool IsExpanded { get { return expanded; } }

    // 根据玩家的世界高度归层，缺少场景引用时先使用第一层。
    int CurrentFloor
    {
        get
        {
            if (flow != null && player != null) return flow.FloorOf(player.transform.position.y);
            return 1;
        }
    }

    // 取宽高缩放比中的较小值，让完整楼层等比放入地图窗口。
    float SmallScale(int floor)
    {
        float halfX = GetHalfX(floor);
        float halfZ = GetHalfZ(floor);
        return Mathf.Min(smallMapW / (2f * halfX), smallMapH / (2f * halfZ));
    }

    // Rasterize the baked walkable surface once per level, including separate islands.
    readonly Dictionary<int,Sprite> plans=new Dictionary<int,Sprite>();
    // 按楼层缓存由导航网格绘制的底图，减少逐帧生成纹理的开销。
    Sprite Plan(int floor){
        if(plans.TryGetValue(floor,out var cached))return cached;
        int width=164,height=256;
        var texture=new Texture2D(width,height,TextureFormat.RGBA32,false);
        texture.wrapMode=TextureWrapMode.Clamp;
        var pixels=new Color32[width*height];
        for(int i=0;i<pixels.Length;i++)pixels[i]=new Color32(14,32,46,255);
        var mesh=UnityEngine.AI.NavMesh.CalculateTriangulation();
        float hx=GetHalfX(floor),hz=GetHalfZ(floor),y=flow.FloorHeight(floor);
        // 将世界坐标转换到纹理像素空间，用二维叉积求三角形内的相对位置。
        Vector2 project(Vector3 v)=>new Vector2((.5f+v.x/(2*hx))*width,(.5f+v.z/(2*hz))*height);
        float cross(Vector2 u,Vector2 v)=>u.x*v.y-u.y*v.x;
        // 按三角形平均高度筛选楼层，避免将其他层的通道画到当前底图。
        for(int i=0;i<mesh.indices.Length;i+=3){
            var a=mesh.vertices[mesh.indices[i]];var b=mesh.vertices[mesh.indices[i+1]];var c=mesh.vertices[mesh.indices[i+2]];
            if(Mathf.Abs((a.y+b.y+c.y)/3-y)>2.4f)continue;
            Vector2 o=project(a),u=project(b)-o,v=project(c)-o;
            var left=Vector2.Min(o,Vector2.Min(o+u,o+v));
            var right=Vector2.Max(o,Vector2.Max(o+u,o+v));
            float denom=cross(u,v);if(Mathf.Abs(denom)<.001f)continue;
            bool stair=Mathf.Max(Mathf.Abs(a.y-b.y),Mathf.Abs(a.y-c.y))>.16f;
            if(!stair&&Mathf.Abs(a.y-y)>.33f)continue;
            // 仅遍历三角形包围盒内的像素中心，用重心坐标判定覆盖范围。
            for(int row=Mathf.Max(0,(int)left.y);row<=Mathf.Min(height-1,(int)right.y);row++)
            for(int col=Mathf.Max(0,(int)left.x);col<=Mathf.Min(width-1,(int)right.x);col++){
                Vector2 q=new Vector2(col+.5f,row+.5f)-o;
                float m=cross(q,v)/denom,n=cross(u,q)/denom;
                if(m>=0&&n>=0&&m+n<=1)pixels[row*width+col]=stair?new Color32(82,226,213,255):new Color32(81,121,151,255);
            }
        }
        // Arrow orientation and location come from the same rows as the one-way links.
        // 在可行走区域上叠加本层闸机的通行方向，方向与导航连接一致。
        foreach(var gate in FindObjectsOfType<FareGateRow>()){
            if(Mathf.Abs(gate.transform.position.y-y)>.1f)continue;
            for(int lane=-gate.halfCount;lane<=gate.halfCount;lane++){
                var uv=project(gate.Center(lane));
                int x=Mathf.RoundToInt(uv.x),z=Mathf.RoundToInt(uv.y),dir=(int)gate.Direction(lane);
                var color=!gate.Released&&FareGateRow.Entry(lane)?new Color32(112,211,255,255):new Color32(255,226,141,255);
                for(int j=-2;j<=2;j++)pixels[(z+j)*width+x]=color;
                pixels[(z+dir)*width+x-1]=pixels[(z+dir)*width+x+1]=color;
            }
        }
        texture.SetPixels32(pixels);texture.Apply(false,true);
        var sprite=Sprite.Create(texture,new Rect(0,0,width,height),Vector2.one*.5f,100,0,SpriteMeshType.FullRect);
        plans.Add(floor,sprite);return sprite;
    }
    // 放行改变了站厅闸机方向，只重建受影响的第二层缓存并释放旧底图。
    public void RefreshAfterRelease(){
        if(!flow||!plans.TryGetValue(2,out var old))return;
        plans.Remove(2);
        if(bigLevelRects.Count>=2)bigLevelRects[1].sprite=Plan(2);
        if(smallFloorFill)RefreshSmall(true);
        if(old){Destroy(old.texture);Destroy(old);}
    }
    // 运行时生成的精灵与纹理都需随地图销毁。
    void OnDestroy(){foreach(var e in plans.Values)if(e){Destroy(e.texture);Destroy(e);}}
    RectTransform zoneMark,heading;
    // 换层时更新底图大小、当前楼层标题和可用出口，平时只移动动态标记。
    void RefreshSmall(bool force)
    {
        int floor = CurrentFloor;
        if (!force && floor == lastFloor) return;
        lastFloor = floor;

        float halfX = GetHalfX(floor);
        float halfZ = GetHalfZ(floor);
        float scale = SmallScale(floor);
        float w = Mathf.Max(24f, 2f * halfX * scale);
        float h = Mathf.Max(18f, 2f * halfZ * scale);
        if (smallFloorBorder != null) smallFloorBorder.rectTransform.sizeDelta = new Vector2(w + 4f, h + 4f);
        if (smallFloorFill != null){
            smallFloorFill.rectTransform.sizeDelta = new Vector2(w, h);
            if(flow&&flow.crowd){smallFloorFill.sprite=Plan(floor);smallFloorFill.color=Color.white;}
        }

        int used = 0;
        // 仅保留当前层的开放出口，复用后多出的标点暂时隐藏。
        if (exits != null)
        {
            for (int i = 0; i < exits.Length; i++)
            {
                if (exits[i].level != floor||!GameSettings.IsOpen(i)) continue;
                Image dot = GetSmallDot(used++);
                dot.gameObject.SetActive(true);
                dot.rectTransform.sizeDelta = new Vector2(9f, 9f);
                dot.rectTransform.anchoredPosition = new Vector2(exits[i].x * scale, exits[i].z * scale);
            }
        }
        for (int i = used; i < smallExitDots.Count; i++) smallExitDots[i].gameObject.SetActive(false);

        if (levels != null && floor >= 1 && floor <= levels.Length) smallTitle.text = levels[floor - 1].name;
        else smallTitle.text = "小地图";
    }

    // 出口标记按需创建，后续楼层切换优先复用已有对象。
    Image GetSmallDot(int i)
    {
        while (smallExitDots.Count <= i)
        {
            RectTransform r = NewRect("SmallExit_" + smallExitDots.Count, smallMap,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(9f, 9f), ExitColor, false);
            smallExitDots.Add(r.GetComponent<Image>());
        }
        return smallExitDots[i];
    }

    // 为横向投影提供非零的楼层半宽，防止无效尺寸导致除零。
    float GetHalfX(int floor)
    {
        if (levels != null && floor >= 1 && floor <= levels.Length) return Mathf.Max(1f, levels[floor - 1].halfX);
        return 11f;
    }

    // 纵向半长与横向半宽分别读取，支持不同长宽比例的站厅。
    float GetHalfZ(int floor)
    {
        if (levels != null && floor >= 1 && floor <= levels.Length) return Mathf.Max(1f, levels[floor - 1].halfZ);
        return 46f;
    }

    // 总览中高亮玩家所在层，并将玩家与封控区投影到各自楼层。
    void RefreshBig()
    {
        int floor = CurrentFloor;
        for (int i = 0; i < bigLevelRects.Count; i++)
        {
            bool active = (i == floor - 1);
            bigLevelRects[i].color = active
                ? Color.white
                : new Color(.66f,.73f,.82f,.9f);
        }
        for (int i = 0; i < bigLevelLabels.Count; i++)
        {
            bigLevelLabels[i].color = (i == floor - 1) ? new Color(0.6f, 0.9f, 1f) : new Color(0.8f, 0.86f, 0.92f);
        }

        if (bigPlayerDot == null || bigLevelRects.Count == 0) return;
        int idx = Mathf.Clamp(floor - 1, 0, bigLevelRects.Count - 1);
        if(player)bigPlayerDot.rectTransform.anchoredPosition=Project(idx+1,player.transform.position);
        var env=flow?flow.GetComponent<StationEnvironment>():null;
        bigZone.gameObject.SetActive(env&&env.Restricted);
        if(env&&env.Restricted){
            bigZone.anchoredPosition=Project(env.ZoneLevel,env.Zone);
            bigZone.GetComponent<Image>().color=env.Tint;
        }
    }

    // 观察模式切换时同步启停独立画布，保留底图缓存。
    void OnDisable(){if(canvas)canvas.enabled=false;}
    // 退出观察视角时重新启用已有地图画布。
    void OnEnable(){if(canvas)canvas.enabled=true;}
    // 等玩家本帧移动完成后更新位置、朝向和封控标记。
    void LateUpdate()
    {
        if(MetroControl.Blocked)return;
        if (Input.GetKeyDown(KeyCode.M)) ToggleExpanded();
        if (player == null) return;

        int floor = CurrentFloor;
        if (floor != lastFloor) RefreshSmall(false);

        if (smallPlayerDot != null)
        {
            float scale = SmallScale(floor);
            Vector3 p = player.transform.position;
            float hx = 0.5f * (smallFloorFill != null ? smallFloorFill.rectTransform.sizeDelta.x : 0f);
            float hz = 0.5f * (smallFloorFill != null ? smallFloorFill.rectTransform.sizeDelta.y : 0f);
            smallPlayerDot.rectTransform.anchoredPosition = new Vector2(
                Mathf.Clamp(p.x * scale, -hx, hx),
                Mathf.Clamp(p.z * scale, -hz, hz));
        }

        // 朝向和封控标记只需创建一次，之后跟随玩家所在层刷新。
        if(flow&&flow.crowd&&smallPlayerDot){
            if(!zoneMark){
                zoneMark=UIUtility.CreateBoxImage(smallMap,"Zone",Vector2.one*10,Vector2.zero,Color.red).rectTransform;
                zoneMark.GetComponent<Image>().raycastTarget=false;
                heading=UIUtility.CreateBoxImage(smallMap,"Direction",new Vector2(3,9),Vector2.zero,Color.white).rectTransform;
                heading.GetComponent<Image>().raycastTarget=false;
            }
            var e=flow.GetComponent<StationEnvironment>();
            bool visible=e&&e.Restricted&&e.ZoneLevel==floor;
            zoneMark.gameObject.SetActive(visible);
            if(visible){zoneMark.anchoredPosition=new Vector2(e.Zone.x,e.Zone.z)*SmallScale(floor);zoneMark.GetComponent<Image>().color=e.Tint;}
            var dir=player.transform.forward;
            heading.anchoredPosition=smallPlayerDot.rectTransform.anchoredPosition+new Vector2(dir.x,dir.z)*8;
            heading.localEulerAngles=Vector3.back*player.transform.eulerAngles.y;
        }
        if (expanded) RefreshBig();
    }
}


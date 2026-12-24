using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using UnityEditor.Build.Reporting;
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Object = UnityEngine.Object;

// 编辑器内饰生成器以已建场景为定位基准，单独生成可见饰面、模型和标牌。
// Rebuild visual finishes directly from the actual level, platform and fixture transforms.
// Existing collision bodies, off-mesh links, baked navigation and player markers stay in place.
public static class StationInteriors
{
    const string Folder="Assets/EvacuationSim/Interiors/";
    const string Output=Folder+"Generated/";
    const string Root="StationInteriors_21";
    const string Log="Logs/Interiors230.txt";
    const string Pics="Docs/应急换层_2.3.0/画面/";
    const string Ink="19232B", Metal="8698A4", Tile="F0F0EE", Snow="FAFAF5", Gold="FFCD3B", Steel="BDCAD0", Dark="303940", Jade="52ECB5";
    static int station;
    static string code,accent,title,en;
    static MiniMapUI map;
    static Transform root;
    static Mesh cube;
    static readonly List<FacilitySigns.SignDef> text=new List<FacilitySigns.SignDef>();
    static readonly Dictionary<string,Material> cache=new Dictionary<string,Material>();
    static readonly Dictionary<string,Color> palette=new Dictionary<string,Color>();
    static readonly List<CombineInstance> solids=new List<CombineInstance>();
    static readonly List<Color32> tones=new List<Color32>();
    static int serial;
    static Quaternion facing=Quaternion.identity;
    static Vector3 offset;
    // 布置坐标使用米，按水平位置、高度和纵深的顺序构造位置向量。
    static Vector3 V(float x,float y,float z){return new Vector3(x,y,z);}
    // 按十六进制色值缓存解析结果，遇到无效颜色时抛出对应的输入值。
    static Color C(string h){
        if(!palette.TryGetValue(h,out Color c)){if(!ColorUtility.TryParseHtmlString("#"+h,out c))throw new Exception(h);palette.Add(h,c);}return c;
    }
    // 将各站的构建进度和异常追加到同一检查日志。
    static void Note(string line){File.AppendAllText(Log,line+"\n");}
    // 按材质标识复用资源，透明度决定使用玻璃或实体着色器。
    static Material Mat(string id,string h,int kind=0,float glow=0,float alpha=1){
        if(cache.TryGetValue(id,out var old))return old;
        string path=Output+id+".mat";
        var shader=Shader.Find(alpha<1?"Hangzhou/StationGlass":"Hangzhou/StationSurface");
        if(!shader||ShaderUtil.ShaderHasError(shader))throw new Exception("Check shader "+id);
        var m=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!m){m=new Material(shader);AssetDatabase.CreateAsset(m,path);}
        m.shader=shader;
        var c=C(h);c.a=alpha;
        m.SetColor("_Tint",c);
        if(alpha==1){m.SetFloat("_Kind",kind);m.SetFloat("_Glow",glow);}
        // 类型 5 使用当前站点的平面图作为贴图，其他类型由材质参数控制外观。
        if(kind==5)m.SetTexture("_MainTex",AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/EvacuationSim/Resources/Metro/Plan"+station+".png"));
        EditorUtility.SetDirty(m);cache.Add(id,m);return m;
    }
    // 改变共享材质或隐藏渲染器时保留原有层级与碰撞体。
    static void Paint(Transform t,Material m){var r=t.GetComponent<MeshRenderer>();if(r)r.sharedMaterial=m;}
    // 只关闭原模型的渲染器，保留其碰撞与定位信息。
    static void Hide(Transform t){foreach(var r in t.GetComponentsInChildren<MeshRenderer>(true))r.enabled=false;}
    // 将本次生成的可见构件集中到内饰根节点，便于下次整体重建。
    static Transform Part(string name){
        var t=new GameObject(name).transform;t.SetParent(root,false);return t;
    }
    // 为独立表面绑定网格与共享材质，避免加入额外碰撞。
    static void Surface(string name,Mesh m,Material mat,Vector3 pos,Vector3 scale,Quaternion rot){
        var t=Part(name);t.position=pos;t.localScale=scale;t.rotation=rot;
        t.gameObject.AddComponent<MeshFilter>().sharedMesh=m;
        var r=t.gameObject.AddComponent<MeshRenderer>();r.sharedMaterial=mat;
        r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;
    }
    // 把积累的规则构件合并为一个网格批次，按站点与序号复用已有资源。
    static void Finish(string name){
        if(solids.Count==0)return;
        string id=code+"_"+serial.ToString("D2")+"_"+name;
        string path=Output+id+".asset";
        var saved=AssetDatabase.LoadAssetAtPath<Mesh>(path);
        bool isNew=!saved;
        if(isNew)saved=new Mesh{name=id};
        else saved.Clear(false);
        // 合并后顶点数可能超过 16 位索引范围，使用 32 位索引并保留逐顶点配色。
        saved.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
        saved.CombineMeshes(solids.ToArray(),true,true);
        saved.SetColors(tones);
        saved.RecalculateBounds();
        if(isNew)AssetDatabase.CreateAsset(saved,path);
        else EditorUtility.SetDirty(saved);
        Surface(name,saved,Mat("Finishes","FFFFFF",4),Vector3.zero,Vector3.one,Quaternion.identity);
        solids.Clear();tones.Clear();serial++;
    }
    // 小型装饰使用同一立方体网格，顶点颜色的透明通道携带发光权重。
    static void Box(string h,float x,float y,float z,float w,float tall,float depth,float glow=0,float pitch=0,float yaw=0,float roll=0){
        if(w<=.0001f||tall<=.0001f||depth<=.0001f)return;
        var c=C(h).linear;c.a=glow;
        solids.Add(new CombineInstance{mesh=cube,transform=Matrix4x4.TRS(offset+facing*V(x,y,z),facing*Quaternion.Euler(pitch,yaw,roll),V(w,tall,depth))});
        Color32 cc=c;for(int j=0;j<cube.vertexCount;j++)tones.Add(cc);
    }
    // 标牌的坐标和水平朝向随当前构件基准一起变换。
    static void Label(string s,float x,float y,float z,float yaw,float height,string h=Snow){
        text.Add(new FacilitySigns.SignDef{text=s,position=offset+facing*V(x,y,z),yaw=yaw+facing.eulerAngles.y,
            color=C(h),textWorldHeight=height,canvasWidth=1750,canvasHeight=150});
    }
    // 切换到某个梯组的局部基准，无参数时回到世界坐标系。
    static void Origin(Transform t=null){
        offset=t?t.position:Vector3.zero;facing=t?t.rotation:Quaternion.identity;
    }
    // 材质名称与色值按下标配对，用于导入模型的材质槽映射。
    static readonly string[] finishes={"Basalt","Enamel","Gasket","Silver","Glass","Amber","Mint","Signal","Lamp","Pewter","Display","Trim","Rubber","Blue","Ground"};
    static readonly string[] tints={"222B32","F6F4EC","101A21","B9C4CA","77B7CC","FFBD28","25E9A2","FF4B38","FFFCF0","667782","103747","327C81","344046","37B4DB","4D555A"};
    // 保留模型的多材质槽，根据 FBX 的 HZ_ 前缀匹配项目内统一的饰面。
    static Transform Model(string key,Vector3 point,float yaw=0){
        var proto=AssetDatabase.LoadAssetAtPath<GameObject>(Folder+key+".fbx");
        if(!proto)throw new Exception(key);
        var ob=Object.Instantiate(proto,root,false);
        ob.name=key;ob.transform.position=point;ob.transform.Rotate(0,yaw,0,Space.World);
        foreach(var r in ob.GetComponentsInChildren<MeshRenderer>()){
            Material[] m=r.sharedMaterials;
            for(int i=0;i<m.Length;i++){
                string src=m[i].name;
                // 无法识别的材质直接报告名称，便于发现模型导出时的命名变化。
                int k=Array.FindIndex(finishes,x=>src.StartsWith("HZ_"+x,StringComparison.Ordinal));
                if(k<0)throw new Exception("FBX material "+src);
                m[i]=k==4?(key=="CustomerDesk"?Mat("Glazing","83AEB6",0,0,.19f):Mat("Laminated","4686A3",0,0,.49f)):Mat("Imported"+k,tints[k],k==3||k==9?10:0,k>=5&&k<=8?1:0);
            }
            r.sharedMaterials=m;
        }
        return ob.transform;
    }
    // 根据图片宽高比缩放展示面，避免站内平面图被强制拉伸。
    static void MapArt(Vector3 center,int front,int scale){
        var tex=AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/EvacuationSim/Resources/Metro/Plan"+station+".png");
        float w=scale==1?1.413f:3.65f,h=scale==1?1.145f:1.67f;
        float a=(float)tex.width/tex.height;
        if(w/h>a)w=h*a;else h=w/a;
        Surface("StationPlan",Resources.GetBuiltinResource<Mesh>("Quad.fbx"),Mat("Plan_"+station,"FFFFFF",5),center,V(w,h,1),Quaternion.Euler(0,front,0));
    }
    // 按已有结构的节点名称更新饰面，并隐藏将由精细模型替代的旧外观。
    static void Cladding(Transform[] all){
        foreach(var t in all){
            string n=t.name;
            if(n.StartsWith("FloorSlice_"))Paint(t,Mat("Terrazzo","D4D1CE",1));
            if(n.StartsWith("Plaza_"))Paint(t,Mat("Paving","C9CFCD",6));
            if(n.StartsWith("Wall_")||n.StartsWith("RoomBack")||n.StartsWith("RoomSide")||n.StartsWith("Shaft_"))Paint(t,Mat("Ceramic","EBE8E0",2));
            if(n.StartsWith("StoneColumn_")){
                Paint(t,Mat("Column","F4F2EC",2));Vector3 p=t.position;float y=p.y-t.localScale.y*.5f;
                Box(Ink,p.x,y+.086f,p.z,.527f,.172f,.527f);
                Box(accent,p.x,y+3.71f,p.z,.529f,.22f,.529f,.17f);
            }
            if(n=="StairStep"||n.StartsWith("StairTopLanding")||n.StartsWith("StairBottomLanding"))
                Paint(t,Mat("StairGranite","DDDCD6",6));
            if(n=="WellGuard")Paint(t,Mat("ClearRail","7E9CAA",0,0,.17f));
            if(n=="GuardCap"&&t.parent.Find("StairBottomLanding")&&t.localPosition.y<t.parent.Find("StairBottomLanding").localPosition.y+2.4f)Hide(t);
            if(n=="SlopedRail"||n=="ApronGuard"||n=="EscalatorComb")Hide(t);
            if(n=="FrontPost"||n=="GuardCap"||n=="FlatRail") Paint(t,Mat("Balustrade","93A3AC",10));
            if(n.StartsWith("ScreenDoor_"))Paint(t,Mat("PlatformGlass","203342",0,0,.53f));
            if(n.StartsWith("ScreenPost_")||n.StartsWith("ScreenTop_")||n.StartsWith("ScreenRail_"))Hide(t);
            if(n.StartsWith("Tactile_"))Paint(t,Mat("Tactile","666969",8));
            if(n.StartsWith("DirBoard_")||n.StartsWith("IslandBoard")){
                Hide(t);if(t.GetComponent<FacilitySigns>())t.GetComponent<FacilitySigns>().enabled=false;
            }
            if(n.StartsWith("FitOut_")&&n!="FitOut_1"){
                foreach(Transform k in t){if(k.name=="MetroSeat")continue;Hide(k);}
                foreach(var f in t.GetComponentsInChildren<FacilitySigns>())f.enabled=false;
            }
            if(n.StartsWith("FacilitySigns_")){
                var f=t.GetComponent<FacilitySigns>();if(f)f.signs=f.signs.Where(x=>x.text.Contains("EXIT")).ToArray();
            }
            if(n=="Floor"&&t.parent&&t.parent.name.StartsWith("Exit_"))Paint(t,Mat("Threshold","878F90",6));
            if(n=="GateSign"||n=="Sign"&&t.parent&&t.parent.name.StartsWith("Exit_"))Paint(t,Mat("Guidance","142626"));
            if(n=="Pillar_L"||n=="Pillar_R")Paint(t,Mat("EntrancePost","35434A",10));
            // 用入口最高顶点判断雨棚朝向，必要时旋转半圈以适配车站两端。
            if(n=="Pavilion"){
                Hide(t);
                var t2=Model("GlassEntrance",t.position);
                var mf=t2.GetComponentInChildren<MeshFilter>();
                var high=mf.sharedMesh.vertices.Select(q=>mf.transform.TransformPoint(q)).OrderByDescending(q=>q.y).First();
                if((high.z-t.position.z)*t.position.z<0)t2.Rotate(0,180,0,Space.World);
            }
            if(n=="EscalatorStep"){
                t.localRotation=Quaternion.identity;t.localScale=V(1.10f,.289f,.562f);
                Paint(t,Mat("MovingRisers","606871",7));
            }
        }
        Finish("Columns");
    }

    // 读取实际梯组的位置和朝向，让栏板、扶手与踏步边线随梯组转动。
    static void Flights(Transform bank){
        Origin(bank);
        Vector3 low=bank.Find("StairBottomLanding").localPosition,high=bank.Find("StairTopLanding").localPosition;
        float z0=low.z+.6f,z1=high.z-.55f,y0=low.y-.03f,y1=high.y+.05f,run=z1-z0,rise=y1-y0;
        float slope=-Mathf.Atan2(rise,run)*Mathf.Rad2Deg,len=Mathf.Sqrt(run*run+rise*rise);
        float z=(z0+z1)*.5f,y=(y0+y1)*.5f;
        foreach(Transform step in bank)if(step.name=="StairStep"){
            Vector3 p=step.localPosition;
            float top=p.y+step.localScale.y*.5f;
            Box("32383C",0,top+.003f,p.z-.158f,2.56f,.008f,.069f);
            Box(Steel,0,top-.019f,p.z-.201f,2.58f,.032f,.005f);
        }
        foreach(float sign in new[]{-1f,1f}){
            float ax=sign*3.45f;
            // 连续底板承托可动梯级，两侧沿坡面布置玻璃裙板和扶手。
            // Treads have a continuous backing, glass skirts and a rubber handrail.
            Box(Dark,ax,y-.20f,z,1.18f,.29f,len,0,slope);
            Box(Metal,ax,y0+.067f,z0-.46f,1.15f,.025f,.89f);
            Box(Gold,ax,y0+.084f,z0-.153f,1.10f,.015f,.057f,.58f);
            Box(Gold,ax,y1+.015f,z1+.27f,1.10f,.015f,.057f,.58f);
            foreach(float side in new[]{-1f,1f}){
                float x=ax+.635f*side;
                Box("59686F",x,y-.006f,z,.16f,.52f,len,0,slope);
                Box("A1B7C0",x,y+.214f,z,.185f,.098f,len,0,slope);
                Box(Ink,x,y+1.021f,z,.157f,.096f,len+.15f,0,slope);
                Box("607881",x,y+.93f,z,.081f,.083f,len+.05f,0,slope);
                Surface("InclinedGlass",cube,Mat("Incline","678C9D",0,0,.42f),offset+facing*V(x,y+.57f,z),V(.045f,.69f,len),facing*Quaternion.Euler(slope,0,0));
                for(int j=0;j<20;j++) Box(Gold,x,y0+rise*(j+.5f)/20+.192f,z0+run*(j+.5f)/20,.194f,.081f,.068f,.85f);
                for(int k=0;k<=1;k++){
                    float zy=k==0?z0:z1,cy=k==0?y0:y1,sg=k==0?-1:1;
                    Box(Metal,x,cy+.475f,zy+sg*.185f,.143f,.812f,.401f);
                    for(int j=0;j<14;j++){
                        float a=(j+.5f)*Mathf.PI/14;
                        Box(Ink,x,cy+.56f+.447f*Mathf.Cos(a),zy+sg*(.08f+.447f*Mathf.Sin(a)),.164f,.102f,.123f,0,sg*Mathf.Rad2Deg*a);
                        Box(Metal,x,cy+.56f+.198f*Mathf.Cos(a),zy+sg*(.08f+.198f*Mathf.Sin(a)),.127f,.403f,.11f,0,sg*Mathf.Rad2Deg*a);
                    }
                }
            }
            // 在固定楼梯与扶梯的间隙布置中间扶手和设备封板。
            // Central stair rail and the enclosed machinery chase between stair and escalator.
            float rx=1.36f*sign;
            Box(Steel,rx,y+1.03f,z,.068f,.068f,len+.32f,0,slope);
            Box(Metal,rx,y+.65f,z,.041f,.046f,len,0,slope);
            for(int k=0;k<8;k++){
                float t=k/7f;Box(Steel,rx,y0+rise*t+.52f,z0+run*t,.057f,1.05f,.057f);
            }
            Box(Metal,rx,y0+1.046f,z0-.315f,.068f,.068f,.66f);
            Box(Metal,rx,y0+.55f,z0-.611f,.062f,.96f,.062f);
            Box("CAD0D1",sign*2.074f,y+.39f,z,1.339f,.18f,len-.06f,0,slope);
            Box("54616A",sign*2.074f,y0+.319f,z0-.059f,1.377f,.64f,.14f);
            for(int k=0;k<9;k++)Box(Ink,sign*2.074f,y0+.192f+.028f*k,z0-.135f,1.19f,.013f,.017f);
            for(int k=0;k<14;k++){
                float h=rise*(k+1)/14+.12f;
                Box("839099",sign*4.133f,y0+h*.5f,z0+run*(k+.5f)/14,.12f,h,run/14+.002f);
            }
            // These pilasters lie within the existing service bay, not on the walking surface.
            float px=sign*2.092f;
            string face=station==0?"F3F3F1":station==1?"EDEEE9":"BC302E";
            float h1=rise-.62f;
            Box(face,px,y0+h1-.107f,z0-.20f,.69f,.164f,1.20f);
            Box(face,px,y0+h1*.5f,z0+.37f,.693f,h1,.705f);
            Box(Ink,px,y0+.108f,z0+.37f,.703f,.216f,.72f);
            Box(accent,px,y0+h1-.132f,z0+.37f,.71f,.246f,.722f,.25f);
            for(int k=1;k<4;k++) Box(Metal,px,y0+k*.87f,z0+.37f,.698f,.012f,.71f);
            Box(Ink,px,y0+1.612f,z0+.01f,.575f,.92f,.028f);
            Box(Snow,px,y0+1.612f,z0-.008f,.53f,.885f,.012f,.77f);
            Box(accent,px,y0+1.457f,z0-.02f,.515f,.072f,.012f,.44f);
            Label("固定楼梯",px,y0+1.699f,z0-.027f,0,.099f,Ink);
            Label(sign<0?"→   STAIRS":"STAIRS   ←",px,y0+1.332f,z0-.03f,0,.069f,Ink);
        }
        Box("455158",0,y0+1.06f,z1+.025f,8.32f,2.12f,.109f);
        // 梯底吊牌朝向进入通道的一侧，位置跟随当前梯组基准。
        // The sign on the underside faces the approaching passengers.
        if(bank.name.StartsWith("StairBank")){
            Box(Ink,0,y0+2.885f,z0-.91f,3.125f,.505f,.114f);
            Box(Jade,0,y0+2.651f,z0-.973f,3.021f,.024f,.013f,1);
            for(int d=-1;d<=1;d+=2)Box(Metal,1.15f*d,y0+3.32f,z0-.91f,.035f,.395f,.04f);
            Label("↑    站厅     /     出口    EXIT",0,y0+2.884f,z0-.978f,0,.186f,Jade);
        }
        // 恢复世界坐标，防止后续楼层继承当前楼梯的朝向。
        Origin();
    }

    // 从上一层实际楼板切片推算吊顶覆盖范围，避免封住上下层的楼梯洞口。
    static void Ceiling(Transform[] all,MiniMapLevel level,int floor,bool platform){
        float y=level.y;
        float deck=map.levels[floor-1].y;
        bool deep=station==2&&floor>=3;
        float baseY=deck-(deep?1.59f:.72f);
        float width=level.halfX;
        string panel=deep?"434B52":"EBEBE8",beam=deep?"242B32":"CDD3D3";
        // A lower ceiling must inherit every opening from the slab above.
        foreach(var t in all.Where(t=>t.name.StartsWith("FloorSlice_")&&Mathf.Abs(t.position.y-deck+.25f)<.07f)){
            float x0=Mathf.Max(-width+.19f,t.position.x-t.localScale.x*.5f);
            float x1=Mathf.Min(width-.19f,t.position.x+t.localScale.x*.5f);
            float z0=Mathf.Max(-level.halfZ+.2f,t.position.z-t.localScale.z*.5f);
            float z1=Mathf.Min(level.halfZ-.2f,t.position.z+t.localScale.z*.5f);
            if(x1-x0<.05f||z1-z0<.05f)continue;
            float w=x1-x0,x=(x0+x1)*.5f,z=(z0+z1)*.5f;
            Box(deep?"1F252A":"798489",x,baseY+.066f,z,w,.08f,z1-z0);
            // 在单块有效区域内布置格栅，灯条按统一间距排列并在边界处截短。
            for(int j=Mathf.CeilToInt((z0+.055f)/.236f);j*.236f<z1-.053f;j++)
                Box(panel,x,baseY-.017f,j*.236f,w,.109f,.109f,.34f);
            for(float k=Mathf.Ceil((z0+.19f)/6)*6;k<z1-.20f;k+=6){
                Box(platform?beam:station==1?"C98A4F":beam,x,baseY-.078f,k,w,.062f,.359f);
                for(float col=-40;col<=40;col+=4){
                    float a=Mathf.Max(col-1.52f,x0+.08f),b=Mathf.Min(col+1.52f,x1-.08f);
                    if(b-a>.2f)Box("FFFFFF",(a+b)/2,baseY-.113f,k,b-a,.035f,.224f,1);
                }
            }
            for(float lane=Mathf.Ceil((x0+.16f-2)/4)*4+2;lane<x1-.159f;lane+=4){
                Box(deep?"151A1F":Snow,lane,baseY-.102f,z,.296f,.085f,z1-z0);
                Box("FFFEF6",lane,baseY-.149f,z,.137f,.034f,z1-z0-.02f,1);
                if(deep)Box("EF423C",lane+.14f,baseY-.146f,z,.065f,.035f,z1-z0-.02f,.9f);
            }
        }
        Finish("Baffles_L"+(floor+1));
    }

    // 以站台中心和半宽为基准，对称布置两侧门框、安全标线和乘车标识。
    static void Platform(float cx,float span,float y,int level){
        bool deep=station==2&&level>=3;
        float cap=deep?3.18f:3.62f;
        for(int s=-1;s<=1;s+=2){
            float edge=cx+s*span;
            float yaw=s*90;
            string line=station!=2?"3":level==4?"19":s<0?"3":"1";
            string stripe=line=="1"?"D83541":line=="19"?"279AA7":"E8AF2A";
            string dest=station==0?(s<0?"石马":"星桥"):station==1?(s<0?(cx<0?"吴山前村":"石马"):"星桥"):level==4?(s<0?"火车西站":"永盛路"):level==3?(s<0?"星桥":"萧山国际机场"):(s<0?"吴山前村 / 石马":"湘湖");
            Box("F6F6F2",edge-s*.089f,y+(cap+2.53f)*.5f,0,.171f,cap-2.53f,91.63f,.52f);
            Box(stripe,edge-s*.186f,y+2.582f,0,.035f,.099f,91.60f,.55f);
            Box(Ink,edge-s*.103f,y+2.466f,0,.161f,.095f,91.67f);
            Box("FFFFFF",edge-s*.187f,y+cap-.069f,0,.067f,.068f,91.64f,1);
            Box(Ink,edge-s*.072f,y+.132f,0,.137f,.246f,91.62f);
            Box("FAD044",edge-s*.272f,y+.012f,0,.079f,.017f,91.51f,.5f);
            // 每个门位按重复间隔布置细部，并在指定位置添加候车引导。
            for(int j=-11;j<=11;j++){
                float z=j*4;
                Box(Ink,edge-s*.076f,y+1.298f,z,.079f,2.386f,.055f);
                foreach(int side in new[]{-1,1}){
                    Box("303C43",edge-s*.076f,y+1.297f,z+1.064f*side,.083f,2.386f,.092f);
                    Box("344049",edge-s*.076f,y+1.295f,z+1.97f*side,.075f,2.36f,.046f);
                    Box("BA3330",edge-s*.11f,y+1.212f,z+.52f*side,.031f,.103f,1.014f,.56f);
                    Box("EEC02D",edge-s*.11f,y+1.213f,z+1.51f*side,.031f,.115f,.832f,.65f);
                    Box("CBD9DC",edge-s*.117f,y+2.295f,z+.524f*side,.023f,.013f,.971f);
                    for(int a=0;a<4;a++)Box(Ink,edge-s*.13f,y+1.213f,z+side*(1.303f+.088f*a),.014f,.11f,.025f,0,25f);
                    if(j%2==0&&Mathf.Abs(j)<=10){
                        float zx=z+side*1.17f;
                        Box("EFECE0",edge-s*.58f,y+.013f,zx,.38f,.009f,.08f,.5f);
                        for(int a=-1;a<=1;a+=2)Box("EFECE0",edge-s*.451f,y+.015f,zx+a*.068f,.186f,.009f,.063f,.5f,0,a*s*42);
                    }
                }
                if(j%2==0){
                    Label(title+"站",edge-s*.184f,y+2.898f,z,yaw,.225f,Ink);
                    Label(line+" 号线    ·    往 "+dest+" 方向",edge-s*.186f,y+2.883f,z+2.72f*s,yaw,.103f,Dark);
                    Box(Ink,edge-s*.207f,y+2.528f,z,.06f,.049f,.308f);
                    Box("FEC531",edge-s*.244f,y+2.53f,z,.022f,.025f,.201f,1);
                }
            }
            // 将乘车方向牌和屏幕放在梯段竖向投影之外，保留通行净高。
            // Screens and directional boards are outside the vertical footprint of all flights.
            foreach(float z in new[]{-29.36f,32.9f}){
                float dx=cx+s*(span-1.533f),cy=y+(deep?2.658f:2.76f);
                float top=y+cap;
                Box(Ink,dx,cy,z,1.12f,.665f,.105f);
                for(int a=-1;a<=1;a+=2){
                    Box(Metal,dx+a*.266f,(top+cy+.33f)/2,z,.029f,top-cy-.307f,.029f);
                    Box("0D4350",dx,cy,z+.057f*a,1.039f,.579f,.014f,.66f);
                    Box(stripe,dx,cy-.134f,z+.068f*a,1.038f,.031f,.014f,.78f);
                    Label("请先下后上",dx,cy+.042f,z+.080f*a,a==1?180:0,.128f);
                    Label("MIND  THE  GAP",dx,cy-.221f,z+.08f*a,a==1?180:0,.073f);
                }
            }
            foreach(float z in new[]{-23.14f,23.14f}){
                float dx=cx+s*(span-1.932f),cy=y+(deep?2.716f:2.922f);
                Box(Ink,dx,cy,z,3.162f,.502f,.13f);
                Box(stripe,dx,cy-.233f,z,3.174f,.044f,.142f,.8f);
                for(int a=-1;a<=1;a+=2){
                    Box(Metal,dx+a*1.095f,(cy+.251f+y+cap)/2,z,.031f,y+cap-cy-.23f,.033f);
                    Label(line+" 号线     往 "+dest+" 方向",dx,cy+.019f,z-a*.079f,a==1?0:180,.193f);
                }
            }
        }
        Finish("Platform_L"+(level+1));
    }
    // 根据每层直梯入口位置布置层门、呼叫面板和触觉提示带。
    // Stainless landing doors, tactile threshold and a flush call panel, facing the rear concourse.
    static void Landing(Transform t){
        var p=t.position;
        float x=p.x,y=p.y-2.84f,z=p.z-.946f;
        // 从实际高度和车站编号推算门楣楼层名，同样的标高可对应不同地下层号。
        string id=y>4?"1F":y>-.5f?(station==1?"B2":"B1"):y>-6?(station==1?"B3":"B2"):y>-11?"B3":"B5";
        Paint(t,Mat("LiftHeader","182632"));
        Box(accent,x,y+3.135f,z+.948f,3.6f,.048f,.11f,.48f);
        Box("CFDEE3",x,y+2.518f,z+.958f,3.6f,.079f,.132f);
        Box(Snow,x,y+2.482f,z+1.015f,2.21f,.024f,.051f,1);
        Label("无障碍电梯     LIFT",x+.19f,y+2.842f,z+1.007f,180,.201f);
        Label(id,x-1.29f,y+2.842f,z+1.008f,180,.238f,"FFE297");
        Box(Metal,x-.897f,y+2.84f,z+1,.021f,.295f,.009f);
        Box("687780",x,y+2.432f,z-.16f,2.999f,.085f,1.48f);
        Box("232F34",x,y+1.195f,z+.935f,2.19f,2.39f,.061f);
        Box("7F9098",x,y+2.281f,z+.978f,2.174f,.185f,.101f);
        Box("C8D1D4",x,y+2.383f,z+.987f,2.22f,.055f,.126f);
        Box("26343B",x,y+2.284f,z+1.034f,.514f,.16f,.019f);
        Label(id,x,y+2.286f,z+1.052f,180,.104f,"89FFE8");
        foreach(int side in new[]{-1,1}){
            Box("90A2A7",x+side*.447f,y+1.09f,z+.976f,.878f,2.159f,.026f);
            Box("AFBCC1",x+side*.448f,y+1.24f,z+.994f,.837f,1.803f,.016f);
            Box("C4CDCF",x+side*.77f,y+1.239f,z+1.005f,.077f,1.801f,.011f);
            Box("9DADB2",x+side*.259f,y+1.24f,z+1.004f,.011f,1.805f,.008f);
            Box("657880",x+side*.992f,y+1.1f,z+.985f,.184f,2.20f,.111f);
            Box("CBD3D5",x+side*.951f,y+1.1f,z+1.046f,.043f,2.20f,.016f);
            Box("485960",x+side*1.438f,y+.085f,z+.912f,.71f,.17f,.023f);
            Box("435561",x+side*1.809f,y+.085f,z-.176f,.024f,.17f,2.16f);
            Box(Ink,x+side*1.81f,y+2.84f,z-.176f,.028f,.54f,2.16f);
            Label("电梯   LIFT",x+side*1.837f,y+2.84f,z-.176f,side<0?90:-90,.16f);
            Box(accent,x+side*1.81f,y+3.135f,z-.176f,.023f,.048f,2.16f,.45f);
        }
        Box("364A54",x-1.326f,y+1.161f,z+.939f,.243f,.581f,.078f);
        Box("A7B4B7",x-1.326f,y+1.161f,z+.987f,.202f,.549f,.035f);
        Box(Ink,x-1.326f,y+1.297f,z+1.009f,.157f,.171f,.019f);
        Label(id,x-1.326f,y+1.297f,z+1.027f,180,.079f,"87FFE4");
        Box("335360",x-1.326f,y+1.056f,z+1.012f,.112f,.112f,.032f);
        Box("98FFF1",x-1.326f,y+1.056f,z+1.032f,.063f,.063f,.016f,.76f);
        if(y>4)y+=.045f;
        Box(Metal,x,y+.018f,z+1.028f,2.204f,.036f,.124f);
        Box("F2BE39",x,y+.025f,z+1.119f,2.204f,.014f,.071f,.43f);
        Box("696F71",x,y+.021f,z+1.751f,1.978f,.027f,.391f);
        for(int i=-8;i<=8;i++)for(int j=-1;j<=1;j++)
            Box("9EA8AA",x+i*.114f,y+.04f,z+1.751f+j*.117f,.068f,.017f,.068f);
        if(y>4)y-=.045f;
        // 在背面补设识别信息，便于从扶梯上端辨认直梯位置。
        // Rear identification is visible immediately on reaching the top landing.
        Box(Ink,x,y+2.84f,z-1.27f,3.41f,.54f,.051f);
        Label("电梯入口在背面     LIFT",x,y+2.84f,z-1.31f,0,.182f);
        if(y>4){
            Box("58656E",x,y+4.406f,z-.175f,3.76f,.16f,2.34f);
            Box("ADB9BA",x,y+4.52f,z-.175f,3.78f,.10f,2.36f);
        }
    }

    // 站厅墙面按半宽定位，室内设施则读取现有场景的实际位置。
    static void Hall(float width,Transform[] all){
        for(int s=-1;s<=1;s+=2){
            float wall=(width-.20f)*s;
            Box("434444",wall-.012f*s,.098f,0,.037f,.196f,map.levels[1].halfZ*2-.5f);
            Box(accent,wall-.011f*s,2.824f,0,.035f,.102f,map.levels[1].halfZ*2-.5f,.57f);
            Box(Snow,wall-.011f*s,3.315f,0,.052f,.092f,map.levels[1].halfZ*2-.5f,1);
            for(int k=-2;k<=2;k++){
                float z=16*k;
                if(s<0&&k==0)continue;
                Box(Ink,wall-s*.065f,1.612f,z,.121f,1.99f,4.16f);
                Box("FAF8EF",wall-s*.135f,1.612f,z,.023f,1.823f,3.999f,.98f);
                if(k%2==0)MapArt(V(wall-s*.154f,1.612f,z),s*90,2);
                else{
                    Box("D3EBE8",wall-s*.155f,1.601f,z,.014f,1.661f,3.857f,.87f);
                    Box("277B7A",wall-s*.172f,1.151f,z,.018f,.544f,3.856f,.57f);
                    Label("杭州    HANGZHOU",wall-s*.185f,1.971f,z,s*90,.298f,"175B5A");
                    Label("文明乘车     ·     先下后上",wall-s*.185f,1.15f,z,s*90,.215f);
                }
            }
        }
        // 逐项替换设施外观，保留原有物体作为通行检查和交互基准。
        foreach(var t in all){
            var p=t.position;
            switch(t.name){
                case "ServiceCenter":{
                    Hide(t);float x=p.x,z=p.z;
                    var desk=Model("CustomerDesk",V(x,0,z));
                    const float sc=1.25f;
                    desk.localScale=Vector3.Scale(desk.localScale,V(sc,1,1));
                    foreach(int side in new[]{-1,1}){
                        Label("客服中心     Customer Service",x,2.47f,z+side*.583f,side<0?0:180,.181f*sc);
                        Label("i   问询",x+side*2.189f*sc,2.46f,z,side<0?90:-90,.139f);
                    }
                    break;
                }
                case "SecScanner":{
                    Hide(t);Model("SecurityTunnel",V(p.x,0,p.z));
                    Box(Ink,p.x,2.76f,p.z,2.53f,.44f,.108f);
                    foreach(int s in new[]{-1,1}){
                        Label("行李检查    Baggage Check",p.x,2.764f,p.z+.068f*s,s>0?180:0,.161f);
                        Box(Metal,p.x+s*.91f,3.52f,p.z,.03f,1.11f,.03f);
                    }
                    break;
                }
                case "SecBeam":
                    Paint(t,Mat("Arch","25404C"));Box(Jade,p.x,p.y,p.z,.504f,.057f,.168f,1);break;
                case "YouAreHere":{
                    Hide(t);
                    Model("Wayfinder",p);
                    foreach(int s in new[]{-1,1}){
                        int yaw=s<0?0:180;
                        Label(title+"站",p.x,2.304f,p.z+.092f*s,yaw,.131f,Ink);
                        MapArt(V(p.x,1.52f,p.z+.092f*s),yaw,1);
                        Label("站内示意图   /   STATION PLAN",p.x,.867f,p.z+.092f*s,yaw,.081f,Ink);
                    }
                    break;
                }
            }
            if(t.name.StartsWith("RoomBoard_")){
                int idx=int.Parse(t.name.Split('_').Last());
                string[] signs={"无障碍卫生间","母婴室","卫生间"};
                Label(signs[idx],p.x,p.y,p.z+.078f,180,.219f);
            }
            if(t.name.StartsWith("Elevator_Sign_"))Landing(t);
        }
        Finish("Concourse");
    }

    // 为每条通道生成双面指示，平时沿指定方向，放行后统一朝向站外。
    static void GateSignals(FareGateRow row,bool released){
        float z=row.transform.position.z;
        const string go="36F0AE",stop="FF5249";
        for(int i=-row.halfCount;i<=row.halfCount;i++){
            float x=row.Center(i).x,d=released?row.Side:row.Direction(i);
            foreach(int side in new[]{-1,1}){
                // One unambiguous indication per lane on the suspended rail.
                float face=z+side*.137f;
                Box("112329",x,2.46f,z,1.89f,.438f,.24f);
                // 观察面与通行方向相对时显示绿色箭头，另一面显示红色叉号。
                if(side*d<0){
                    Box(go,x,2.45f,face,.042f,.232f,.024f,1);
                    foreach(int t in new[]{-1,1})
                        Box(go,x+t*.064f,2.503f,face,.17f,.04f,.024f,1,0,0,-t*45f);
                }else{
                    foreach(int t in new[]{-1,1})
                        Box(stop,x,2.46f,face,.312f,.045f,.025f,1,0,0,t*45f);
                }
                float q=z+side*1.39f;
                // Paint continuous arrows on the ground, pointing in the allowed direction.
                Box("12584E",x,.014f,q,.62f,.018f,.816f,.12f);
                Box(Snow,x,.028f,q-.076f*d,.091f,.009f,.414f,.71f);
                foreach(int t in new[]{-1,1})
                    Box(Snow,x+t*.099f,.028f,q+.117f*d,.331f,.009f,.085f,.71f,0,t*d*45f);
            }
        }
        // 将连续的同类通道合并成一组吊牌，宽度随通道数变化。
        int start=-row.halfCount;
        while(start<=row.halfCount){
            int last=start;
            while(last<row.halfCount&&FareGateRow.Entry(last+1)==FareGateRow.Entry(start))last++;
            float x=(start+last)*FareGateRow.Pitch*.5f;
            float w=(last-start+1)*FareGateRow.Pitch-.024f;
            float d=released?row.Side:row.Direction(start);
            Box("202B34",x,2.983f,z,w,.61f,.23f);
            foreach(int side in new[]{-1,1}){
                bool allowed=side*d<0;
                string caption=allowed?(FareGateRow.Entry(start)?"进站   ENTRY":"出站   EXIT"):(w<2?"禁行":"禁止通行    NO ENTRY");
                if(released)caption=allowed?(w<2?"疏散":"疏散出口    EXIT"):(w<2?"勿入":"请勿进站    NO ENTRY");
                Box(allowed?go:stop,x,3.317f,z+side*.01f,w,.055f,.233f,.87f);
                Label(caption,x,2.994f,z+side*.142f,side<0?0:180,w<2?.185f:.229f,allowed?Snow:"FF9182");
                Box(Metal,x+side*w*.38f,3.75f,z,.044f,.846f,.044f);
            }
            start=last+1;
        }
    }
    // 用现有机柜碰撞范围校准读卡机尺寸，同时补齐两端玻璃隔断的框架。
    static void Gates(Transform[] all){
        int count=0;
        foreach(var t in all){
            if(t.name=="FareDivider"){
                var b=t.GetComponent<BoxCollider>().bounds;
                Paint(t,Mat("GateGlass","92C2C9",0,0,.48f));
                Box(Metal,b.center.x,1.31f,b.center.z,b.size.x,.069f,.163f);
                for(float x=b.min.x+.09f;x<b.max.x;x+=1.40f)Box(Metal,x,.65f,b.center.z,.06f,1.3f,.17f);
            }
            if(t.name!="FareCabinet")continue;
            Hide(t);
            var bounds=t.GetComponent<BoxCollider>().bounds;
            var p=bounds.center;
            var item=Model("FareReader",V(p.x,0,p.z));
            var size=StationProtection.Extents(item).size;
            item.localScale=Vector3.Scale(item.localScale,V((bounds.size.x-.006f)/size.x,1,(bounds.size.z-.017f)/size.z));
            // 覆盖模型自带的双面绿色图案，避免与动态方向指示冲突。
            // Replace the stock two-sided green chevrons with a neutral reader panel.
            foreach(int side in new[]{-1,1}){
                float face=p.z+side*.585f;
                Box("14222A",p.x,.782f,face,.332f,.34f,.023f);
                Box("90BDCB",p.x,.783f,face+side*.017f,.178f,.032f,.014f,.68f);
            }
            count++;
        }
        Finish("GateCabinets");
        var rows=Object.FindObjectsOfType<FareGateRow>();
        // 普通通行与疏散放行各生成一套节点，文字随各自的灯牌一起切换。
        foreach(bool released in new[]{false,true}){
            int first=text.Count;
            string id=released?"ReleasedGateSignals":"NormalGateSignals";
            foreach(var row in rows)GateSignals(row,released);
            Finish(id);
            var panel=root.Find(id).gameObject;
            panel.AddComponent<FacilitySigns>().signs=text.Skip(first).ToArray();
            text.RemoveRange(first,text.Count-first);
            panel.SetActive(!released);
        }
        if(count==0)throw new Exception("Missing gate cabinet footprints");
        Note(code+" cabinets "+count);
    }

    // 将接触阴影的覆盖范围和深浅写入四边形顶点颜色，供 Contact 着色器读取。
    static void Shade(float x,float y,float z,float w,float d,float f=.47f,float strength=.5f){
        var quad=Resources.GetBuiltinResource<Mesh>("Quad.fbx");
        solids.Add(new CombineInstance{mesh=quad,transform=Matrix4x4.TRS(V(x,y+.005f,z),Quaternion.Euler(90,0,0),V(w+2*f,d+2*f,1))});
        Color32 val=new Color(w/(w+2*f),d/(d+2*f),strength,1);
        for(int k=0;k<quad.vertexCount;k++)tones.Add(val);
    }

    // 依据设备底部位置放置柔边暗部，增强设施与地面的接触感。
    static void GroundContact(Transform[] all){
        foreach(var t in all){
            var p=t.position;
            if(t.name=="MetroSeat")Shade(p.x,p.y,p.z,.55f,2.06f,.81f,.43f);
            if(t.name=="ServiceCenter")Shade(p.x,0,p.z,5.32f,1.08f,.8f,.60f);
            if(t.name=="SecScanner")Shade(p.x,0,p.z,1.4f,.72f,.65f,.62f);
            if(t.name.StartsWith("SecPost_"))Shade(p.x,0,p.z,.139f,.139f,.28f,.46f);
            if(t.name.StartsWith("StoneColumn_"))Shade(p.x,p.y-t.localScale.y*.5f,p.z,.51f,.51f,.67f,.64f);
            if(t.name=="YouAreHere")Shade(p.x,p.y,p.z,1.51f,.19f,.47f,.51f);
            if(t.name=="Pylon")Shade(p.x,5.04f,p.z,.85f,.40f,.67f,.6f);
            if(t.name=="Pavilion")foreach(int s in new[]{-1,1})Shade(p.x+4.94f*s,5.04f,p.z,.24f,12.55f,.56f,.54f);
            if(t.name=="Garden")Shade(p.x,5.04f,p.z,2,2,.78f,.54f);
            if(t.name=="StairBottomLanding")Shade(p.x,p.y-.03f,p.z,8.37f,.94f,.80f,.43f);
            if(t.name=="FixtureBody"||t.name=="FareCabinet"){
                var b=t.GetComponent<BoxCollider>();
                if(!b||Mathf.Abs(b.size.y-1.15f)>.001f||b.size.x>.85f)continue;
                p=b.bounds.center;
                Shade(p.x,Mathf.Round(p.y-.575f),p.z,b.size.x*.88f,b.size.z,.42f,.61f);
            }
            if(t.name.StartsWith("ScreenDoor_")&&t.name.EndsWith("_11"))Shade(p.x,p.y-2,p.z,.19f,90,.74f,.48f);
        }
        Finish("ContactShading");
        var mat=Mat("NearShadow","FFFFFF");mat.shader=Shader.Find("Hangzhou/Contact");EditorUtility.SetDirty(mat);
        root.Find("ContactShading").GetComponent<MeshRenderer>().sharedMaterial=mat;
    }
    // 在触觉引导线需要停步或转向的位置铺设点状提示块。
    static void TactileStop(float x,float z){
        Box("656A68",x,.02f,z,.63f,.019f,.63f);
        for(int i=-2;i<=2;i++)for(int j=-2;j<=2;j++)Box("A3A69F",x+.117f*i,.034f,z+.117f*j,.07f,.011f,.07f);
    }
    // 沿闸外安检与问询区域铺设引导带，并为地面出入口补充铺装细节。
    static void Passage(Transform[] all){
        // On the unpaid side, guide customers towards an inbound lane at each end.
        foreach(var desk in all.Where(q=>q.name=="ServiceCenter")){
            float z=desk.position.z,d=Mathf.Sign(z);
            float x=all.First(q=>q.name=="SecBeam"&&q.position.x>0&&q.position.z*d>0).position.x;
            float cross=z+2.61f*d;
            foreach(float side in new[]{-1f,1f}){
                float cx=x*side;
                Box("60666A",cx,.008f,z+.68f*d,.399f,.012f,5.02f);
                for(int j=-2;j<=2;j++)Box("818587",cx+j*.079f,.017f,z+.68f*d,.043f,.009f,5.02f);
                foreach(float dz in new[]{-1.82f,1.06f,2.61f})TactileStop(cx,z+dz*d);
            }
            Box("60666A",0,.008f,cross,x*2-.54f,.012f,.399f);
            Box("60666A",0,.008f,z+2.01f*d,.399f,.012f,1.2f);
            for(int j=-2;j<=2;j++){
                Box("818587",0,.017f,cross+j*.079f,x*2-.54f,.009f,.043f);
                Box("818587",j*.079f,.017f,z+2.01f*d,.043f,.009f,1.2f);
            }
            TactileStop(0,cross);TactileStop(0,z+1.40f*d);
        }
        foreach(var ex in map.exits){
            float dir=Mathf.Sign(ex.z);
            Label("进站安检    SECURITY",ex.x,3.10f,ex.z-dir*15.80f,dir>0?180:0,.246f);
            Label(ex.name.Substring(0,1),ex.x+4.95f,7.55f,ex.z+dir*1.406f,dir>0?180:0,.408f);
            Box(Ink,ex.x,5.061f,ex.z+dir*2.66f,5.97f,.01f,2.204f);
            for(int j=-13;j<=13;j++)Box("72797B",ex.x+.215f*j,5.07f,ex.z+dir*2.66f,.195f,.012f,2.15f);
            for(int side=-1;side<=1;side+=2)Box(Metal,ex.x+1.65f*side,3.82f,ex.z-15.90f*dir,.042f,.724f,.042f);
        }
        Finish("TactilePath");
    }

    // 重建单站内饰前清除旧装饰，保留原场景中的功能节点。
    static void UpdateStation(){
        code=new[]{"XHS","XX","WL"}[station];title=GameSettings.Stops[station];
        accent=new[]{"E7A930","C27939","CA292B"}[station];
        var old=GameObject.Find(Root);if(old)Object.DestroyImmediate(old);
        var main=GameObject.Find("Station").transform;
        var all=main.GetComponentsInChildren<Transform>(true);
        map=Object.FindObjectOfType<MiniMapUI>();
        // 保存更新前的碰撞体边界，完成后逐个比较位置与尺寸。
        var col=main.GetComponentsInChildren<Collider>(true).Where(t=>t.enabled&&t.gameObject.activeInHierarchy).ToDictionary(t=>t,t=>t.bounds);
        root=new GameObject(Root).transform;
        serial=0;text.Clear();solids.Clear();tones.Clear();Origin();
        Cladding(all);
        foreach(var t in all.Where(t=>t.name.StartsWith("ExitShaft_")||t.name.StartsWith("StairBank_")))Flights(t);
        Finish("StairsAndEscalators");
        // 按楼层构建吊顶和站台，双岛站分别以左右站台中心定位。
        for(int k=1;k<map.levels.Length;k++){
            var level=map.levels[k];bool platform=level.name.Contains("站台");
            Ceiling(all,level,k,platform);
            if(platform){
                if(station==1){Platform(-11.8f,6.3f,level.y,k);Platform(11.8f,6.3f,level.y,k);}
                else Platform(0,level.halfX-6.2f,level.y,k);
            }
        }
        Hall(map.levels[1].halfX,all);Gates(all);Passage(all);GroundContact(all);
        root.gameObject.AddComponent<FacilitySigns>().signs=text.ToArray();
        // 装饰组不得增加实体碰撞，刷新物理变换后再核对原碰撞边界。
        if(root.GetComponentsInChildren<Collider>(true).Length!=0)throw new Exception("Unexpected solid in decorative group");
        Physics.SyncTransforms();
        foreach(var item in col)if(item.Value!=item.Key.bounds)throw new Exception("Collider shifted "+item.Key.name);
        // 核对关键设施是否生成，并检查地面入口数量与地图出口数一致。
        foreach(string n in new[]{"SecurityTunnel","GlassEntrance","CustomerDesk","Wayfinder","FareReader"}){
            var items=root.GetComponentsInChildren<Transform>().Where(a=>a.name==n).ToArray();
            if(items.Length==0||n=="GlassEntrance"&&items.Length!=map.exits.Length)throw new Exception("Model count "+n+" "+items.Length);
            var b=StationProtection.Extents(items[0]);
            Note(code+" "+n+" "+items.Length+" bounds "+b.size+" center "+b.center);
        }
        Note(code+" "+serial+" batches, "+text.Count+" legends; static colliders matched "+col.Count);
        RenderSettings.ambientSkyColor=new Color(.88f,.9f,.94f);
        RenderSettings.ambientEquatorColor=new Color(.70f,.72f,.74f);
        RenderSettings.ambientGroundColor=new Color(.56f,.56f,.55f);
        RenderSettings.fogStartDistance=32;RenderSettings.fogEndDistance=124;
        RenderSettings.fogColor=new Color(.79f,.84f,.86f);
    }
    // 用指定视点、注视点和视场角生成用于目视复核的站内截图。
    static void Shot(Camera c,string name,Vector3 eye,Vector3 point,float fov=63f){
        c.fieldOfView=fov;c.transform.position=eye;c.transform.LookAt(point);
        const int width=1440,height=864;
        var rt=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Default,4);
        var saved=RenderTexture.active;
        c.targetTexture=rt;c.aspect=(float)width/height;
        Canvas.ForceUpdateCanvases();c.Render();RenderTexture.active=rt;
        var t=new Texture2D(width,height,TextureFormat.RGB24,false);
        t.ReadPixels(new Rect(0,0,width,height),0,0);t.Apply();
        File.WriteAllBytes(Pics+code+"_"+name+".jpg",t.EncodeToJPG(95));
        Object.DestroyImmediate(t);
        c.targetTexture=null; RenderTexture.active=saved;RenderTexture.ReleaseTemporary(rt);
    }
    // 先实例化标牌，再按站点尺寸选择安检、闸机、直梯和站台的检查机位。
    static void Views(){
        foreach(var s in Object.FindObjectsOfType<FacilitySigns>().Where(x=>x.enabled))s.PlaceSigns();
        var cam=Camera.main;
        float y=map.levels.Last().y,x=station==1?-11.8f:0;
        float w=map.levels[1].halfX;
        float row=Mathf.Abs(GameObject.Find("ServiceCenter").transform.position.z);
        float scanner=Object.FindObjectsOfType<Transform>().First(k=>k.name=="SecScanner"&&k.position.x>0).position.x;
        float range=7.28f;
        Shot(cam,"passage",V(4.13f,1.62f,row+3.78f),V(1.76f,1.61f,row),70);
        float end=station==1?-1:1;
        Shot(cam,"service",V(0,1.68f,end*(row+range)),V(0,1.57f,row*end),87);
        Shot(cam,"entry",V(9.5f,1.61f,row-.78f),V(8.52f,1.70f,row-4.10f),80);
        Shot(cam,"south",V(-9.5f,1.65f,-row+.87f),V(-8.5f,1.73f,-row+4.10f),80);
        var stop=GameObject.Find("ElevatorStop_0_Elevator_In").transform.position;
        var p=stop-Vector3.forward*1.95f;
        Shot(cam,"lift",p+V(station==0?2.22f:3.56f,1.55f,station==0?4.15f:5.48f),p+V(0,1.57f,.86f),69);
        var back=V(p.x,station==2?-5:0,p.z);
        Shot(cam,"rear",back+V(6.12f,2.12f,-6.04f),back+V(0,1.36f,-2.76f),70);
        var street=GameObject.Find("ElevatorStop_0_Elevator_Out").transform.position;
        Shot(cam,"outerLift",street+V(.16f,1.72f,4.58f),street+V(2.06f,1.6f,-2.4f),74);
        // 顶视检查时使用正交投影和裁剪面绕开吊顶遮挡。
        // Orthographic sections cut the ceiling just above the fascia.
        bool fog=RenderSettings.fog;RenderSettings.fog=false;
        cam.orthographic=true;cam.orthographicSize=station==1?11.3f:8.65f;
        float floor=station==2?-5f:0;
        cam.nearClipPlane=17.06f;
        var centre=V(0,floor,p.z-4.61f);
        Shot(cam,"bank",centre+V(0,20,0),centre+V(0,0,.001f));
        centre=V(0,0,row-1.62f);cam.orthographicSize=station==0?9.72f:station==1?13.0f:16.72f;cam.nearClipPlane=17.82f;
        Shot(cam,"layout",centre+V(0,20,0),centre+V(0,0,.001f));
        centre=V(0,0,-row+1.62f);
        Shot(cam,"southPlan",centre+V(0,20,0),centre+V(0,0,.001f));
        cam.orthographic=false;cam.nearClipPlane=.05f;RenderSettings.fog=fog;
        Shot(cam,"platform",V(x,y+1.614f,-37.68f),V(x,y+1.57f,-17),62);
        Shot(cam,"doors",V(x+1.55f,y+1.59f,-37.36f),V(x-4.3f,y+1.66f,-29),66);
        Shot(cam,"stairs",V(x+.38f,y+1.595f,station==2?-26:-27),V(x,y+2.15f,-16.4f));
        if(station==2)Shot(cam,"transfer",V(-7.1f,-8.34f,-32.5f),V(-3.2f,-8.11f,-10));
        Shot(cam,"gate",V(station==0?5.82f:2.4f,1.685f,station==0?16.1f:15.4f),V(station==0?4.36f:1.62f,1.76f,22.65f),77);
        Shot(cam,"scanner",V(scanner-2.25f,1.58f,row+4.6f),V(scanner+.8f,1.5f,row),62);
        Shot(cam,"desk",V(1.63f,1.58f,row+4.18f),V(0,1.60f,row),60);
        Shot(cam,"map",V(-w+4.26f,1.51f,26.40f),V(-w+3.5f,1.443f,29.25f),60);
        var e=map.exits.First(a=>a.name[0]=='B');float sign=Mathf.Sign(e.z);
        Shot(cam,"street",V(e.x+(e.x<0?6.55f:-6.55f),6.57f,e.z+sign*6.18f),V(e.x,6.86f,e.z-sign*3.15f),69);
        Shot(cam,"exit",V(e.x,1.63f,e.z-sign*16.12f),V(e.x,2.95f,e.z-sign*8.2f),69);
    }
    // 重建和发布都会切换场景，先检查播放状态与未保存的更改。
    static void Check(){
        if(EditorApplication.isPlayingOrWillChangePlaymode||Enumerable.Range(0,SceneManager.sceneCount).Any(k=>SceneManager.GetSceneAt(k).isDirty))
            throw new Exception("Finish Play Mode and save manually edited scenes before rebuilding.");
    }
    // 两个编辑器菜单入口共用先重建车站布局、再更新内饰的流程。
    [MenuItem("Tools/Evacuation/Build All Station Scenes")]
    [MenuItem("Tools/Evacuation/Rebuild Service Layout")]
    public static void RebuildLayout(){
        Check();Directory.CreateDirectory("Logs");
        var setup=EditorSceneManager.GetSceneManagerSetup();
        File.WriteAllText(Log,"Rebuilding base geometry and navigation...\n");
        try{StationScenesBuilder.BuildAll();}
        catch(Exception e){Note(e.ToString());throw;}
        finally{EditorSceneManager.RestoreSceneManagerSetup(setup);}
        Apply();
    }
    // 三站依次更新、保存并重开验证，结束时恢复原来的场景组合。
    [MenuItem("Tools/Evacuation/Apply Station Interiors")]
    public static void Apply(){
        Check();Directory.CreateDirectory(Pics);Directory.CreateDirectory("Logs");
        File.WriteAllText(Log,"Station interior update 2.3.0\n");
        var setup=EditorSceneManager.GetSceneManagerSetup();
        try{
            if(!AssetDatabase.IsValidFolder(Output.TrimEnd('/')))AssetDatabase.CreateFolder(Folder.TrimEnd('/'),"Generated");
            cube=Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            cache.Clear();
            for(station=0;station<3;station++){
                var sc=EditorSceneManager.OpenScene("Assets/Scenes/"+GameSettings.SceneNames[station]+".unity");
                Note("Start "+sc.name);
                UpdateStation();AssetDatabase.SaveAssets();
                EditorSceneManager.MarkSceneDirty(sc);
                if(!EditorSceneManager.SaveScene(sc))throw new Exception("Save failed "+sc.name);
                // 从磁盘重新载入后再截图和检查，确保复核的是已保存的布局。
                sc=EditorSceneManager.OpenScene(sc.path);
                map=Object.FindObjectOfType<MiniMapUI>();
                Views();Note("Pictures "+sc.name);
                StationLayoutCheck.Verify(line=>Note(code+" "+line));
            }
            EditorSceneManager.RestoreSceneManagerSetup(setup);
            BuildCheck.Verify();
            Note("Verified 640 routes");
            PlayerSettings.bundleVersion="2.3.0";AssetDatabase.SaveAssets();
            Note("Complete");
        }catch(Exception e){Note(e.ToString());throw;}
        finally{EditorSceneManager.RestoreSceneManagerSetup(setup);}
    }
    // 发布前检查路径验证记录，随后刷新封面并调用 Windows 构建入口。
    [MenuItem("Tools/Evacuation/Publish Station Interiors")]
    public static void Publish(){
        Check();
        if(!File.ReadAllText(Log).Contains("Verified 640 routes"))throw new Exception("Run Apply Station Interiors first");
        RefreshCovers();
        MetroRelease.Build();
    }
    // 把各站平台图和选定的设施截图同步到菜单、图册使用的资源目录。
    public static void RefreshCovers(){
        string dir="Assets/EvacuationSim/Resources/Metro/";
        for(int k=0;k<3;k++)File.Copy(Pics+new[]{"XHS","XX","WL"}[k]+"_platform.jpg",dir+"Cover"+k+".jpg",true);
        foreach(string[] pair in new[]{new[]{"XHS_doors","Door"},new[]{"XHS_gate","Gate"},new[]{"XHS_street","Exit"}})
            File.Copy(Pics+pair[0]+".jpg",dir+pair[1]+".jpg",true);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
    }
}

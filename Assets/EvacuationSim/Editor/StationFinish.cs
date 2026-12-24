using UnityEngine;
using UnityEditor;
using System.Collections.Generic;

// Additional visual elements live outside the baked walking mesh.
// 为车站结构补充地面街景、地下饰面、照明、座椅和导向标牌。
public static class StationFinish
{
    // 复用同名材质资源并更新颜色和发光强度，减少重复构建产生的材质副本。
    static Material Finish(string name, Color color,float glow=0)
    {
        string path="Assets/EvacuationSim/Materials/"+name+".mat";
        var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!mat){ mat=new Material(Shader.Find("Standard"));AssetDatabase.CreateAsset(mat,path); }
        mat.color=color;
        mat.SetFloat("_Glossiness",.32f);
        if(glow>0){mat.EnableKeyword("_EMISSION");mat.SetColor("_EmissionColor",color*glow);}
        EditorUtility.SetDirty(mat);
        return mat;
    }
    // 从工程内的模型目录创建实例，以所属楼层的局部坐标布置。
    static GameObject Model(Transform root,string name,Vector3 pos,float yaw=0)
    {
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/EvacuationSim/Resources/Metro/"+name+".fbx");
        if(!prefab)throw new System.Exception(name+" missing");
        var model=Object.Instantiate(prefab,root,false);
        model.name=name;
        model.transform.localPosition=pos;
        model.transform.localRotation=Quaternion.Euler(0,yaw,0);
        return model;
    }
    // 用给定宽高深创建规则装饰条，供灯带、边框和墙面分格复用。
    static void Bar(Transform root,Material mat,float x,float y,float z,float w,float h,float d)
    {
        var ob=GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.DestroyImmediate(ob.GetComponent<Collider>());
        ob.name=mat.name;
        ob.transform.SetParent(root,false);
        ob.transform.localPosition=new Vector3(x,y,z);
        ob.transform.localScale=new Vector3(w,h,d);
        ob.GetComponent<Renderer>().sharedMaterial=mat;
        GameObjectUtility.SetStaticEditorFlags(ob, StaticEditorFlags.BatchingStatic);
    }
    // 将站名等文字放在指定位置，按观看方向调整朝向。
    static void Label(Transform parent,string text, Vector3 pos,float yaw,float size)
    {
        var sign=new GameObject("Sign").AddComponent<FacilitySigns>();
        sign.transform.SetParent(parent,false);
        sign.signs=new[]{new FacilitySigns.SignDef{text=text,position=pos,yaw=yaw,color=Color.white,textWorldHeight=size,canvasWidth=1400,canvasHeight=140}};
    }
    // 按车站和站台形式选择装饰配色与布置中心。
    public static void Dress(Transform station,GameFlowManager flow,MiniMapUI map,bool twin)
    {
        int index=twin?1:flow.FloorCount==5?2:0;
        var stationName=new[]{"小和山","西溪湿地南","西湖文化广场"}[index];
        string en=new[]{"XIAOHESHAN","SOUTH XIXI WETLAND","WEST LAKE CULTURE SQUARE"}[index];
        Material ink=Finish("Graphite",new Color(.09f,.15f,.21f));
        Material accent=Finish("Line"+index,new[]{new Color(.96f,.59f,.08f),new Color(.02f,.64f,.55f),new Color(.78f,.19f,.31f)}[index],.25f);
        Material light=Finish("Opal",new Color(.94f,.98f,1),1.65f);
        Material brick=Finish("Aluminium",new Color(.48f,.58f,.62f));
        Material tower=Finish("SkyGlass",new Color(.22f,.36f,.46f));
        RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor=new Color(.82f,.86f,.9f);
        RenderSettings.ambientEquatorColor=new Color(.55f,.60f,.68f);
        RenderSettings.ambientGroundColor=new Color(.38f,.41f,.47f);
        RenderSettings.ambientIntensity=1;
        RenderSettings.fog=true; RenderSettings.fogMode=FogMode.Linear;
        RenderSettings.fogStartDistance=46;RenderSettings.fogEndDistance=140;
        RenderSettings.fogColor=new Color(.72f,.81f,.88f);
        // 楼层范围与地图数据共用半宽、半长和标高，首层单独布置室外设施。
        for(int i=0;i<map.levels.Length;i++)
        {
            var lv=map.levels[i];
            var deck=new GameObject("FitOut_"+(i+1)).transform;
            deck.SetParent(station,false);
            float y=lv.y, w=lv.halfX;
            if(i==0)
            {
                // 根据出口所在端的正负方向放置出入口顶棚和字母标识。
                foreach(var ex in map.exits)
                {
                    int dir=ex.z>0?1:-1;
                    Model(deck,"Pavilion",new Vector3(ex.x,y,ex.z-dir*6.85f));
                    Model(deck,"Pylon",new Vector3(ex.x+4.95f,y,ex.z+dir*1.2f));
                    Label(deck,ex.name.Substring(0,1),new Vector3(ex.x+4.95f,y+2.55f,ex.z+dir*.96f),dir<0?180:0,.4f);
                    Label(deck,stationName+"    "+ex.name,new Vector3(ex.x,y+3.63f,ex.z+dir*.27f),dir<0?0:180,.33f);
                }
                // 沿地面区域外围布置建筑立面和绿化，留出中间的步行空间。
                for(int side=-1;side<=1;side+=2)
                {
                    for(int n=-6;n<=6;n++)
                    {
                        float x=w+14+Mathf.Abs(n%3)*6;
                        float h=13+((n+8)*11+index*7)%27;
                        Bar(deck,tower,x*side,y+h/2,n*14,14,h,12);
                        for(float dy=2;dy<h;dy+=3)
                            Bar(deck,brick,(x-7.05f)*side,y+dy,n*14,.23f,.54f,12.1f);
                        if(Mathf.Abs(n)<=5)Model(deck,"Garden",new Vector3((w-2.1f)*side,y+.045f,n*8),n*19);
                        if(Mathf.Abs(n*7)<w)Model(deck,"Garden",new Vector3(n*7,y+.045f,side*(lv.halfZ-4f)),15*n);
                        float z=side*(66+Mathf.Abs(n%3)*6);
                        Bar(deck,tower,n*14,y+h/2,z,12,h,12);
                        for(float dy=2;dy<h;dy+=3)
                            Bar(deck,brick,n*14,y+dy,z-side*6.05f,12.15f,.54f,.24f);
                    }
                }

                continue;
            }
            bool platform=lv.name.Contains("站台");
            // 用上一层楼板高度推算本层吊顶位置，适配不同层高。
            float ceiling=map.levels[i-1].y-.54f;
            float[] centers=twin&&platform ? new[]{-11.8f,11.8f}:new[]{0f};
            float edge=twin&&platform?6.3f:platform?w-6.2f:w-.2f;
            foreach(float cx in centers)
            {
                for(int side=-1;side<=1;side+=2)
                {
                    float x=cx+side*(edge-.15f);
                    Bar(deck,ink,x,y+3.33f,0,.19f,.97f,90);
                    Bar(deck,accent,x-side*.109f,y+2.98f,0,.035f,.112f,90);
                    if(platform) Bar(deck,accent,x,y+1.3f,0,.024f,.06f,90);
                    for(int k=-2;k<=2;k++)
                        Label(deck,stationName+"    "+en,new Vector3(x-side*.15f,y+3.44f,k*17),side*90,.25f);
                    for(int z=-40;z<=40;z+=8)
                    {
                        float lx=cx+side*(platform?edge-1.28f:w-.95f);
                        Model(deck,"Linear",new Vector3(lx,ceiling-.29f,z));
                        Bar(deck,light,lx,ceiling-.37f,z,.17f,.05f,6.8f);
                    }
                    // 站厅侧墙设置导向图面，站台侧改用靠近屏蔽门的构件。
                    if(!platform)
                    {
                        for(int k=-2;k<=2;k++)
                        {
                            Bar(deck,ink,x-side*.04f,y+1.65f,k*16,.22f,1.95f,7.7f);
                            Bar(deck,accent,x-side*.16f,y+1.65f,k*16,.045f,1.72f,7.46f);
                            Label(deck,stationName+"    "+en,new Vector3(x-side*.22f,y+1.64f,k*16),side*90,.31f);
                        }
                    }
                    else
                    {
                        for(int n=-4;n<=4;n++)
                        {
                            float sx=cx+side*(edge-.23f);
                            Bar(deck,ink,sx,y+.25f,n*9,.09f,.45f,8.9f);
                            Bar(deck,light,sx,y+2.64f,n*9,.08f,.055f,7.85f);
                        }
                    }
                }
                // 座椅的物理碰撞和导航障碍共用尺寸，保证角色与乘客按同一轮廓绕行。
                if(platform)
                {
                    foreach(float z in new[]{-31f,31f})
                    {
                        var seat=Model(deck,"MetroSeat",new Vector3(cx+2.5f,y,(index==2 && i==2 && z>0)?37f:z),-90);
                        var col=seat.AddComponent<BoxCollider>();
                        col.size=new Vector3(2.3f,1,.66f); col.center=Vector3.up*.5f;
                        var obs=seat.AddComponent<UnityEngine.AI.NavMeshObstacle>();
                        obs.shape=UnityEngine.AI.NavMeshObstacleShape.Box;
                        obs.size=col.size; obs.center=col.center; obs.carving=true;
                    }
                    // 在站台两端布置双面吊牌，使相反方向的乘客均能看到站名。
                    foreach(float z in new[]{-24f,24f})
                    {
                        Bar(deck,ink,cx,y+3.05f,z,5.35f,.74f,.14f);
                        Bar(deck,accent,cx,y+2.7f,z,5.35f,.075f,.16f);
                        foreach(int side in new[]{-1,1})
                        {
                            Bar(deck,brick,cx+side*2,y+3.63f,z,.06f,.5f,.06f);
                            Label(deck,stationName+"    /    站厅   ↑",new Vector3(cx,y+3.07f,z-.09f*side),side<0?180:0,.30f);
                        }
                    }
                }
            }
        }
    }
}

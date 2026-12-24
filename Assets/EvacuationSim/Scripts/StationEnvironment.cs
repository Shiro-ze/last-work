using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

// Teaching markers and route restrictions. No heat, toxicity or water-depth predictions.
// 为当前站点布置出口和设施，并按本轮灾情生成照明变化或封控区域。
public class StationEnvironment : MonoBehaviour
{
    public static readonly string[] Effects={
        "站厅烟区封控，疏散线绕行","切换应急照明，等待广播放行","A 口模拟倒灌，入口隔离",
        "模拟警戒区，等待确认后转移","局部通道封控，避开警戒带","模拟隔离带，绕开受影响区域","等待获救后进入转移阶段"};
    public static string Effect=>GameSettings.Baseline?"对照模式 · 无站厅烟区":Effects[GameSettings.Scenario];
    // Zone 使用世界坐标，ZoneLevel 指明楼层，Restricted 决定地图是否显示该区域。
    public bool Restricted{get;private set;}
    public Vector3 Zone{get;private set;}
    public int ZoneLevel{get;private set;}
    public Color Tint{get;private set;}
    GameFlowManager f;
    Transform root;
    static readonly Color mint=new Color(.23f,1,.81f);
    // 从资源目录实例化装饰模型，资源缺失时允许其余场景细节继续创建。
    GameObject Model(string name,Vector3 p,float angle=0){
        var proto=Resources.Load<GameObject>("Metro/"+name);
        if(!proto)return null;
        var obj=Instantiate(proto,p,Quaternion.Euler(0,angle,0),root);obj.name=name;
        return obj;
    }
    // 地面标线和提示默认只作显示，只有指定 solid 时才参与碰撞。
    GameObject Marker(string name,Vector3 p,Vector3 size,Color tint,bool solid=false){
        var obj=GameObject.CreatePrimitive(PrimitiveType.Cube);
        obj.name=name;obj.transform.SetParent(root,false);obj.transform.position=p;obj.transform.localScale=size;
        var col=obj.GetComponent<BoxCollider>();col.enabled=solid;
        var rend=obj.GetComponent<Renderer>();
        var mat=new Material(Shader.Find("Unlit/Color")??Shader.Find("Sprites/Default"));
        mat.color=tint;rend.sharedMaterial=mat;
        materials.Add(mat);
        rend.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        return obj;
    }
    readonly System.Collections.Generic.List<Material> materials=new System.Collections.Generic.List<Material>();
    Texture2D smoke;
    // 切换场景时复位全局停电参数，并释放本轮生成的纹理和材质。
    void OnDestroy(){Shader.SetGlobalFloat("_StationPowerLoss",0f);if(smoke)Destroy(smoke);foreach(var mat in materials)if(mat)Destroy(mat);}
    // 将面向指定方向的世界空间文字挂到统一的场景细节节点。
    void Label(Vector3 pos,string text,float yaw,Color color,float height=.24f){
        var go=UIUtility.CreateWorldLabel("Wayfinding",text,pos,Quaternion.Euler(0,yaw,0),height,color,1600,140);
        go.transform.SetParent(root,true);
    }
    // 初始化时重置供电效果，未预置内饰的场景再补充站台设施。
    public void Init(GameFlowManager flow){
        Shader.SetGlobalFloat("_StationPowerLoss",0f);
        f=flow;root=new GameObject("StationDetails").transform;
        int station=GameSettings.StationIndex;
        bool twin=station==1;
        var floor=f.FloorCount;
        if(!GameObject.Find("StationInteriors_21"))for(int lv=3;lv<=floor;lv++){
            float y=f.FloorHeight(lv);
            foreach(float x in twin?new[]{-11.8f,11.8f}:new[]{0f}){
                string code=station==2?new[]{"","","","B2","B3","B5"}[lv]:twin?(x<0?"B3  ·  01":"B3  ·  02"):"B2";
                var pos=new Vector3(x,y+2.98f,station==2?-27.8f:-30.2f);
                Model("MetroBeacon",pos);
                Label(pos+new Vector3(0,.025f,-.156f),code+"     ↑    站厅",0,Color.white,.248f);
                Label(pos+new Vector3(0,.025f,.156f),GameSettings.Stops[station]+"站",180,Color.white,.234f);
                if(!GameSettings.Low)foreach(float z in new[]{-39f,-34f,31f,36f}) foreach(int side in new[]{-1,1})
                    Model("ArcLight",new Vector3(x+side*3.9f,y+3.35f,z),90);
            }
        }
        // 根据出口配置着色，关闭的出口另设围挡和实体碰撞面。
        for(int i=0;i<f.exitPoints.Length;i++){
            var p=f.exitPoints[i].position;
            var n=Vector3.forward*Mathf.Sign(p.z);
            bool open=GameSettings.IsOpen(i);
            Marker("ExitThreshold",p-Vector3.up*.044f,new Vector3(4.8f,.026f,.18f),open?mint:new Color(.98f,.32f,.17f));
            if(open)continue;
            var q=p-n*.65f;q.y=f.FloorHeight(1)+.035f;
            Model("MetroFence",q);
            var collider=new GameObject("ClosedExitGuard");collider.transform.SetParent(root,false);
            collider.transform.position=q+Vector3.up*.92f;
            collider.AddComponent<BoxCollider>().size=new Vector3(4.92f,1.84f,.23f);
            // 内涝情境在 A 口外侧添加积水和波纹，标示倒灌位置。
            if(IncidentExercise.Flood&&i==0){
                Marker("Water",p+n*.91f,new Vector3(4.7f,.06f,2.45f),new Color(.08f,.42f,.73f));
                for(int u=0;u<5;u++)Marker("SurfaceRipple",p+Vector3.up*.04f+n*(.05f+u*.42f),new Vector3(3.9f,.008f,.035f),Color.cyan);
            }
        }
    }
    // 各情境使用不同的环境反馈，停电降低主照明并在各层补设应急灯带。
    public void Release(){
        int kind=GameSettings.Scenario;
        if(kind==1){
            Shader.SetGlobalFloat("_StationPowerLoss",1f);
            foreach(var light in FindObjectsOfType<Light>())light.intensity*=light.type==LightType.Directional?.52f:.18f;
            for(int i=2;i<=f.FloorCount;i++)foreach(int z in new[]{-33,-18,0,18,33}){
                foreach(float x in GameSettings.StationIndex==1&&i==3?new[]{-11.8f,11.8f}:new[]{0f}){
                    var p=new Vector3(x,f.FloorHeight(i)+3.13f,z);
                    Marker("EmergencyStrip",p,new Vector3(1.65f,.09f,.11f),mint);
                }
            }
            return;
        }
        // 内涝沿用入口封控，人质获救和火灾对照组不额外生成站厅障碍。
        if(kind==2){Restricted=true;Zone=f.exitPoints[0].position;ZoneLevel=1;Tint=Color.cyan;return;}
        if(kind==6||GameSettings.Baseline)return;
        ZoneLevel=2;Tint=kind==5?new Color(.79f,.60f,1):kind==3?Color.yellow:new Color(1,.42f,.14f);
        float y=f.FloorHeight(2);
        // Keep a clear margin around all actors and never occupy a stair or landing.
        // 按固定次序搜索空地，避开导航边缘、玩家和乘客的初始站位。
        for(int candidate=0;candidate<128;candidate++){
            float z= -21f+3f*(candidate%15);
            float x=kind==5?-5.7f:kind==3?6f:kind==4?-6f:5.7f;
            x=Mathf.Sign(x)*(5.8f+2.1f*((candidate/15)%4))*(candidate<60?1:-1);
            var p=new Vector3(x,y,z);
            if(!NavMesh.SamplePosition(p,out var hit,.28f,NavMesh.AllAreas)||Mathf.Abs(hit.position.y-y)>.2f)continue;
            if(NavMesh.FindClosestEdge(p,out var edge,NavMesh.AllAreas)&&edge.distance<1.45f)continue;
            if((f.player.transform.position-p).sqrMagnitude<8)continue;
            bool occupied=false;
            foreach(var a in f.crowd.ActiveAgents)if((a.transform.position-p).sqrMagnitude<6){occupied=true;break;}
            if(occupied)continue;
            Zone=p;Restricted=true;break;
        }
        if(!Restricted){Debug.LogWarning("当前站厅没有可安全放置模拟隔离带的空地");return;}
        Marker("ExclusionArea",Zone+Vector3.up*.06f,new Vector3(2.1f,.05f,2.1f),Tint);
        // 实体碰撞体约束玩家，导航障碍在网格上切出供乘客绕行的区域。
        var guard=new GameObject("RestrictedRoute");guard.transform.SetParent(root,false);
        guard.transform.position=Zone+Vector3.up;
        var size=new Vector3(2.15f,2,2.15f);
        guard.AddComponent<BoxCollider>().size=size;
        var obstacle=guard.AddComponent<NavMeshObstacle>();obstacle.shape=NavMeshObstacleShape.Box;obstacle.size=size;
        obstacle.carving=true;obstacle.carveOnlyStationary=false;
        for(int i=0;i<4;i++){
            var dir=Quaternion.Euler(0,i*90f,0)*Vector3.forward;
            var p=Zone+dir*1.04f;
            Marker("Cordon",p+Vector3.up*.88f,i%2==0?new Vector3(2.1f,.115f,.045f):new Vector3(.045f,.115f,2.1f),Tint);
            Marker("Post",p+Quaternion.Euler(0,90,0)*dir+Vector3.up*.53f,new Vector3(.082f,1.06f,.082f),Color.black);
            Label(p+Vector3.up*1.6f,kind==0?"模拟烟区":kind==5?"隔离区域":"禁止进入",180+i*90,Tint,.237f);
        }
        // 火灾和爆炸的烟雾仅作视觉提示，低画质下仍保留封控区域。
        if((kind==0||kind==4)&&!GameSettings.Low){
            var plume=guard.AddComponent<ParticleSystem>();plume.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            guard.transform.rotation=Quaternion.identity;var main=plume.main;main.startLifetime=2.3f;main.startSize=.71f;main.startSpeed=.05f;main.maxParticles=48;main.startColor=new Color(.16f,.2f,.25f,.35f);
            var shape=plume.shape;shape.shapeType=ParticleSystemShapeType.Box;shape.scale=new Vector3(1.13f,.22f,1.13f);
            var velocity=plume.velocityOverLifetime;velocity.enabled=true;velocity.space=ParticleSystemSimulationSpace.World;
            velocity.y=.67f;
            var mat=new Material(Shader.Find("Sprites/Default"));materials.Add(mat);
            // 生成边缘渐隐的粒子贴图，让烟团叠加时没有方形硬边。
            smoke=new Texture2D(32,32,TextureFormat.RGBA32,false);
            for(int a=0;a<32;a++)for(int b=0;b<32;b++)smoke.SetPixel(a,b,new Color(1,1,1,Mathf.Clamp01(1-Vector2.Distance(new Vector2(a,b),new Vector2(15.5f,15.5f))/15.5f)));
            smoke.Apply();mat.mainTexture=smoke;
            plume.GetComponent<ParticleSystemRenderer>().sharedMaterial=mat;plume.Play();
        }
    }
}
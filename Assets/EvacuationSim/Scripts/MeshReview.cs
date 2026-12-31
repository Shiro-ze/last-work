using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// 仅在记录轨迹时启用。运行中的双人姿态由 Unity 烘焙，离线复盘不需要再次运行导航。
// 每类保留有限个样本，抽样结果与全量轮廓统计分开，避免把估计深度当作网格穿深。
internal sealed class MeshReview
{
    const int Slots=6, PerSlot=3, History=21;
    [Serializable] sealed class Archive {
        public string version="3.0.0";
        public List<Shot> shots=new List<Shot>();
    }
    [Serializable] sealed class Shot {
        public float time,depth,distance;
        public string zone,part,a,b,modeA,modeB;
        public int level;
        public Surface first,second;
        public List<Vector3> hits=new List<Vector3>();
        public List<Pose> beforeAfter=new List<Pose>();
    }
    [Serializable] sealed class Pose {
        public float time;
        public int[] a,b;
    }
    [Serializable] sealed class Surface {
        public List<int> vertices=new List<int>(),triangles=new List<int>(),red=new List<int>();
        public List<string> names=new List<string>();
        public List<int> starts=new List<int>();
        [NonSerialized] public List<Vector3> world=new List<Vector3>();
        [NonSerialized] public Bounds box;
        public void Append(Mesh mesh,Matrix4x4 matrix,string name){
            var v=mesh.vertices;
            if(v.Length==0)return;
            names.Add(name);starts.Add(triangles.Count/3);
            int offset=world.Count;
            foreach(var index in mesh.triangles)triangles.Add(index+offset);
            foreach(var point in v){
                var p=matrix.MultiplyPoint3x4(point);
                if(world.Count==0)box=new Bounds(p,Vector3.zero);else box.Encapsulate(p);
                world.Add(p);
                // 展示使用 0.1 mm 量化，求交仍使用原始世界坐标。
                vertices.Add(Mathf.RoundToInt(p.x*10000));
                vertices.Add(Mathf.RoundToInt(p.y*10000));
                vertices.Add(Mathf.RoundToInt(p.z*10000));
            }
        }
    }

    // 用包围盒排除无关面。只有一条边的两个端点分居另一三角面两侧，
    // 且交点严格落在三角面内部时，才认定为相交，排除相切及共面。
    struct Face {
        public int index;
        public Vector3 a,b,c;
        public Bounds bounds;
        public Face(Surface mesh,int i){
            index=i/3;
            a=mesh.world[mesh.triangles[i]];
            b=mesh.world[mesh.triangles[i+1]];
            c=mesh.world[mesh.triangles[i+2]];
            bounds=new Bounds(a,Vector3.zero);bounds.Encapsulate(b);bounds.Encapsulate(c);
        }
        bool Edge(Vector3 from,Vector3 to,Vector3 normal,out Vector3 p){
            p=Vector3.zero;
            float s=Vector3.Dot(normal,from-a),t=Vector3.Dot(normal,to-a);
            if(s*t>=0||Mathf.Abs(s)<.0002f||Mathf.Abs(t)<.0002f)return false;
            p=from+(to-from)*(s/(s-t));
            return Vector3.Dot(Vector3.Cross(b-a,p-a),normal)>1e-9f&&
                   Vector3.Dot(Vector3.Cross(c-b,p-b),normal)>1e-9f&&
                   Vector3.Dot(Vector3.Cross(a-c,p-c),normal)>1e-9f;
        }
        public bool Cross(Face other,out Vector3 p){
            var n=Vector3.Cross(b-a,c-a);float len=n.magnitude;
            if(len<1e-10f){p=Vector3.zero;return false;}
            n/=len;
            return Edge(other.a,other.b,n,out p)||Edge(other.a,other.c,n,out p)||Edge(other.c,other.b,n,out p);
        }
    }
    static void Inspect(Shot shot){
        var a=shot.first;var b=shot.second;
        if(!a.box.Intersects(b.box))return;
        var candidates=new List<Face>();
        for(int i=0;i<b.triangles.Count;i+=3){
            var q=new Face(b,i);
            if(q.bounds.Intersects(a.box))candidates.Add(q);
        }
        for(int i=0;i<a.triangles.Count;i+=3){
            var p=new Face(a,i);
            if(!p.bounds.Intersects(b.box))continue;
            foreach(var q in candidates){
                if(!p.bounds.Intersects(q.bounds))continue;
                if(p.Cross(q,out var hit)||q.Cross(p,out hit)){
                    a.red.Add(p.index);b.red.Add(q.index);shot.hits.Add(hit);
                }
            }
        }
    }
    static Surface Capture(NavMeshAgent n,Mesh scratch){
        var s=new Surface();
        foreach(var skin in n.GetComponentsInChildren<SkinnedMeshRenderer>()){
            if(!skin.enabled||!skin.sharedMesh)continue;
            skin.BakeMesh(scratch,false);
            // 本工程的 Generic 模型烘焙后已是世界尺度，避免重复乘入导入缩放。
            var tr=skin.transform;
            s.Append(scratch,Matrix4x4.TRS(tr.position,tr.rotation,Vector3.one),"人物");
        }
        foreach(var m in n.GetComponentsInChildren<MeshFilter>()){
            if(m.name=="求助"||m.name=="站务标记"||m.name=="同行标记")continue;
            if(!m.sharedMesh||!m.sharedMesh.isReadable||!m.TryGetComponent<Renderer>(out var r)||!r.enabled)continue;
            s.Append(m.sharedMesh,m.transform.localToWorldMatrix,m.name);
        }
        return s;
    }
    struct Pair {
        public NavMeshAgent a,b;
        public PassengerOutline x,y;
        public string part,zone;
        public int left,right;
        public float score,depth;
    }
    sealed class Pending {
        public PassengerOutline a,b;
        public Shot shot;
    }
    readonly List<Pending> pending=new List<Pending>();
    readonly Pair[] best=new Pair[Slots];
    readonly int[] selected=new int[Slots];
    readonly float[] next=new float[Slots];
    readonly Archive data=new Archive();
    readonly float[] stamps=new float[History];
    int cursor,filled;
    float sampleAt,scanAt;
    bool scan;
    public int Count=>data.shots.Count;
    public int Intersections {get;private set;}
    public int Skipped {get;private set;}
    public void Begin(float now,PassengerOutline[] outlines){
        if(now>=sampleAt){
            sampleAt=now+.0999f;
            stamps[cursor]=now;
            foreach(var shape in outlines)shape?.Remember(cursor,History);
            for(int i=pending.Count-1;i>=0;i--){
                var p=pending[i];
                if(now-p.shot.time>2.001f)pending.RemoveAt(i);
                else AddPose(p,cursor);
            }
            cursor=(cursor+1)%History;
            filled=Mathf.Min(History,filled+1);
        }
        scan=now>=scanAt&&Count<Slots*PerSlot;
        if(scan)Array.Clear(best,0,best.Length);
    }
    void AddPose(Pending p,int index){
        var x=p.a.Pose(index);var y=p.b.Pose(index);
        if(x!=null&&y!=null)p.shot.beforeAfter.Add(new Pose{time=stamps[index],a=(int[])x.Clone(),b=(int[])y.Clone()});
    }
    public void Consider(CrowdManager c,NavMeshAgent a,NavMeshAgent b,PassengerOutline x,PassengerOutline y,
                         int left,int right,float depth,float distance,PassengerOutline.Part part){
        if(!scan||!a||!b||distance>.96f)return;
        bool fixedPair=(!a.enabled||a.isOnOffMeshLink)&&(!b.enabled||b.isOnOffMeshLink);
        if(!fixedPair&&depth<.01f&&distance>(x.Wide||y.Wide?.81f:.62f))return;
        var p=a.transform.position;var q=b.transform.position;
        bool gate=!c.ClearOfGate(p)||!c.ClearOfGate(q);
        bool landing=c.Escalators&&(c.Escalators.NearLanding(p)||c.Escalators.NearLanding(q));
        int slot=fixedPair?0:x.Wide||y.Wide?1:x.Staff||y.Staff?2:gate?3:landing?4:5;
        if(selected[slot]>=PerSlot||c.Seconds<next[slot])return;
        float score=depth*4+1-distance+(fixedPair?.42f:0);
        if(best[slot].score>=score)return;
        best[slot]=new Pair{score=score,a=a,b=b,x=x,y=y,left=left,right=right,depth=depth,
            zone=gate?"gate":landing?"landing":"other",part=part.ToString()};
    }
    static string Mode(NavMeshAgent n)=>!n.enabled?"ride":n.isOnOffMeshLink?"link":n.isStopped?"stop":"free";
    public void End(CrowdManager c){
        if(!scan)return;
        int slot=-1;
        for(int k=0;k<Slots;k++)if(best[k].score>0&&(slot<0||best[k].score>best[slot].score))slot=k;
        if(slot<0)return;
        var l=best[slot];
        float now=c.Seconds;
        scanAt=now+.28f;next[slot]=now+5f;selected[slot]++;
        var tmp=new Mesh();
        try{
            var s=new Shot{time=now,zone=l.zone,part=l.part,depth=l.depth,level=c.Flow.FloorOf(l.a.transform.position.y),
                distance=Vector3.Distance(l.a.transform.position,l.b.transform.position),
                a=CrowdSpacing.Tag(l.left),b=CrowdSpacing.Tag(l.right),modeA=Mode(l.a),modeB=Mode(l.b),
                first=Capture(l.a,tmp),second=Capture(l.b,tmp)};
            if(s.first.world.Count==0||s.second.world.Count==0){Skipped++;return;}
            Inspect(s);
            if(s.hits.Count>0)Intersections++;
            s.first.world=s.second.world=null;
            data.shots.Add(s);
            var watch=new Pending{a=l.x,b=l.y,shot=s};
            for(int j=filled;j>0;j--)AddPose(watch,(cursor+History-j)%History);
            pending.Add(watch);
        }catch(Exception e){
            Skipped++;
            Debug.LogWarning("姿态采集失败，继续演练。"+e.Message);
        }finally{UnityEngine.Object.Destroy(tmp);}
    }
    internal string Export()=>JsonUtility.ToJson(data);
}

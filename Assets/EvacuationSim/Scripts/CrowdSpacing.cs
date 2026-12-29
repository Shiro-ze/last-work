using UnityEngine;
using UnityEngine.AI;

// 先用 Unity 的局部避让处理常规人流，再在导航面上消除残余穿插。
// 只修正处于行走面的代理。乘梯、跨连接和救援人员只作为占位者。
[DefaultExecutionOrder(-80)]
public sealed class CrowdSpacing : MonoBehaviour
{
    CrowdManager crowd;
    struct Body
    {
        public Vector3 p;
        public NavMeshAgent nav;
        public bool walking;
        public int id;
    }
    Body[] bodies;
    public void Init(CrowdManager owner)
    {
        crowd=owner;
        bodies=new Body[owner.TotalCrowd];
    }

    // 只限制造成进一步挤入的水平分量，允许侧移和退出。沿运行扶梯则保持原轴线。
    internal static void LimitStep(CrowdManager c,Vector3 p,ref Vector3 step,bool onRun)
    {
        if(!c.AlarmTriggered||!c.Flow.PlayerPresent||c.Flow.PlayerArrived)return;
        foreach(var a in c.ActiveAgents){
            Vector3 diff=a.transform.position-p;
            if(diff.sqrMagnitude>1.6f||Mathf.Abs(diff.y)>.84f)continue;
            diff.y=0;
            float d=diff.magnitude;
            if(d<.0001f)continue;
            var axis=diff/d;
            float inward=Vector3.Dot(step,axis);
            float permitted=Mathf.Max(0,d-.56f);
            if(inward<=permitted)continue;
            if(onRun){step*=permitted/inward;continue;}
            step-=axis*(inward-permitted);
        }
    }

    // 在导航面内给玩家留出位置，头对头时加入侧向让行，避免双方相互顶住。
    static void YieldToPlayer(ref Body body,Vector3 player)
    {
        var offset=body.p-player;
        if(offset.sqrMagnitude>1.1f||Mathf.Abs(offset.y)>.84f)return;
        offset.y=0;
        float dist=offset.magnitude;
        if(dist>=.83f)return;
        var normal=dist>.001f?offset/dist:Vector3.right;
        var side=Vector3.Cross(Vector3.up,normal);
        float shift=Mathf.Min(Mathf.Max(.69f-dist,0),Time.deltaTime*3.5f);
        if(dist<.47f)shift=Mathf.Max(shift,.47f-dist);
        float slide=Mathf.Clamp01((.83f-dist)*4)*Time.deltaTime*.91f;
        Move(ref body,normal*shift+side*slide);
    }

    void Update()
    {
        if(!crowd||!crowd.AlarmTriggered||crowd.Flow.IsFinished||crowd.PastLimit||Time.timeScale==0)return;
        var agents=crowd.ActiveAgents;
        int count=agents.Count;
        if(count==0)return;
        var f=crowd.Flow;
        bool active=f.PlayerPresent&&!f.PlayerArrived&&f.player;
        Vector3 player=active?f.player.transform.position:Vector3.zero;
        // 按横向位置排序，只比较邻近的人，复用本轮缓冲区。
        for(int i=0;i<count;i++){
            var a=agents[i];
            var nav=a.Navigation;
            var body=new Body{nav=nav,p=nav.transform.position,id=a.Id,
                walking=nav.isActiveAndEnabled&&nav.isOnNavMesh&&!nav.isOnOffMeshLink};
            if(active&&body.walking)YieldToPlayer(ref body,player);
            int j=i;
            while(j>0&&bodies[j-1].p.x>body.p.x){bodies[j]=bodies[j-1];j--;}
            bodies[j]=body;
        }

        float step=Mathf.Min(.16f,Time.deltaTime*2.2f);
        for(int pass=0;pass<3;pass++){
            bool contact=false;
            for(int i=0;i<count-1;i++)
            for(int j=i+1;j<count;j++){
                ref Body a=ref bodies[i];
                ref Body b=ref bodies[j];
                // 行走者保留少量避让余量，固定占位者按完整半径保护。
                float gap=a.walking&&b.walking ? .57f : .63f;
                Vector3 delta=b.p-a.p;
                if(delta.x>1.13f)break;
                if((!a.walking&&!b.walking)||delta.sqrMagnitude>=gap*gap)continue;
                float need=gap-delta.magnitude;
                if(need<.002f)continue;
                delta.y=0;
                Vector3 axis=delta.sqrMagnitude<.00001f?
                    ((a.id+b.id)%2==0?Vector3.right:Vector3.forward):delta.normalized;
                var shift=axis*(a.walking&&b.walking?Mathf.Min(step,need*.51f):Mathf.Min(Mathf.Max(step,.095f),need));
                if(a.walking)Move(ref a,-shift);
                if(b.walking)Move(ref b,shift);
                contact=true;
            }
            if(!contact)break;
        }
    }

    // NPC 间距修正和登梯交接可能发生在同一帧，记录轨迹前再检查一次玩家空间。
    void LateUpdate()
    {
        if(!crowd||!crowd.AlarmTriggered||crowd.PastLimit||Time.timeScale==0)return;
        var f=crowd.Flow;
        if(f.IsFinished)return;
        // 动画接管梯段位移后再做一次近距检查。只让仍在导航面上的一侧修正，
        // 不拖动正在乘梯、受助或穿越闸机连接的角色。
        var list=crowd.ActiveAgents;
        // 快照复用前一阶段的缓冲，避免对每一对乘客反复读取 Transform。
        int count=list.Count;
        for(int i=0;i<count;i++)bodies[i].p=list[i].Navigation.transform.position;
        for(int i=0;i<count;i++){
            var a=list[i];var n=a.Navigation;
            if(!n.isActiveAndEnabled||!n.isOnNavMesh||n.isOnOffMeshLink)continue;
            Vector3 here=bodies[i].p;
            for(int k=0;k<count;k++){
                if(i==k)continue;
                Vector3 diff=here-bodies[k].p;
                if(diff.sqrMagnitude>=.46f*.46f)continue;
                var b=list[k];
                diff.y=0;
                float dist=diff.magnitude;
                Vector3 away=dist>.01f?diff/dist:(a.Id<b.Id?Vector3.left:Vector3.right);
                var other=b.Navigation;
                bool fixedPath=!other.enabled||other.isOnNavMesh&&other.isOnOffMeshLink;
                float max=fixedPath?.30f:.14f;
                float shift=Mathf.Min(max,(.48f-dist)*(fixedPath?1:.55f));
                var before=n.nextPosition;
                n.Move(away*shift);
                if(fixedPath&&(n.nextPosition-before).sqrMagnitude<shift*shift*.16f)
                    n.Move(Vector3.Cross(Vector3.up,away)*(a.Id%2==0?shift:-shift));
                here=bodies[i].p=n.nextPosition;
            }
        }
        if(!f.PlayerPresent||f.PlayerArrived)return;
        var p=f.player.transform.position;
        foreach(var a in crowd.ActiveAgents){
            var n=a.Navigation;
            if(!n.isActiveAndEnabled||!n.isOnNavMesh||n.isOnOffMeshLink)continue;
            var b=new Body{nav=n,p=n.transform.position};
            if((b.p-p).sqrMagnitude<.53f*.53f)YieldToPlayer(ref b,p);
        }
    }

    static void Move(ref Body b,Vector3 delta)
    {
        if(b.nav.isOnOffMeshLink)return;
        b.nav.Move(delta);
        b.p=b.nav.nextPosition;
    }
}

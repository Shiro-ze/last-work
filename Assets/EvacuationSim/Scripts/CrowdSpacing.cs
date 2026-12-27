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

    void Update()
    {
        if(!crowd||!crowd.AlarmTriggered||crowd.Flow.IsFinished||crowd.PastLimit||Time.timeScale==0)return;
        var agents=crowd.ActiveAgents;
        int count=agents.Count;
        if(count<2)return;
        // 按横向位置排序，只比较邻近的人，复用本轮缓冲区。
        for(int i=0;i<count;i++){
            var a=agents[i];
            var nav=a.Navigation;
            var body=new Body{nav=nav,p=nav.transform.position,id=a.Id,
                walking=nav.isActiveAndEnabled&&nav.isOnNavMesh&&!nav.isOnOffMeshLink};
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
                var shift=axis*Mathf.Min(step,need*(a.walking&&b.walking ? .51f : 1f));
                if(a.walking)Move(ref a,-shift);
                if(b.walking)Move(ref b,shift);
                contact=true;
            }
            if(!contact)break;
        }
    }

    static void Move(ref Body b,Vector3 delta)
    {
        if(b.nav.isOnOffMeshLink)return;
        b.nav.Move(delta);
        b.p=b.nav.nextPosition;
    }
}

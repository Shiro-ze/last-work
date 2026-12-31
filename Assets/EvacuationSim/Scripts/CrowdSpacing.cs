using UnityEngine;
using UnityEngine.AI;

// 步行代理用导航网格约束位移，乘梯、救援中和正在通过连接段的角色只占位。
// 主动避让在 Update 进行，设备交接与玩家输入结束后，再处理残余接触。
[DefaultExecutionOrder(-80)]
public sealed class CrowdSpacing : MonoBehaviour
{
    CrowdManager crowd;
    PassengerOutline[] outlines;
    ResponseCorridor corridor;
    internal int RigCount {get;private set;}
    internal int Corrections {get;private set;}
    internal int YieldCount=>corridor.Count;
    internal float YieldMetres=>corridor.Metres;
    internal int[] Residual {get;}=new int[7];
    internal int DeepContacts {get;private set;}
    internal float Peak {get;private set;}
    readonly System.Text.StringBuilder details=new System.Text.StringBuilder(
        "time_s,id_a,id_b,part,depth_m,x_a,y_a,z_a,x_b,y_b,z_b,mobile_a,mobile_b,level,zone\n");
    internal const int DetailLimit=4000;
    internal string Details=>details.ToString();
    internal readonly MeshReview Review=new MeshReview();
    internal static string Tag(int id)=>id==-100?"PC":id<0?"STAFF_"+(-id):"NPC_"+id;
    struct Body {
        public Vector3 p;
        public NavMeshAgent nav;
        public int id;
        public float radius;
        public bool mobile,approachingAid;
        public PassengerOutline outline;
    }
    Body[] bodies;
    public void Init(CrowdManager owner){
        crowd=owner;
        bodies=new Body[owner.TotalCrowd+owner.Response.workers.Count+1];
        outlines=new PassengerOutline[GameSettings.Count+GameSettings.Support.Staff+1];
        corridor=new ResponseCorridor(owner);
        foreach(var a in owner.ActiveAgents){
            var shape=new PassengerOutline(a.Navigation.transform,owner.Response.Get(a.Id).role);
            outlines[a.Id]=shape;
            if(shape.Rigged)RigCount++;
        }
        foreach(var w in owner.Response.workers){
            var shape=new PassengerOutline(w.nav.transform,StationResponse.Role.Public,staff:true);
            outlines[GameSettings.Count+w.id-1]=shape;
            if(shape.Rigged)RigCount++;
        }
        if(owner.Flow.player)outlines[outlines.Length-1]=new PassengerOutline(owner.Flow.player.transform,StationResponse.Role.Public,true);
    }

    // 沿接近方向限制玩家的本次位移，保留横向退出的分量。
    static void Limit(Vector3 p,ref Vector3 step,bool onRun,Vector3 other,float gap){
        Vector3 diff=other-p;
        if(diff.sqrMagnitude>1.96f||Mathf.Abs(diff.y)>.85f)return;
        diff.y=0;
        float d=diff.magnitude;
        if(d<.0001f)return;
        var axis=diff/d;
        float inward=Vector3.Dot(step,axis);
        float permitted=Mathf.Max(0,d-gap);
        if(inward<=permitted)return;
        if(onRun)step*=permitted/inward;
        else step-=axis*(inward-permitted);
    }
    internal static void LimitStep(CrowdManager c,Vector3 p,ref Vector3 step,bool onRun){
        if(!c.AlarmTriggered||!c.Flow.PlayerPresent||c.Flow.PlayerArrived)return;
        var list=c.ActiveAgents;
        for(int i=0;i<list.Count;i++){
            var a=list[i];
            Limit(p,ref step,onRun,a.transform.position,(onRun||!a.Navigation.enabled?.38f:.285f)+a.Navigation.radius);
        }
        foreach(var w in c.Response.workers)if(!w.Safe)Limit(p,ref step,onRun,w.nav.transform.position,.605f);
    }

    void Move(ref Body b,Vector3 delta){
        if(!b.mobile)return;
        if(b.nav.isOnOffMeshLink){b.mobile=false;return;}
        b.nav.Move(delta);
        // 边界和两人间距必须在同一轮求解，末帧才夹回边界会把人重新推到一起。
        crowd.Passage.ClearEdges(b.nav);
        if(crowd.OpenEscalators>0)crowd.Escalators.ProtectLanding(b.nav);
        b.p=b.nav.nextPosition;
    }
    void YieldToPlayer(ref Body b,Vector3 player){
        Vector3 offset=b.p-player;
        if(offset.sqrMagnitude>1.1f||Mathf.Abs(offset.y)>.84f)return;
        offset.y=0;
        float dist=offset.magnitude;
        if(dist>=.83f)return;
        var normal=dist>.001f?offset/dist:Vector3.right;
        float shift=Mathf.Min(Mathf.Max(.69f-dist,0),Time.deltaTime*3.5f);
        if(dist<.47f)shift=Mathf.Max(shift,.47f-dist);
        float slide=Mathf.Clamp01((.83f-dist)*4)*Time.deltaTime*.91f;
        Move(ref b,normal*shift+Vector3.Cross(Vector3.up,normal)*slide);
    }

    void Add(int index,NavMeshAgent n,int id,bool fixedBody){
        bodies[index]=new Body{nav=n,id=id,p=n.transform.position,radius=n.radius,
            outline=outlines[id<0?GameSettings.Count-id-1:id],
            mobile=!fixedBody&&n.isActiveAndEnabled&&n.isOnNavMesh&&!n.isOnOffMeshLink};
    }
    // 小规模人群直接按横坐标排序，重复使用本轮的数组。
    void Sort(int count){
        for(int i=1;i<count;i++){
            var b=bodies[i];int j=i;
            while(j>0&&bodies[j-1].p.x>b.p.x){bodies[j]=bodies[j-1];j--;}
            bodies[j]=b;
        }
    }

    // 借用沿边界切向的空间，在拥挤的闸机和平台边缘让开正在通行的人。
    void Separate(ref Body b,Vector3 axis,float need,bool fixedOther){
        var before=b.p;
        Move(ref b,axis*need);
        float obtained=Vector3.Dot(b.p-before,axis);
        if(obtained>=need*.3f||need<.025f||!b.mobile)return;
        if(!fixedOther&&crowd.ClearOfGate(b.p))return;
        Vector3 tangent=Vector3.Cross(Vector3.up,axis);
        if((b.id&1)==0)tangent=-tangent;
        float shift=Mathf.Min(.11f,need);
        Move(ref b,tangent*shift);
        if((b.p-before).sqrMagnitude<.08f*shift*shift)Move(ref b,-tangent*shift);
    }
    // 队列受到两侧栏杆限制时，沿两人中心连线推开可能完全无效。
    // 在可达的短步中选取能减少最深局部交叠、同时保留周围人净距的方向。
    float Discomfort(int index,int count,Vector3 p){
        ref Body a=ref bodies[index];
        float worst=0;
        for(int j=0;j<count;j++){
            if(j==index)continue;
            ref Body b=ref bodies[j];
            var d=b.p-p;
            if(d.sqrMagnitude>1.44f||Mathf.Abs(d.y)>.85f)continue;
            float clearance=Clearance(a,b);
            float cost=Mathf.Max(a.outline.Contact(b.outline,d,out _),clearance-d.magnitude);
            cost+=Mathf.Max(0,.43f-d.magnitude)*3f;
            worst=Mathf.Max(worst,cost);
        }
        return worst;
    }
    // 同行中的站务背心有硬边，携物者转向需要额外余量。普通乘客不增加导航半径。
    static float Clearance(Body a,Body b){
        // 站务逆行时，窄道两侧的可行中心线有时仅相距 0.59 米。
        // 让行中的两列按实际肩、背心、足部和器具包络求解，避免仅因额外舒适余量互锁。
        if(a.approachingAid||b.approachingAid)return .565f;
        bool staff=a.outline.Staff||b.outline.Staff;
        float minimum=staff?.655f:.565f;
        if(a.outline.Wide||b.outline.Wide)minimum+=a.outline.Turning||b.outline.Turning?.12f:.075f;
        return minimum;
    }
    void Ease(int index,int count){
        ref Body a=ref bodies[index];
        if(!a.mobile||a.nav.isOnOffMeshLink)return;
        float best=Discomfort(index,count,a.p);
        if(best<=.014f)return;
        float radius=Mathf.Min(.059f,best+.004f);
        Vector3 shift=Vector3.zero;
        for(int k=0;k<8;k++){
            var delta=new Vector3(Mathf.Cos(k*Mathf.PI/4),0,Mathf.Sin(k*Mathf.PI/4))*radius;
            if(a.nav.Raycast(a.p+delta,out var wall))continue;
            float score=Discomfort(index,count,a.p+delta);
            if(score<best-.001f){best=score;shift=delta;}
        }
        if(shift.sqrMagnitude>0)Move(ref a,shift);
    }
    void EasePairs(int count){
        for(int i=0;i<count-1;i++)for(int j=i+1;j<count;j++){
            var a=bodies[i];var b=bodies[j];
            if(!a.mobile&&!b.mobile)continue;
            var d=b.p-a.p;
            if(d.sqrMagnitude>1.44f||(d.sqrMagnitude>.29f&&a.outline.Contact(b.outline,d,out _)<=.018f))continue;
            Ease(i,count);Ease(j,count);
            if((bodies[i].p-bodies[j].p).sqrMagnitude<.1764f){Ease(i,count);Ease(j,count);}
        }
    }
    void Solve(bool final){
        if(crowd==null||!crowd.AlarmTriggered||crowd.Flow.IsFinished||crowd.PastLimit||Time.timeScale==0)return;
        if(!final)crowd.Passage.Step();
        var agents=crowd.ActiveAgents;
        if(!final&&crowd.Response.Enabled)corridor.OpenLane();
        int count=0;
        for(int i=0;i<agents.Count;i++){
            var a=agents[i];
            if(!final&&crowd.Response.Enabled)corridor.Step(a);
            Add(count++,a.Navigation,a.Id,a.State=="help");
        }
        foreach(var w in crowd.Response.workers)if(!w.Safe){
            Add(count,w.nav,-w.id,false);
            bodies[count].approachingAid=corridor.NeedsLane(w);
            count++;
        }
        var f=crowd.Flow;
        if(f.PlayerPresent&&!f.PlayerArrived&&f.player){
            Vector3 p=f.player.transform.position;
            if(!final)for(int i=0;i<count;i++)if(bodies[i].mobile)YieldToPlayer(ref bodies[i],p);
            bodies[count++]=new Body{p=p,id=-100,radius=.31f,outline=outlines[outlines.Length-1]};
        }
        if(count==0)return;
        // 动画采样在 LateUpdate 中进行，避免每轮迭代反复访问骨骼。
        if(final)for(int i=0;i<count;i++){
            var shape=bodies[i].outline;
            if(shape.Rigged){
                float nearest=1.44f;
                for(int j=0;j<count;j++)if(i!=j){
                    var delta=bodies[j].p-bodies[i].p;
                    if(Mathf.Abs(delta.x)<1.2f)nearest=Mathf.Min(nearest,delta.sqrMagnitude);
                }
                var n=bodies[i].nav;
                if(!bodies[i].mobile||!crowd.ClearOfGate(bodies[i].p)||
                    (crowd.OpenEscalators>0&&crowd.Escalators.ProtectLanding(n)))nearest=0;
                if(bodies[i].mobile)bodies[i].p=n.nextPosition;
                shape.Fold(Mathf.Sqrt(nearest));
            }
            shape.Sample();
        }
        float step=Mathf.Min(.16f,Time.deltaTime*2.2f);
        for(int pass=0;pass<(final?12:3);pass++){
            bool contact=false;
            Sort(count);
            for(int i=0;i<count-1;i++)
            for(int j=i+1;j<count;j++){
                ref Body a=ref bodies[i];
                ref Body b=ref bodies[j];
                var delta=b.p-a.p;
                if(delta.x>1.36f)break;
                if((!a.mobile&&!b.mobile)||Mathf.Abs(delta.y)>.85f)continue;
                bool both=a.mobile&&b.mobile;
                // 在网格连接上不能横移的角色需要额外空间，给下一帧跨过入口留出余量。
                float gap=Mathf.Max(Clearance(a,b),a.radius+b.radius-(both?(final?.09f:.06f):0f));
                if(!both)gap=Mathf.Max(gap,.68f);
                // 更新前按相对速度预留一个时间步，仅为正在相向接近的角色提前制动。
                if(!final&&both&&pass==0&&delta.sqrMagnitude<1f){
                    var closing=Vector3.Dot(a.nav.velocity-b.nav.velocity,delta.normalized);
                    gap+=Mathf.Clamp(closing*Time.deltaTime,0,.054f);
                }
                if(delta.sqrMagnitude>gap*gap&&(!final||pass>2||delta.sqrMagnitude>1.85f))continue;
                Vector3 relative=delta;
                delta.y=0;
                float d=delta.magnitude;
                float need=relative.sqrMagnitude<=gap*gap?gap-d:0;
                if(final&&pass<3){
                    float overlap=a.outline.Contact(b.outline,relative,out _);
                    if(overlap>.004f&&overlap>need){
                        need=Mathf.Max(need,Mathf.Min(.073f,overlap+.019f));
                        if(pass==0)Corrections++;
                    }
                }
                if(need<.002f)continue;
                if(pass>=6){
                    // 最后一组迭代只修复净距不足的人员对，逐步减小步幅，避免把压力反复传给邻居。
                    if(d>.48f)continue;
                    need=Mathf.Min(need,.50f-d);
                }
                var axis=d<.001f?((a.id+b.id)%2==0?Vector3.right:Vector3.forward):delta/d;
                float shift=both?Mathf.Min(final?.12f:step,need*.51f):Mathf.Min(final?.26f:Mathf.Max(.095f,step),need);
                if(pass>=6&&pass<9&&both&&d<.48f){
                    // 在机柜前沿能向前的距离有限，沿柜面分开仍过近的人员。
                    if(!crowd.ClearOfGate(a.p)||!crowd.ClearOfGate(b.p)){
                        float side=Mathf.Sign(delta.x)*Mathf.Min(.052f,(.50f-d)*.4f);
                        Move(ref a,Vector3.left*side);
                        Move(ref b,Vector3.right*side);
                        contact=true;continue;
                    }
                }
                if(a.mobile)Separate(ref a,-axis,shift,!both);
                if(b.mobile)Separate(ref b,axis,shift,!both);
                contact=true;
            }
            if(!contact)break;
        }
        if(final){
            for(int i=0;i<count;i++)if(bodies[i].mobile){
                var nav=bodies[i].nav;
                crowd.Passage.ClearEdges(nav);
                if(crowd.OpenEscalators>0)crowd.Escalators.ProtectLanding(nav);
                bodies[i].p=nav.nextPosition;
            }
            EasePairs(count);
            Measure(count);
        }
    }
    // 按每对角色每帧记一次。区分轻微接触与超过五厘米的局部交叠。
    void Measure(int count){
        Sort(count);
        bool trace=GameSettings.Trace;
        if(trace)Review.Begin(crowd.Seconds,outlines);
        for(int i=0;i<count-1;i++)for(int j=i+1;j<count;j++){
            var delta=bodies[j].p-bodies[i].p;
            if(delta.x>1.36f)break;
            float depth=bodies[i].outline.Contact(bodies[j].outline,delta,out var part);
            if(trace&&delta.sqrMagnitude<.93f){
                ref var first=ref bodies[i];ref var second=ref bodies[j];
                Review.Consider(crowd,first.nav,second.nav,first.outline,second.outline,first.id,second.id,depth,delta.magnitude,part);
            }
            if(depth<=.01f)continue;
            Residual[(int)part]++;
            if(depth>.05f){
                DeepContacts++;
                if(GameSettings.Trace&&DeepContacts<=DetailLimit){
                    var a=bodies[i];var b=bodies[j];
                    details.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
                        "{0:F3},{1},{2},{3},{4:F4},{5:F2},{6:F2},{7:F2},{8:F2},{9:F2},{10:F2},{11},{12},{13},{14}\n",
                        crowd.Seconds,Tag(a.id),Tag(b.id),part,depth,a.p.x,a.p.y,a.p.z,b.p.x,b.p.y,b.p.z,a.mobile,b.mobile,crowd.Flow.FloorOf(a.p.y),
                        !crowd.ClearOfGate(a.p)||!crowd.ClearOfGate(b.p)?"gate":
                        crowd.Escalators&&(crowd.Escalators.NearLanding(a.p)||crowd.Escalators.NearLanding(b.p))?"landing":"other");
                }
            }
            Peak=Mathf.Max(Peak,depth);
        }
        if(trace)Review.End(crowd);
    }
    void Update(){
        if(outlines==null)return;
        if(Time.timeScale>0)foreach(var shape in outlines)shape?.Restore();
        Solve(false);
    }
    void LateUpdate(){Solve(true);}
}
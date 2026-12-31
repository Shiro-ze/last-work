using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// 同一条闸道只有一个通行名额。两端按位置和等待时间选人，通道内的人员先清空。
// 入口外仍由 NavMesh 避让，连接段内由本类沿中心线移动。站务、乘客共用同一登记表。
internal sealed class PassageControl
{
    sealed class Ticket {
        public NavMeshAgent nav;
        public Lane lane;
        public bool held,crossing;
        public float since,sign;
        public Vector3 start,end;
        public void Release(){
            if(lane!=null&&lane.owner==this)lane.owner=null;
            if(nav&&nav.isActiveAndEnabled&&nav.isOnNavMesh){
                if(held)nav.isStopped=false;
                if(crossing)nav.updatePosition=nav.updateRotation=true;
            }
            held=crossing=false;lane=null;
        }
    }
    sealed class Lane {
        public Vector3 center;
        public int area;
        public Ticket owner,candidate;
        public NavMeshAgent departing;
        public Vector3 tail;
        public float ready,lease,rank,stillSince;
        public Vector3 anchor;
        public bool player;
    }
    readonly CrowdManager c;
    readonly FareGateRow[] rows;
    readonly Dictionary<FareGateRow,Lane[]> lines=new Dictionary<FareGateRow,Lane[]>();
    readonly List<Lane> lanes=new List<Lane>();
    readonly Dictionary<NavMeshAgent,Ticket> people=new Dictionary<NavMeshAgent,Ticket>();
    internal int Trips {get;private set;}
    internal int Holds {get;private set;}
    internal int PlayerBlocks {get;private set;}
    internal PassageControl(CrowdManager crowd){
        c=crowd;
        rows=Object.FindObjectsOfType<FareGateRow>();
        foreach(var row in rows){
            var line=new Lane[row.Count];
            for(int j=0;j<row.Count;j++){
                var lane=new Lane{center=row.Center(j-row.halfCount),area=FareGateRow.FirstLaneArea+j%FareGateRow.LaneGroups};
                lanes.Add(lane);line[j]=lane;
            }
            lines[row]=line;
        }
        foreach(var a in c.ActiveAgents)Register(a.Navigation,a.Id);
        foreach(var w in c.Response.workers)Register(w.nav);
    }
    void Register(NavMeshAgent n,int id=-1){
        Configure(n,id);
        people[n]=new Ticket{nav=n};
    }
    internal void Configure(NavMeshAgent n,int id){
        if(id>=0&&c.TotalCrowd>=40){
            // 不修改站务的最短接应路径。优先车道被占时，其他车道依旧可达。
            for(int i=0;i<FareGateRow.LaneGroups;i++)
                n.SetAreaCost(FareGateRow.FirstLaneArea+i,id%FareGateRow.LaneGroups==i?1f:2.6f);
        }
        n.autoTraverseOffMeshLink=false;
    }
    // 两个人可能从同一侧斜向争用闸道，队首和等候者互相阻挡。
    // 确认长期没有位移后，取消原来的分组偏好并提高当前道的寻路代价。
    // 避让不改变开放出口、人员协助资格和倒计时，也不传送已在通道中的乘客。
    internal void Reselect(NavMeshAgent n,int id){
        if(!n.hasPath||n.isStopped||n.isOnOffMeshLink||n.pathPending||GameSettings.Mask==0)return;
        var link=n.nextOffMeshLinkData;
        if(!link.valid||(link.startPos-n.transform.position).sqrMagnitude>9f)return;
        var lane=Find((link.startPos+link.endPos)*.5f);
        if(lane==null)return;
        if(people.TryGetValue(n,out var ticket))ticket.Release();
        for(int i=0;i<FareGateRow.LaneGroups;i++){
            int area=FareGateRow.FirstLaneArea+i;
            n.SetAreaCost(area,area==lane.area?4.5f:1f);
        }
        c.Log.LogEvent("gate_reselect",id);
    }
    internal bool Controlled(NavMeshAgent n,out bool crossing){
        crossing=false;
        if(!people.TryGetValue(n,out var t))return false;
        crossing=t.crossing;
        return t.held||crossing;
    }
    Lane Find(Vector3 mid){
        foreach(var row in rows){
            var diff=mid-row.transform.position;
            if(Mathf.Abs(diff.y)>.85f||Mathf.Abs(diff.z)>.55f)continue;
            int j=Mathf.RoundToInt(diff.x/FareGateRow.Pitch)+row.halfCount;
            if(j>=0&&j<row.Count)return lines[row][j];
        }
        return null;
    }
    void Request(Ticket t,float now){
        var n=t.nav;
        if(!n||!n.isActiveAndEnabled||!n.isOnNavMesh){t.Release();return;}
        bool on=n.isOnOffMeshLink;
        if(t.crossing&&on)return;
        if(t.crossing)t.Release();
        if(!on&&(n.pathPending||!n.hasPath||n.isStopped&&!t.held)){t.Release();return;}
        var link=on?n.currentOffMeshLinkData:n.nextOffMeshLinkData;
        if(!link.valid||Mathf.Abs(link.endPos.y-link.startPos.y)>.45f||
            (!on&&(link.startPos-n.transform.position).sqrMagnitude>1.69f)){
            t.Release();return;
        }
        var lane=Find((link.startPos+link.endPos)*.5f);
        if(lane==null){t.Release();return;}
        if(t.lane!=lane){t.Release();t.since=now;t.lane=lane;}
        t.start=link.startPos;t.end=link.endPos;
        t.sign=Mathf.Sign(t.end.z-t.start.z);
        float d=Vector3.Distance(t.start,n.transform.position);
        // 接近队首的先走。等待时间的加权有上限，防止隔着整排人员占用闸道。
        float rank=on?-1000:d-Mathf.Min(.28f,(now-t.since)*.12f);
        if(lane.candidate==null||rank<lane.rank){lane.candidate=t;lane.rank=rank;}
    }
    // 玩家进入制动区后占用闸道。持续静止才允许暂停连接，正常走动时保留玩家引导线。
    internal void Step(){
        float now=c.Seconds;
        var f=c.Flow;
        bool has=f.PlayerPresent&&!f.PlayerArrived&&f.player;
        Vector3 pc=has?f.player.transform.position:Vector3.zero;
        foreach(var l in lanes){
            l.candidate=null;
            var v=pc-l.center;
            if(!l.player||(pc-l.anchor).sqrMagnitude>.04f){
                l.anchor=pc;l.stillSince=now;
            }
            l.player=has&&Mathf.Abs(v.y)<.85f&&Mathf.Abs(v.x)<.82f&&Mathf.Abs(v.z)<FareGateRow.Approach+.78f;
        }
        foreach(var t in people.Values)Request(t,now);
        foreach(var lane in lanes){
            var t=lane.owner;
            if(t!=null&&!t.crossing&&!t.nav.isOnOffMeshLink&&(now>lane.lease||lane.player||
                (lane.candidate!=null&&lane.candidate.nav.isOnOffMeshLink)))lane.owner=null;
            // 离闸人员的尾部仍在出口时，后车按实时位置等待。对向已上连接者优先清空。
            var outNav=lane.departing;
            if(outNav&&(!outNav.isActiveAndEnabled||(outNav.transform.position-lane.tail).sqrMagnitude>.81f))
                lane.departing=null;
            if(lane.owner==null&&!lane.player&&lane.candidate!=null&&now>=lane.ready&&
                (!lane.departing||lane.candidate.nav.isOnOffMeshLink||now>lane.ready+1.1f)){
                lane.owner=lane.candidate;lane.lease=now+1.8f;
            }
        }
        foreach(var t in people.Values){
            Lane lane=t.lane;
            if(lane==null)continue;
            var n=t.nav;
            if(lane.owner!=t){
                if(!t.held){n.isStopped=true;t.held=true;Holds++;}
                if(!n.isOnOffMeshLink){
                    var p=n.transform.position;
                    float gap=(t.start.z-p.z)*t.sign;
                    if(gap<.68f&&Mathf.Abs(p.x-t.start.x)<.78f)
                        n.Move(Vector3.back*(t.sign*Mathf.Min(.68f-gap,Time.deltaTime*1.75f)));
                }
                continue;
            }
            if(t.held){n.isStopped=false;t.held=false;}
            if(!n.isOnOffMeshLink)continue;
            if(!t.crossing){
                t.crossing=true;n.updatePosition=false;n.updateRotation=false;
            }
            var tr=n.transform;
            Vector3 dest=t.end,p0=tr.position;
            // 先在机柜外对正，轮椅转向和拉杆箱扫过范围不得切入柜角。
            if(Mathf.Abs(p0.x-t.start.x)>.025f){
                dest=new Vector3(t.start.x,t.start.y,p0.z);
                // 横移前若扶梯已有人抵达，先在柜角外沿行进方向错开。
                // 留出机柜半深、轮椅前缘与转向余量，禁止斜穿机柜。
                foreach(var passenger in c.ActiveAgents){
                    if(passenger.Navigation.enabled)continue;
                    var rider=passenger.transform.position;
                    if(Mathf.Abs(rider.y-p0.y)>.65f||Mathf.Abs(rider.z-p0.z)>1f)continue;
                    float x=Mathf.Clamp(rider.x,Mathf.Min(p0.x,dest.x),Mathf.Max(p0.x,dest.x));
                    if(Mathf.Abs(x-rider.x)>.64f)continue;
                    float room=(lane.center.z-p0.z)*t.sign-(n.radius>.36f?1.22f:1.13f);
                    float gap=n.radius>.36f||passenger.Navigation.radius>.36f?.86f:.73f;
                    float forward=Mathf.Min(room,gap-(p0.z-rider.z)*t.sign);
                    if(forward>.012f){
                        dest=p0+Vector3.forward*(t.sign*forward);break;
                    }
                }
            }
            tr.rotation=Quaternion.RotateTowards(tr.rotation,Quaternion.LookRotation(Vector3.forward*t.sign),540f*Time.deltaTime);
            if(n.radius>.36f&&Vector3.Dot(tr.forward,Vector3.forward*t.sign)<.97f)continue;
            float metres=Mathf.Max(.5f,n.speed)*Time.deltaTime;
            Vector3 next=Vector3.MoveTowards(p0,dest,metres);
            if(has&&(pc-next).sqrMagnitude<.49f&&(pc-next).sqrMagnitude<(pc-p0).sqrMagnitude){
                PlayerBlocks++;continue;
            }
            tr.position=next;
            if((tr.position-t.end).sqrMagnitude>.0004f)continue;
            n.CompleteOffMeshLink();
            lane.departing=n;lane.tail=t.end;
            t.Release();lane.ready=now+.12f;Trips++;
        }
    }
    // 不把进站者推入机柜前角。通道内的代理仅由通行名额控制。
    internal void ClearEdges(NavMeshAgent n){
        if(!n.isActiveAndEnabled||!n.isOnNavMesh||n.isOnOffMeshLink)return;
        var p=n.nextPosition;
        foreach(var r in rows){
            var d=p-r.transform.position;
            if(Mathf.Abs(d.y)>.64f||Mathf.Abs(d.z)>1.35f||Mathf.Abs(d.x)>r.Edge)continue;
            // 在通道中线可向前留出缓冲，离开中线则按机柜端角的包络限制纵向位移。
            float offset=Mathf.Abs(d.x-Mathf.Round(d.x/FareGateRow.Pitch)*FareGateRow.Pitch);
            float margin=n.radius>.36f?1.23f:Mathf.Lerp(.81f,1.10f,Mathf.InverseLerp(.22f,.48f,offset));
            if(Mathf.Abs(d.z)<margin)
                n.Move(Vector3.forward*(Mathf.Sign(d.z)*(margin-Mathf.Abs(d.z))));
        }
    }
    internal void GuardPlayer(Vector3 p,ref Vector3 delta){
        foreach(var row in rows){
            Vector3 local=p-row.transform.position;
            if(Mathf.Abs(local.y)>.85f||Mathf.Abs(local.z)>2.1f)continue;
            int j=Mathf.RoundToInt((local.x+delta.x)/FareGateRow.Pitch)+row.halfCount;
            if(j<0||j>=row.Count)continue;
            var lane=lines[row][j];
            var d=p-lane.center;
            if(lane.owner!=null&&lane.owner.crossing&&Mathf.Abs(d.z+delta.z)<FareGateRow.Approach+.73f&&
                Mathf.Abs(d.x+delta.x)<.78f){
                if(Mathf.Abs(d.z+delta.z)<Mathf.Abs(d.z))delta.z=0;
                if(Mathf.Abs(d.x+delta.x)<Mathf.Abs(d.x))delta.x=0;
                PlayerBlocks++;
            }
            if(Mathf.Abs(d.z+delta.z)<.98f){
                float x=d.x+delta.x;
                if(Mathf.Abs(x)>.36f&&Mathf.Abs(x)>Mathf.Abs(d.x))delta.x=0;
                if(Mathf.Abs(d.x+delta.x)>.40f&&Mathf.Abs(d.z+delta.z)<Mathf.Abs(d.z))delta.z=0;
            }
        }
    }
    // 上平台与闸机共用过渡区时，预留队首斜向对正的扫过范围。
    // 仅在队首先到、仍在向闸内移动时短时让行，过了对正区立即释放。
    // 扶梯与闸机连接不共享导航互斥。扫描已绑定连接的真实位置，包括本帧刚进入的队首。
    internal bool TransferOccupied(NavMeshAgent self,Vector3 p,Vector3 next){
        foreach(var t in people.Values){
            var n=t.nav;
            if(n==self||!n||!n.isActiveAndEnabled||!n.isOnNavMesh)continue;
            var b=n.transform.position;
            if(Mathf.Abs(b.y-next.y)>.72f||Mathf.Abs(b.x-next.x)>1.55f||b.z<p.z-.03f)continue;
            float gap=n.radius>.36f||self.radius>.36f?.88f:.74f;
            if(t.lane!=null&&t.lane.owner==t&&t.sign>0){
                // 队首可能暂时在侧边。以横向对正的整条线段而非当前位置判定冲突。
                float x=Mathf.Clamp(next.x,Mathf.Min(b.x,t.start.x),Mathf.Max(b.x,t.start.x));
                var offset=new Vector2(next.x-x,next.z-b.z);
                if(offset.sqrMagnitude<gap*gap&&(t.crossing||n.isOnOffMeshLink||n.velocity.sqrMagnitude>.01f))return true;
            }
            if(!n.isOnOffMeshLink&&!t.crossing)continue;
            if((next-b).sqrMagnitude<gap*gap&&(next-b).sqrMagnitude<(p-b).sqrMagnitude)return true;
        }
        return false;
    }
    internal bool TurningAhead(Vector3 landing){
        foreach(var l in lanes){
            var t=l.owner;
            if(t==null||!t.nav||!t.nav.isActiveAndEnabled)continue;
            var d=l.center-landing;
            if(Mathf.Abs(d.x)>.8f||Mathf.Abs(d.y)>.72f||d.z<1.35f||d.z>2.55f)continue;
            Vector3 p=t.nav.transform.position;
            if(p.z>=landing.z+.75f||p.z<landing.z-.68f)continue;
            if(t.crossing||t.nav.velocity.sqrMagnitude>.01f)return true;
        }
        return false;
    }
    internal bool BlockedByPlayer(FareGateRow row,int lane){
        Lane l=lines[row][lane+row.halfCount];
        return l.player&&c.Seconds-l.stillSince>2f&&l.owner==null&&(l.candidate==null||!l.candidate.nav.isOnOffMeshLink);
    }
}
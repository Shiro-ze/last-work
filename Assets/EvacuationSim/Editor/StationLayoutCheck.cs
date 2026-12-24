using System;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// Check saved geometry, at player scale, without modifying the scene.
// 编辑器内校验站厅设施位置、通道净空及乘客导航连通性。
public static class StationLayoutCheck
{
    // 将检测位置投到附近导航面，超出容差时报告对应设施和坐标。
    static Vector3 Sample(Vector3 p, string id, float tolerance=.56f)
    {
        if(!NavMesh.SamplePosition(p,out var hit,tolerance,NavMesh.AllAreas))
            throw new Exception(id+" off navmesh at "+p);
        return hit.position;
    }
    // 用接近玩家尺寸的胶囊检查站立空间，忽略不产生实体阻挡的触发器。
    static void Clear(Vector3 p,string id)
    {
        var hits=Physics.OverlapCapsule(p+Vector3.up*.36f,p+Vector3.up*1.43f,.32f,~0,QueryTriggerInteraction.Ignore);
        if(hits.Length>0)throw new Exception(id+" obstructed at "+p+" by "+string.Join(",",hits.Select(h=>h.name)));
    }
    // 起点先通过净空检查，再逐一验证到各出口的完整路径。
    static int Walk(Vector3 p,string id, Vector3[] goals)
    {
        Clear(p,id);
        var a=Sample(p,id);
        foreach(var b in goals)
        {
            var path=new NavMeshPath();
            if(!NavMesh.CalculatePath(a,b,NavMesh.AllAreas,path)||path.status!=NavMeshPathStatus.PathComplete)
                throw new Exception(id+" no route from "+p+" to "+b);
        }
        return goals.Length;
    }
    // 收集当前站的设施和导航目标，按闸机、安检、客服及直梯分别核查。
    public static void Verify(Action<string> log)
    {
        Physics.SyncTransforms();
        var exits=Object.FindObjectOfType<GameFlowManager>().exitPoints.Select(t=>Sample(t.position,t.name,.75f)).ToArray();
        var all=GameObject.Find("Station").GetComponentsInChildren<Transform>(true);
        var models=GameObject.Find("StationInteriors_21").GetComponentsInChildren<Transform>();
        var rows=Object.FindObjectsOfType<FareGateRow>();
        if(rows.Length!=2||rows[0].Side==rows[1].Side)throw new Exception("Expected two paid boundaries");
        int paths=0;
        // With no directed links installed the mesh must have no bypass, including at the ends.
        // 先移除通道连接，确认付费区边界没有可绕过闸机的导航缺口。
        foreach(var row in rows)row.Unregister();
        foreach(var row in rows)
        {
            var path=new NavMeshPath();
            if(NavMesh.CalculatePath(Sample(row.From(0),"inner"),Sample(row.To(0),"outer"),NavMesh.AllAreas,path)
                &&path.status==NavMeshPathStatus.PathComplete)throw new Exception("Bypass "+row.name);
        }
        // 恢复连接后逐条检查通道，正向应可直达，逆向必须绕至其他通道。
        foreach(var row in rows)row.EnsureLinks();
        foreach(var row in rows)
        {
            int entry=0;
            for(int i=-row.halfCount;i<=row.halfCount;i++)
            {
                if(FareGateRow.Entry(i))entry++;
                var start=Sample(row.From(i),row.name,.24f);
                var end=Sample(row.To(i),row.name,.24f);
                for(int n=-5;n<=5;n++) Clear(row.Center(i)+Vector3.forward*n*.2f,row.name);
                var path=new NavMeshPath();
                if(!NavMesh.CalculatePath(start,end,NavMesh.AllAreas,path)||path.status!=NavMeshPathStatus.PathComplete||
                    path.corners.Any(v=>Mathf.Abs(v.x-start.x)>.33f))throw new Exception("No direct crossing "+row.name+" "+i+" "+start+" "+end);
                if(!NavMesh.CalculatePath(end,start,NavMesh.AllAreas,path)||path.status!=NavMeshPathStatus.PathComplete||
                    !path.corners.Any(v=>Mathf.Abs(v.x-start.x)>1.3f))throw new Exception("Reverse did not detour "+row.name+" "+i);
            }
            log(row.name+" z="+row.transform.position.z+" entry="+entry+" exit="+(row.Count-entry)+" direct, reverse detour, no bypass");
            float side=row.Side;
            // 从模型包围盒测量客服中心与两侧安检设备之间的横向净距。
            var desk=StationProtection.Extents(models.Single(t=>t.name=="CustomerDesk"&&t.position.z*side>0));
            var machines=models.Where(t=>t.name=="SecurityTunnel"&&t.position.z*side>0).Select(StationProtection.Extents).OrderBy(t=>t.center.x).ToArray();
            var gates=all.Where(t=>t.name=="SecBeam"&&t.position.z*side>0).OrderBy(t=>t.position.x).ToArray();
            float gap=(desk.center.z-row.transform.position.z)*side-desk.extents.z-FareGateRow.Depth*.5f;
            if(machines.Length!=2||gates.Length!=2||gap<2.8f)throw new Exception("Service row outside check "+gap);
            log("Unpaid hall clear gap to readers "+gap.ToString("F2")+" m");
            float z=desk.center.z;
            for(int k=0;k<2;k++)
            {
                var b=machines[k];
                float a=k==0?b.max.x:desk.max.x,c=k==0?desk.min.x:b.min.x;
                // 检查设备是否并排并留足通行间隔，再沿通道纵向采样站立空间。
                if(c-a<2.20f||Mathf.Abs(z-b.center.z)>.02f||Mathf.Abs(gates[k].position.z-z)>.02f)
                    throw new Exception("Service spacing "+desk+" / "+b);
                log("desk z="+z.ToString("F2")+" scanner x="+b.center.x.ToString("F2")+" z="+b.center.z.ToString("F2")+" gap="+(c-a).ToString("F2")+" m");
                foreach(float x in new[]{(a+c)/2,gates[k].position.x})
                {
                    for(int j=-10;j<=10;j++)Clear(new Vector3(x,0,z+.2f*j),"aisle");
                    paths+=Walk(new Vector3(x,0,z),"aisle",exits);
                }
                paths+=Walk(new Vector3(desk.center.x,0,z+(k==0?-1.5f:1.5f)),"desk",exits);
            }
        }
        // 以扶梯平台为参考检查直梯后置间距和正面交互范围。
        var landings=all.Where(t=>t.name=="StairTopLanding").ToArray();
        int stops=0;
        foreach(var lift in Object.FindObjectsOfType<ElevatorInteract>())
        {
            var group=lift.stops[0].parent;
            bool outside=group.name=="Elevator_Out";
            var back=group.Cast<Transform>().First(t=>t.name.StartsWith("Shaft_Back_")).GetComponent<BoxCollider>().bounds;
            var landing=landings.Where(t=>t.parent.name.StartsWith(outside?"ExitShaft_":"StairBank_")&&
                    Mathf.Abs(t.position.x-back.center.x)<(outside?5.1f:.1f)&&t.position.z<back.min.z)
                .OrderByDescending(t=>t.position.z).First();
            float clearance=back.min.z-landing.GetComponent<BoxCollider>().bounds.max.z;
            if(clearance<.64f||clearance>2f||!lift.frontAccessOnly)throw new Exception("Lift location "+group.name+" clearance "+clearance);
            log(group.name+" behind "+landing.parent.name+" x="+back.center.x.ToString("F2")+" landing gap="+clearance.ToString("F2")+" m");
            // 逐层核对直梯门前停靠点与井道中心的关系，并验证步行到出口的路径。
            foreach(var stop in lift.stops)
            {
                var p=stop.position;
                if(Mathf.Abs(p.x-back.center.x)>.01f||Mathf.Abs(p.z-back.center.z-3.05f)>.01f)throw new Exception("Misaligned "+stop.name);
                paths+=Walk(p-Vector3.up*.10f,stop.name,exits);
                stops++;
                log(stop.name+" "+p+" clear");
            }
        }
        int floors=Object.FindObjectOfType<MiniMapUI>().levels.Length;
        // 不同站型的停靠点数量不同，最后核对总量以排查漏检。
        if(stops!=(floors>3?6:exits.Length==5?6:4))throw new Exception("Missing lift stops "+stops);
        log("Verified service + lift paths="+paths+" stops="+stops);
    }
}

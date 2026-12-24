using UnityEngine;
using UnityEditor;
using System.Linq;
using UnityEngine.AI;

// 以可见设施尺寸为基准，分别建立玩家碰撞边界和烘焙导航所需的占地。
// Visible fittings use the same dimensions as the static navigation footprints.
// Bake masks are discarded after baking. They never obstruct the controller.
public static class StationProtection
{
    // 合并已启用子网格的世界包围盒，忽略不显示的装饰部件。
    public static Bounds Extents(Transform t)
    {
        var rs=t.GetComponentsInChildren<MeshRenderer>().Where(x=>x.enabled).ToArray();
        if(rs.Length==0)return new Bounds(t.position,Vector3.zero);
        var b=rs[0].bounds;foreach(var r in rs)b.Encapsulate(r.bounds);
        return b;
    }
    // 创建没有实体碰撞的临时网格，并将其标为导航不可行走区域。
    public static void Mask(Transform parent,Vector3 center,Vector3 size)
    {
        var g=GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.DestroyImmediate(g.GetComponent<Collider>());
        g.name="BakingFootprint";g.transform.SetParent(parent,false);
        g.transform.position=center;g.transform.localScale=size;

        // 父节点带缩放时保留世界尺寸，避免占地随导入模型比例再次放大。
        if(parent.lossyScale!=Vector3.one){g.transform.SetParent(null,true);g.transform.rotation=Quaternion.identity;g.transform.localScale=size;}
        GameObjectUtility.SetStaticEditorFlags(g,StaticEditorFlags.NavigationStatic);
        GameObjectUtility.SetNavMeshArea(g,1);
    }
    // 导航烘焙完成后移除临时占地物，保留供玩家使用的碰撞体。
    public static void Clean(){
        foreach(var t in Object.FindObjectsOfType<Transform>().Where(x=>x.name=="BakingFootprint").ToArray())
            Object.DestroyImmediate(t.gameObject);
    }
    // 沿父级查找未缩放的挂载点，使碰撞尺寸与世界坐标测量一致。
    static void Solid(Transform parent,Vector3 center,Vector3 size,bool bake)
    {
        while(parent.parent && parent.lossyScale!=Vector3.one)parent=parent.parent;
        var g=new GameObject("FixtureBody");
        g.transform.SetParent(parent,false);g.transform.position=center;
        g.transform.rotation=Quaternion.identity;
        var col=g.AddComponent<BoxCollider>();
        col.size=size;
        if(bake)Mask(parent,center,size);
    }
    // 按设施类型选择整块或分段边界，跳过同名父子层级以免重复生成。
    public static void Furnish(Transform t,bool bake)
    {
        string nm=t.name.Replace("subway-station-","");
        if(t.parent && nm==t.parent.name.Replace("subway-station-",""))return;
        // 闸机只为机箱设置碰撞，让通道保持畅通。
        if(nm=="turnstiles"){
            // Keep the rotating barrier open. Colliders only cover the cabinets.
            foreach(var tr in t.GetComponentsInChildren<MeshRenderer>())
                if(tr.name.StartsWith("rotors")||tr.name.StartsWith("barrier_"))tr.enabled=false;
            var b=Extents(t);
            for(int i=-1;i<=1;i++){
                var p=b.center+Vector3.right*b.size.x*.422f*i;
                Solid(t.parent,p,new Vector3(b.size.x*.176f,1.15f,b.size.z+.04f),bake);
            }
        }
        // 长椅和售票设备等按可见外轮廓增加少量安全余量。
        if(new[]{"benches","ticket-machines","bins","vending-machines","maps","signs","Pylon"}.Contains(nm)){
            var b=Extents(t);
            if(b.size.sqrMagnitude>.01f)Solid(t.parent,b.center,b.size+new Vector3(.05f,.04f,.05f),bake);
        }
        if(nm=="Garden"){
            var box=t.gameObject.AddComponent<BoxCollider>();
            box.size=new Vector3(2.03f,1.1f,2.03f);box.center=Vector3.up*.53f;
            if(bake)Mask(t.parent,t.position+Vector3.up*.52f,new Vector3(2.5f,1.05f,2.5f));
        }
        // 出入口顶棚仅封住两侧，保留正面通道。
        if(nm=="Pavilion"){
            foreach(int side in new[]{-1,1})
                Solid(t.parent,t.position+new Vector3(4.94f*side,2,0),new Vector3(.34f,4,12.74f),bake);
        }
        if(nm=="MetroSeat"&&bake){
            var ob=t.GetComponent<NavMeshObstacle>();
            if(ob)Object.DestroyImmediate(ob);
            Mask(t.parent,t.position+Vector3.up*.55f,new Vector3(.78f,1.1f,2.4f));
        }
        if(nm=="sliding-doors"){
            var b=Extents(t);
            Solid(t.parent,b.center,new Vector3(b.size.x,1.85f,.25f),bake);
        }
    }
    // 遍历车站内的既有设施，统一应用对应的碰撞与烘焙规则。
    public static void Apply(Transform station){
        foreach(var t in station.GetComponentsInChildren<Transform>())Furnish(t,true);
    }
}



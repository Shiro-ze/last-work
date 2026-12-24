using System.Linq;
using UnityEngine;
using UnityEditor.SceneManagement;
using UnityEditor;

// One-time migration of legacy sample scenes. Do not alter the imported FBX files.
internal static class LegacyUpgrade
{
    const string Marker="DefenceLayout_110";
    static void SetCenter(Transform t,float x,float y,float z){
        var b=StationProtection.Extents(t);
        t.position+=new Vector3(x-b.center.x,y-b.min.y,z-b.center.z);
    }
    static void Fit(Transform t,float x,float z){
        var b=StationProtection.Extents(t);
        Vector3 factor=new Vector3(x/b.size.x,1,z/b.size.z);
        var rot=t.rotation;
        // Local axes on FBX models are not necessarily Unity's horizontal axes.
        Vector3 dims=Quaternion.Inverse(rot)*factor;
        t.localScale=Vector3.Scale(t.localScale,new Vector3(Mathf.Abs(dims.x),Mathf.Abs(dims.y),Mathf.Abs(dims.z)));
    }
    static void Preview(Transform t,int id){
        Bounds b=StationProtection.Extents(t);
        float x=b.center.x,z=b.center.z,y=b.min.y;
        if(id>=6&&id<=19){Fit(t,3.57f,6);x=Mathf.Sign(x)*4.92f;}
        if(id>=21&&id<=24){x=Mathf.Sign(x)*4.92f;y=.605f;}
        if(id>=25&&id<=41)y=1.587f;
        if(id==25){Fit(t,6.1f,3.4f);z=-3.85f;}
        if(id==27)x=.4f;
        if(id==29)x=-1.94f;
        if(id==31)z=-1.48f;
        if(id==33){x=-1.18f;z=13.4f;}
        if(id==39){Fit(t,4.42f,b.size.z);x=0;}
        if(id==40){x=-1.13f;Fit(t,2.16f,b.size.z);}
        if(id==41)x=1.12f;
        if(id==42)x=7.55f;
        SetCenter(t,x,y,z);
    }
    static void Demo(Transform t,bool live){
        string n=t.name.Replace("(Clone)","");
        var b=StationProtection.Extents(t);
        float x=t.position.x,z=t.position.z;
        float s=Mathf.Sign(x);
        if(n.StartsWith("male_")||n.StartsWith("female_")){
            if(live)t.gameObject.SetActive(false);
            else if(z< -13)t.position=new Vector3(s*2.4f,.02f,z);
            else t.position=new Vector3(x,.16f,z);
            return;
        }
        if(n=="platform")t.gameObject.SetActive(false);
        if(n=="track-bed"){Fit(t,3.98f,3.19f);SetCenter(t,s*5.66f,0,z);}
        if(n=="train-cars")SetCenter(t,5.66f,.782f,0);
        if(n=="tunnel-mouth")SetCenter(t,s*5.66f,0,18.35f);
        if(n=="pigeon")SetCenter(t,-2.86f,.16f,8.4f);
        if(n=="escalator"||n=="stairs-and-escalators")SetCenter(t,s*11f,0,-6);
        if(n=="concourse")SetCenter(t,s*14.0f,0,-18.45f);
        if(n=="ticket-hall")SetCenter(t,14f,0,-29.6f);
        if(n=="sliding-doors")SetCenter(t,s*9.45f,0,-23.25f);
        if(n=="adverts")SetCenter(t,s*7.45f,0,-17f);
        if(n=="vending-machines")SetCenter(t,s*7.75f,0,-25f);
        if(n=="ticket-machines")SetCenter(t,s*7.2f,0,-31.7f);
        if(n=="departure-board")SetCenter(t,0,0,-18.8f);
        if(n=="turnstiles"){
            Fit(t,1.93f,b.size.z);SetCenter(t,x,0,-20.6f);
            foreach(var m in t.GetComponentsInChildren<MeshRenderer>())
                if(m.name.StartsWith("rotors")||m.name.StartsWith("barrier_"))m.enabled=false;
        }
        if(n=="benches")SetCenter(t,-7.3f,0,-28.43f+z*.32f);
        if(n=="maps")SetCenter(t,0,0,-25.8f);
        if(n=="bins")SetCenter(t,z<0?-8.44f:8.44f,0,-12.76f);
        if(n=="signs")SetCenter(t,0,0,-30.8f);
    }
    static void Platform(){
        var root=new GameObject("DemoDeck").transform;
        System.Action<string,string,Vector3,Vector3> part=(label,material,position,size)=>{
            var obj=GameObject.CreatePrimitive(PrimitiveType.Cube);
            obj.name=label;
            obj.transform.SetParent(root,false);
            obj.transform.position=position;
            obj.transform.localScale=size;
            obj.GetComponent<MeshRenderer>().sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/EvacuationSim/Materials/"+material+".mat");
        };
        part("Walkway","FloorTiles",new Vector3(0,.09f,-.1f),new Vector3(7.25f,.18f,28.8f));
        foreach(int side in new[]{-1,1}){
            part("Caution","TactilePaving",new Vector3(side*2.96f,.19f,-.1f),new Vector3(.26f,.02f,28.8f));
            part("Screen","Glass",new Vector3(side*3.50f,1.18f,-.1f),new Vector3(.08f,2,28.8f));
            part("Header","Graphite",new Vector3(side*3.5f,2.24f,-.1f),new Vector3(.13f,.12f,28.8f));
            for(int k=-6;k<=6;k++)
                part("Mullion","Metal",new Vector3(side*3.43f,1.18f,k*2.36f-.1f),new Vector3(.06f,2,.068f));
        }
    }
    public static void Apply(){
        foreach(string id in new[]{"Evacuation_Demo","MetroStation_Demo","MetroStation_CC0_Preview"}){
            var sc=EditorSceneManager.OpenScene("Assets/Scenes/"+id+".unity");
            if(GameObject.Find(Marker))continue;
            bool preview=id.EndsWith("Preview");
            foreach(var t in Object.FindObjectsOfType<Transform>()){
                if(preview){
                    if(t.name.Length>4&&t.name[3]=='-'&&!t.name.Contains("/")&&int.TryParse(t.name.Substring(0,3),out int idx))Preview(t,idx);
                }
                else if(t.name.EndsWith("(Clone)"))Demo(t,id=="Evacuation_Demo");
            }
            if(!preview)Platform();
            // Use each static mesh for solid boundaries, retaining real openings and passages.
            foreach(var f in Object.FindObjectsOfType<MeshFilter>()){
                if(!f.sharedMesh||f.GetComponent<Collider>()||f.name=="Ground"||f.name=="ExitMarker"||
                    !f.TryGetComponent<MeshRenderer>(out var renderer)||!renderer.enabled)continue;
                f.gameObject.AddComponent<MeshCollider>().sharedMesh=f.sharedMesh;
            }
            var c=Object.FindObjectOfType<Camera>();
            if(c&&id!="Evacuation_Demo"){
                c.transform.position=preview?new Vector3(18,15,23):new Vector3(20,23,22);
                c.transform.LookAt(new Vector3(0,0,preview?0:-7));
                c.fieldOfView=55;
            }
            var sim=Object.FindObjectOfType<EvacuationManager>();
            if(sim)sim.platformSize=new Vector2(7.25f,24);
            new GameObject(Marker);
            EditorSceneManager.SaveScene(sc);
        }
    }
}

using UnityEngine;

// 标识附着在导航根节点。禁用道具刚体碰撞，细部间距由 PassengerOutline 和 CrowdSpacing 处理。
public static class ResponseVisuals
{
    static readonly Color Navy=new Color(.045f,.16f,.29f), Lime=new Color(.79f,.96f,.18f);
    public static GameObject Part(Transform parent,string name,Vector3 p,Vector3 size,Color tint,PrimitiveType shape=PrimitiveType.Cube){
        var obj=GameObject.CreatePrimitive(shape);
        obj.name=name;obj.transform.SetParent(parent,false);
        obj.transform.localPosition=p;obj.transform.localScale=size;
        obj.GetComponent<Collider>().enabled=false;
        var block=new MaterialPropertyBlock();
        block.SetColor("_Color",tint);
        block.SetColor("_BaseColor",tint);
        obj.GetComponent<Renderer>().SetPropertyBlock(block);
        return obj;
    }
    public static Animator Uniform(CrowdManager c,Transform parent,int i){
        var model=Object.Instantiate(c.characterPrefabs[i%c.characterPrefabs.Length],parent,false);
        model.transform.localPosition=Vector3.zero;
        model.transform.localRotation=Quaternion.identity;
        model.transform.localScale=Vector3.one*.365f;
        foreach(var col in model.GetComponentsInChildren<Collider>())col.enabled=false;
        if(!model.TryGetComponent<Animator>(out var anim))anim=model.AddComponent<Animator>();
        if(c.animatorControllers!=null&&c.animatorControllers.Length>0)
            anim.runtimeAnimatorController=c.animatorControllers[i%c.animatorControllers.Length];
        anim.applyRootMotion=false;
        Part(parent,"执勤帽",new Vector3(0,1.68f,.025f),new Vector3(.29f,.065f,.31f),Navy,PrimitiveType.Cylinder);
        Part(parent,"反光背心",new Vector3(0,1.2f,0),new Vector3(.46f,.47f,.31f),Lime);
        for(int j=0;j<2;j++)Part(parent,"反光带",new Vector3(0,1.11f+.13f*j,0),new Vector3(.47f,.06f,.32f),Navy);
        Part(parent,"站务标记",Vector3.up*2.04f,Vector3.one*.2f,Color.cyan,PrimitiveType.Sphere);
        return anim;
    }
    public static void Mark(EvacueeAgent a,StationResponse.Role role){
        var t=a.Navigation.transform;
        var gold=new Color(1,.67f,.11f);
        if(role==StationResponse.Role.Wheelchair){
            foreach(var r in a.GetComponentsInChildren<Renderer>())r.enabled=false;
            Part(t,"座位",new Vector3(0,.48f,0),new Vector3(.5f,.14f,.49f),Navy);
            Part(t,"椅背",new Vector3(0,.7f,-.21f),new Vector3(.52f,.56f,.08f),Navy);
            Part(t,"乘客",new Vector3(0,.84f,0),new Vector3(.4f,.58f,.29f),gold);
            Part(t,"头",Vector3.up*1.27f,Vector3.one*.29f,new Color(.87f,.67f,.45f),PrimitiveType.Sphere);
            for(int k=-1;k<=1;k+=2){
                Part(t,"后轮",new Vector3(.28f*k,.31f,-.09f),new Vector3(.62f,.027f,.62f),Color.black,PrimitiveType.Cylinder).transform.localRotation=Quaternion.Euler(0,0,90);
                Part(t,"前轮",new Vector3(.24f*k,.1f,.27f),new Vector3(.2f,.025f,.2f),Navy,PrimitiveType.Cylinder).transform.localRotation=Quaternion.Euler(0,0,90);
                Part(t,"腿",new Vector3(.105f*k,.55f,.22f),new Vector3(.175f,.15f,.46f),Color.gray);
                Part(t,"小腿",new Vector3(.105f*k,.34f,.39f),new Vector3(.15f,.42f,.15f),Color.gray);
            }
        }else if(role==StationResponse.Role.Luggage){
            Part(t,"旅行箱",new Vector3(.32f,.32f,-.15f),new Vector3(.21f,.56f,.32f),Navy);
            Part(t,"拉杆",new Vector3(.32f,.74f,-.15f),new Vector3(.04f,.31f,.04f),Color.gray);
        }else if(role==StationResponse.Role.Injured){
            Part(t,"求助",Vector3.up*1.93f,new Vector3(.29f,.09f,.09f),Color.red);
            Part(t,"求助",Vector3.up*1.93f,new Vector3(.09f,.29f,.09f),Color.red);
        }else Part(t,"同行标记",Vector3.up*(role==StationResponse.Role.Child?1.35f:1.9f),Vector3.one*.135f,gold,PrimitiveType.Sphere);
    }
}
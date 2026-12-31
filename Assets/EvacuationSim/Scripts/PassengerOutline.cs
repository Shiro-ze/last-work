using UnityEngine;

// 用有高度范围的圆柱簇近似随人移动的轮廓。相对于导航根记录位置，
// 让同帧内的避让迭代复用骨骼采样结果。模型根有缩放，不直接使用本地骨骼坐标。
internal sealed class PassengerOutline
{
    internal enum Part { Body, Arm, Bag, Chair, Shoulder, Foot, Vest }
    struct Disc {
        public Vector3 p;
        public float r,half;
        public Part part;
    }
    readonly Disc[] shape=new Disc[26];
    readonly Transform root;
    readonly bool uniform;
    readonly Transform[] legs=new Transform[6];
    readonly Quaternion[] stride=new Quaternion[6];
    readonly Vector3[] anklePose=new Vector3[2];
    float extent;
    Vector3 lastFacing;
    internal bool Turning {get;private set;}
    bool shortened;
    float compact;
    internal bool Wide=>role==StationResponse.Role.Luggage||role==StationResponse.Role.Wheelchair;
    // 根据模型外缘决定转弯和离开瓶颈时的跟随距离。
    internal bool Staff=>uniform;
    readonly Transform[] joints=new Transform[6];
    readonly Quaternion[] saved=new Quaternion[4];
    bool posed;
    float tuck;
    readonly StationResponse.Role role;
    int count;
    internal bool Rigged=>joints[0]&&joints[1]&&joints[2]&&joints[3];
    public PassengerOutline(Transform t,StationResponse.Role kind,bool player=false,bool staff=false){
        root=t;role=kind;uniform=staff;
        if(player||kind==StationResponse.Role.Wheelchair)return;
        // 本项目为 Generic 骨架，不能调用仅支持 Humanoid 的 GetBoneTransform。
        foreach(var bone in t.GetComponentsInChildren<Transform>(true)){
            switch(bone.name){
                case "UpperLeg.L":legs[0]=bone;break;
                case "LowerLeg.L":legs[1]=bone;break;
                case "Foot.L":legs[2]=bone;break;
                case "UpperLeg.R":legs[3]=bone;break;
                case "LowerLeg.R":legs[4]=bone;break;
                case "Foot.R":legs[5]=bone;break;
                case "UpperArm.L":joints[4]=bone;break;
                case "UpperArm.R":joints[5]=bone;break;
                case "LowerArm.L":joints[0]=bone;break;
                case "Palm.L":joints[1]=bone;break;
                case "LowerArm.R":joints[2]=bone;break;
                case "Palm.R":joints[3]=bone;break;
            }
        }
    }
    // 环形缓冲只保留最近约两秒的根位置、朝向和四肢关节。坐标用世界毫米。
    int[][] history;
    internal int[] Pose(int slot)=>history?[slot];
    static void Write(int[] row,int index,Vector3 v){
        row[index]=Mathf.RoundToInt(v.x*1000);row[index+1]=Mathf.RoundToInt(v.y*1000);row[index+2]=Mathf.RoundToInt(v.z*1000);
    }
    internal void Remember(int slot,int capacity){
        if(history==null)history=new int[capacity][];
        if(!root||!root.gameObject.activeInHierarchy){history[slot]=null;return;}
        if(history[slot]==null)history[slot]=new int[42];
        var r=history[slot];Write(r,0,root.position);Write(r,3,root.forward);
        for(int j=0;j<6;j++){
            if(joints[j])Write(r,6+3*j,joints[j].position);
            if(legs[j])Write(r,24+3*j,legs[j].position);
        }
    }
    void Add(Vector3 p,float r,float h,Part kind){
        extent=Mathf.Max(extent,Mathf.Sqrt(p.x*p.x+p.z*p.z)+r);
        shape[count++]=new Disc{p=p,r=r,half=h,part=kind};
    }
    // 只在拥挤时收臂，保留动画原有的弯曲与步态。下一帧动画计算前恢复局部旋转，
    // 防止离屏暂停动画或低帧率时在上一帧的修正上继续叠加。
    internal void Restore(){
        if(shortened){
            for(int i=0;i<legs.Length;i++)if(legs[i])legs[i].localRotation=stride[i];
            legs[2].localPosition=anklePose[0];legs[5].localPosition=anklePose[1];
            shortened=false;
        }
        if(!posed)return;
        for(int i=0;i<2;i++){
            if(joints[4+i])joints[4+i].localRotation=saved[i*2];
            if(joints[i*2])joints[i*2].localRotation=saved[i*2+1];
        }
        posed=false;
    }
    static void Bend(Transform joint,Transform end,Vector3 aim,float blend){
        Vector3 axis=end.position-joint.position;
        if(axis.sqrMagnitude<.0001f)return;
        var change=Quaternion.FromToRotation(axis,aim);
        joint.rotation=Quaternion.Slerp(Quaternion.identity,change,blend)*joint.rotation;
    }
    // 拥挤时收短前后摆幅，保留膝部弯曲与脚掌原有朝向。每帧都从动画原姿态计算。
    internal void Fold(float neighbour){
        float aim=Mathf.InverseLerp(1.15f,.68f,neighbour);
        compact=Mathf.MoveTowards(compact,aim,Time.deltaTime*(aim>compact?10f:4f));
        if(compact>.001f&&legs[0]&&legs[1]&&legs[2]&&legs[3]&&legs[4]&&legs[5]){
            for(int i=0;i<6;i++)stride[i]=legs[i].localRotation;
            for(int i=0;i<6;i+=3){
                var foot=legs[i+2];
                anklePose[i/3]=foot.localPosition;
                ShortStep(legs[i],legs[i+1],foot,compact);
            }
            shortened=true;
        }
        if(!Rigged||!joints[4]||!joints[5])return;
        float goal=Mathf.InverseLerp(1.20f,.74f,neighbour);
        tuck=Mathf.MoveTowards(tuck,goal,(goal>tuck?8f:3f)*Time.deltaTime);
        if(tuck<.001f)return;
        for(int i=0;i<2;i++){
            var shoulder=joints[4+i];var elbow=joints[i*2];var hand=joints[i*2+1];
            saved[i*2]=shoulder.localRotation;saved[i*2+1]=elbow.localRotation;
            Vector3 right=root.right;
            float sign=Mathf.Sign(Vector3.Dot(shoulder.position-root.position,right));
            Vector3 side=right*sign;
            Bend(shoulder,elbow,Vector3.down-side*.055f-root.forward*.08f,tuck*.98f);
            Bend(elbow,hand,Vector3.down+root.forward*.41f-side*.15f,tuck*.96f);
        }
        posed=true;
    }
    // 这组 Generic 模型的 Foot 直接挂在 Bone 下。根据两段骨长求膝盖位置，
    // 再单独移动脚踝，保留抬脚相位并约束足底高度，避免只转小腿造成脚踝脱节。
    void ShortStep(Transform hip,Transform knee,Transform foot,float weight){
        var start=hip.position;var original=foot.position;
        var upper=knee.position-start;var lower=original-knee.position;
        float a=upper.magnitude,b=lower.magnitude;
        if(a<.05f||b<.05f)return;
        var local=root.InverseTransformPoint(original);
        float scale=role==StationResponse.Role.Child?.72f:1;
        local.z=Mathf.Clamp(local.z*.32f,-.145f*scale,.095f*scale);
        local.y=Mathf.Clamp(local.y,.025f*scale,.155f*scale);
        var target=Vector3.Lerp(original,root.TransformPoint(local),weight);
        var axis=(target-start).normalized;
        if(axis.sqrMagnitude<.5f)return;
        float length=Mathf.Clamp((target-start).magnitude,Mathf.Abs(a-b)+.001f,a+b-.001f);
        float along=(length*length+a*a-b*b)/(2*length);
        var bend=Vector3.ProjectOnPlane(Vector3.Lerp(upper.normalized,root.forward,weight),axis).normalized;
        if(bend.sqrMagnitude<.5f)bend=Vector3.ProjectOnPlane(root.forward,axis).normalized;
        var newThigh=axis*along+bend*Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
        var turn=Quaternion.FromToRotation(upper,newThigh);
        hip.rotation=turn*hip.rotation;
        knee.rotation=Quaternion.FromToRotation(turn*lower,axis*length-newThigh)*knee.rotation;
        foot.position=start+axis*length;
    }
    internal void Sample(){
        count=0;extent=0;
        var facing=root.forward;facing.y=0;facing.Normalize();
        var across=Vector3.Cross(Vector3.up,facing);
        Turning=Wide&&lastFacing.sqrMagnitude>.5f&&Vector3.Dot(lastFacing,facing)<.9995f;
        var oldAcross=Vector3.Cross(Vector3.up,lastFacing);
        if(Turning){
            // 保留上一朝向后轮或箱体外缘的扫过区，按帧间转角补采。
            if(role==StationResponse.Role.Luggage)
                Add(oldAcross*.32f-lastFacing*.21f+Vector3.up*.32f,.166f,.3f,Part.Bag);
            else for(int i=-1;i<=1;i+=2){
                Add(oldAcross*(i*.23f)-lastFacing*.278f+Vector3.up*.31f,.154f,.30f,Part.Chair);
                Add(oldAcross*(i*.18f)+lastFacing*.34f+Vector3.up*.20f,.148f,.20f,Part.Chair);
            }
        }
        lastFacing=facing;
        if(role==StationResponse.Role.Wheelchair){
            // 保留座位、后轮、前轮和脚托的方向差异。
            Add(Vector3.up*.70f,.285f,.63f,Part.Chair);
            for(int i=-1;i<=1;i+=2){
                Add(across*(i*.23f)-facing*.278f+Vector3.up*.31f,.154f,.30f,Part.Chair);
                Add(across*(i*.23f)-facing*.066f+Vector3.up*.31f,.15f,.32f,Part.Chair);
                Add(across*(i*.224f)+facing*.115f+Vector3.up*.29f,.145f,.29f,Part.Chair);
                Add(across*(i*.224f)+facing*.27f+Vector3.up*.11f,.115f,.12f,Part.Chair);
                Add(across*(i*.115f)+facing*.38f+Vector3.up*.36f,.134f,.27f,Part.Chair);
            }
            return;
        }
        float scale=role==StationResponse.Role.Child?.72f:1;
        Add(Vector3.up*(.81f*scale),.22f*scale,.77f*scale,Part.Body);
        if(role==StationResponse.Role.Luggage){
            // 旅行箱固定在右后方，拉杆与箱体不同高。
            var offset=across*.32f-facing*.15f;
            for(int i=-1;i<=1;i+=2)Add(offset+facing*(.083f*i)+Vector3.up*.32f,.136f,.30f,Part.Bag);
            Add(offset+Vector3.up*.74f,.048f,.18f,Part.Bag);
        }
        if(uniform)for(int i=-1;i<=1;i+=2)
            Add(Vector3.up*1.20f+across*(.12f*i),.201f,.25f,Part.Vest);
        if(!Rigged)return;
        var origin=root.position;
        for(int i=0;i<2;i++){
            if(joints[4+i])Add(joints[4+i].position-origin,.108f*scale,.15f*scale,Part.Shoulder);
            var knee=legs[3*i+1];var foot=legs[3*i+2];
            if(!knee||!foot)continue;
            var ankle=foot.position-origin;
            Add(knee.position-origin,.103f*scale,.15f*scale,Part.Foot);
            Add((ankle+knee.position-origin)*.5f,.091f*scale,.14f*scale,Part.Foot);
            Add(ankle+facing*(.035f*scale),.108f*scale,.13f*scale,Part.Foot);
            Add(ankle+facing*(.167f*scale),.102f*scale,.096f*scale,Part.Foot);
        }
        for(int i=0;i<4;i+=2){
            var elbow=joints[i].position-origin;
            var hand=joints[i+1].position-origin;
            Add(elbow,.087f*scale,.111f*scale,Part.Arm);
            Add((elbow+hand)*.5f,.076f*scale,.11f*scale,Part.Arm);
            Add(hand,.079f*scale,.10f*scale,Part.Arm);
        }
    }
    // 仅返回不同角色间最深的一处局部交叠。躯干间距由基础避让处理。
    internal float Contact(PassengerOutline other,Vector3 delta,out Part part){
        part=Part.Body;
        // 先用保守半径过滤远邻，避免逐骨骼遍历全场。
        float range=extent+other.extent;
        if(delta.x*delta.x+delta.z*delta.z>range*range)return 0;
        float depth=0;
        for(int i=0;i<count;i++){
            ref var a=ref shape[i];
            var v=delta-a.p;
            float reach=other.extent+a.r;
            if(v.x*v.x+v.z*v.z>reach*reach)continue;
            for(int j=0;j<other.count;j++){
                ref var b=ref other.shape[j];
                if(a.part==Part.Body&&b.part==Part.Body)continue;
                float x=v.x+b.p.x,r=a.r+b.r;
                if(Mathf.Abs(x)>=r||Mathf.Abs(v.y+b.p.y)>=a.half+b.half)continue;
                float z=v.z+b.p.z,d=x*x+z*z;
                if(d>=r*r)continue;
                float overlap=r-Mathf.Sqrt(d);
                if(overlap<=depth)continue;
                depth=overlap;part=a.part>b.part?a.part:b.part;
            }
        }
        return depth;
    }
}

using UnityEngine;

// 用有高度范围的圆柱簇近似随人移动的轮廓。相对于导航根记录位置，
// 让同帧内的避让迭代复用骨骼采样结果。模型根有缩放，不直接使用本地骨骼坐标。
internal sealed class PassengerOutline
{
    internal enum Part { Body, Arm, Bag, Chair }
    struct Disc {
        public Vector3 p;
        public float r,half;
        public Part part;
    }
    readonly Disc[] shape=new Disc[12];
    readonly Transform root;
    readonly Transform[] joints=new Transform[6];
    readonly Quaternion[] saved=new Quaternion[4];
    bool posed;
    float tuck;
    readonly StationResponse.Role role;
    int count;
    internal bool Rigged=>joints[0]&&joints[1]&&joints[2]&&joints[3];
    public PassengerOutline(Transform t,StationResponse.Role kind,bool player=false){
        root=t;role=kind;
        if(player||kind==StationResponse.Role.Wheelchair)return;
        // 本项目为 Generic 骨架，不能调用仅支持 Humanoid 的 GetBoneTransform。
        foreach(var bone in t.GetComponentsInChildren<Transform>(true)){
            switch(bone.name){
                case "UpperArm.L":joints[4]=bone;break;
                case "UpperArm.R":joints[5]=bone;break;
                case "LowerArm.L":joints[0]=bone;break;
                case "Palm.L":joints[1]=bone;break;
                case "LowerArm.R":joints[2]=bone;break;
                case "Palm.R":joints[3]=bone;break;
            }
        }
    }
    void Add(Vector3 p,float r,float h,Part kind){
        shape[count++]=new Disc{p=p,r=r,half=h,part=kind};
    }
    // 只在拥挤时收臂，保留动画原有的弯曲与步态。下一帧动画计算前恢复局部旋转，
    // 防止离屏暂停动画或低帧率时在上一帧的修正上继续叠加。
    internal void Restore(){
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
    internal void Fold(float neighbour){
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
    internal void Sample(){
        count=0;
        var facing=root.forward;facing.y=0;facing.Normalize();
        var across=Vector3.Cross(Vector3.up,facing);
        if(role==StationResponse.Role.Wheelchair){
            // 保留座位、后轮、前轮和脚托的方向差异。
            Add(Vector3.up*.70f,.26f,.58f,Part.Chair);
            for(int i=-1;i<=1;i+=2){
                Add(across*(i*.184f)-facing*.244f+Vector3.up*.34f,.154f,.33f,Part.Chair);
                Add(across*(i*.19f)+facing*.052f+Vector3.up*.34f,.147f,.33f,Part.Chair);
                Add(across*(i*.132f)+facing*.32f+Vector3.up*.30f,.145f,.30f,Part.Chair);
            }
            return;
        }
        float scale=role==StationResponse.Role.Child?.72f:1;
        Add(Vector3.up*(.81f*scale),.22f*scale,.77f*scale,Part.Body);
        if(role==StationResponse.Role.Luggage){
            // 旅行箱固定在右后方，拉杆与箱体不同高。
            var offset=across*.32f-facing*.15f;
            for(int i=-1;i<=1;i+=2)Add(offset+facing*(.068f*i)+Vector3.up*.32f,.112f,.28f,Part.Bag);
            Add(offset+Vector3.up*.74f,.033f,.16f,Part.Bag);
        }
        if(!Rigged)return;
        var origin=root.position;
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
        if(delta.sqrMagnitude>1.85f)return 0;
        float depth=0;
        for(int i=0;i<count;i++){
            ref var a=ref shape[i];
            var v=delta-a.p;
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

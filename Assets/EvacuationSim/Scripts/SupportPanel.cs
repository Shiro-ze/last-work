using UnityEngine;

// 所有百分比都按乘客总人数计算，监护人另占一个名额。预设保留站点、随机种子和灾情。
public partial class MainMenuUI
{
    GameObject supportPanel;
    void CloseSupport(){
        if(supportPanel)Destroy(supportPanel);
        supportPanel=null;GameSettings.Apply();Refresh();
    }
    void OpenSupport(){
        if(supportPanel)Destroy(supportPanel);
        var saved=root;
        supportPanel=UIUtility.CreateFullImage(root.parent,"SupportPanel",Ink,true).gameObject;
        root=supportPanel.transform;
        var p=GameSettings.Support;
        T("人员与救援    /    站务调度实验",-855,463,1060,39,Color.white).fontStyle=FontStyle.Bold;
        B("保存并返回",716,460,268,72,CloseSupport).image.color=new Color32(28,116,103,255);
        void Action(string label,float x,float y,float width,System.Action change,bool selected=false){
            var b=B(label,x,y,width,72,()=>{change();OpenSupport();});
            if(selected)b.image.color=new Color32(28,116,103,255);
        }
        Action("常规模式",-700,338,304,()=>p.enabled=false,!p.enabled);
        string[] names={"A    无站务","B    4 人就近","C    4 人优先级","D    8 人优先级"};
        for(int i=0;i<4;i++){int k=i;Action(names[k],-350+i*350,338,310,()=>p.Preset(k),p.enabled&&p.Staff==(k==0?0:k==3?8:4)&&(k==1)==p.nearest);}
        T("乘客构成    /    含监护人 "+p.Sum+" %",-848,228,777,31,Teal);
        T("派遣规则    /    "+p.Policy+"    "+p.Staff+" 名站务",42,228,805,31,Teal);
        void Adjust(string name,int value,float left,float y,System.Action<int> change,string unit){
            T(name,left,y,330,25,Color.white);
            T(value+unit,left+475,y,160,26,Teal);
            Action("－",left+384,y,92,()=>{p.enabled=true;change(-1);});
            Action("＋",left+692,y,92,()=>{p.enabled=true;change(1);});
        }
        void Role(string name,int value,int row,System.Action<int> set,int factor=1){
            Adjust(name,value,-845,135-row*94,d=>set(Mathf.Clamp(value+d*5,0,value+(100-p.Sum)/factor))," %");
        }
        Role("长者",p.senior,0,v=>p.senior=v);
        Role("儿童 + 等量监护人",p.child,1,v=>p.child=v,2);
        Role("轮椅使用者",p.chair,2,v=>p.chair=v);
        Role("受伤乘客",p.injured,3,v=>p.injured=v);
        Role("携大件行李",p.bags,4,v=>p.bags=v);
        Adjust("站务人数",p.staff,45,135,d=>p.staff=Mathf.Clamp(p.staff+d,0,8)," 人");
        Action("策略    /    "+(p.nearest?"就近":"优先级"),225,41,360,()=>{p.enabled=true;p.nearest=!p.nearest;});
        Action("封控时刻    "+p.changeAt+" 秒",658,41,384,()=>{p.enabled=true;p.changeAt=p.changeAt%60+5;});
        T("优先级权重    点击 0 至 5 循环调整",45,-48,820,24,Soft);
        void Weight(string title,int k,float value,System.Action<float> set){
            Action(title+" "+value,118+k*165,-137,146,()=>{p.enabled=true;p.nearest=false;set((value+1)%6);});
        }
        Weight("风险",0,p.danger,v=>p.danger=v);Weight("需求",1,p.need,v=>p.need=v);
        Weight("等候",2,p.waiting,v=>p.waiting=v);Weight("人数",3,p.group,v=>p.group=v);
        Weight("路程",4,p.cost,v=>p.cost=v);
        T("仅接应轮椅、受伤及设备受困者。无任务的站务立即撤离。",45,-232,839,21,Soft);
        Action("设备    /    "+p.Fault,-446,-339,811,()=>{p.enabled=true;p.fault=(p.fault+1)%4;});
        Action("出口    /    "+p.Closure,447,-339,810,()=>{p.enabled=true;p.closure=(p.closure+1)%3;});
        T("教学假设    层间救援至少等待 10 秒，临时封控持续 15 秒。站务也须限时抵达出口。跨层协助为简化模拟。常规模式关闭上述设置。",-845,-449,1700,22,Soft);
        root=saved;
    }
}
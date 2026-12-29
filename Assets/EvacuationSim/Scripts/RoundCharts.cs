using UnityEngine;
using UnityEngine.UI;

// 用当前轮次的到达记录绘制累计疏散曲线、出口分布和关键时刻。
public static class RoundCharts
{
    static Color white=Color.white, muted=new Color32(185,211,220,255), jade=new Color32(88,227,194,255),
        blue=new Color32(102,184,255,255),warm=new Color32(255,190,112,255),panel=new Color32(25,54,69,255);
    // 以左边界定位文字，便于不同宽度的数值与图表对齐。
    static Text T(Transform r,string v,float x,float y,float w,int font,Color color,TextAnchor align=TextAnchor.MiddleLeft){
        return UIUtility.CreateText(r,"Caption",v,font,color,align,new Vector2(w,40),new Vector2(x+w/2,y));
    }
    // 用无点击响应的矩形拼出网格线、阶梯曲线和水平条。
    static void Bar(Transform r,float x,float y,float w,float h,Color color){
        UIUtility.CreateBoxImage(r,"Bar",new Vector2(w,h),new Vector2(x+w*.5f,y),color).raycastTarget=false;
    }
    // 横轴按本轮持续时间展开，纵向累计比例与出口占比都以实际生成人数为基准。
    public static void Draw(Transform p,GameFlowManager f,float seconds) {
        var c=f.crowd;int total=c.TotalCrowd;
        int arrived=c.EvacuatedCrowd;
        Bar(p,-790,-15,850,328,panel);Bar(p,80,-15,710,328,panel);
        T(p,"累计到达人数", -750,106,330,27,white).fontStyle=FontStyle.Bold;
        T(p,"0 — "+total+" 人    /    模拟秒", -300,105,307,21,muted,TextAnchor.MiddleRight);
        int[] counts=new int[c.Destinations.Length];
        foreach(int exit in c.ArrivalExits)counts[exit]++;
        for(int j=0;j<3;j++)Bar(p,-738,-102+j*83,758,1,new Color(.36f,.51f,.57f));
        float lastX=-738,lastY=-102;
        // 每次到达先延伸上一段水平线，再向上跳一级，保留离散到达时刻。
        for(int i=0;i<arrived;i++){
            float x=-738+758*Mathf.Clamp01(c.ArrivalTimes[i]/Mathf.Max(.001f,seconds));
            float y=-102+166*(i+1)/Mathf.Max(1f,total);
            Bar(p,lastX,lastY,x-lastX+1,4,jade);Bar(p,x-2,(lastY+y)/2,4,y-lastY+3,jade);
            lastX=x;lastY=y;
        }
        Bar(p,lastX,lastY,Mathf.Max(0,20-lastX),4,jade);
        T(p,"0", -742,-135,110,20,muted);
        T(p,(seconds*.5f).ToString("F1"),-418,-135,120,20,muted,TextAnchor.MiddleCenter);
        T(p,seconds.ToString("F1"),-100,-135,120,20,muted,TextAnchor.MiddleRight);
        T(p,"出口分布",116,106,400,27,white).fontStyle=FontStyle.Bold;
        T(p,"到达人数",506,106,237,21,muted,TextAnchor.MiddleRight);
        // 将各出口人数画成同一比例的条形，便于比较不同出口的分流量。
        for(int i=0;i<counts.Length;i++){
            float y=60-i*210f/Mathf.Max(1,counts.Length-1);
            bool open=GameSettings.IsOpen(i);
            T(p,((char)(65+i)).ToString(),118,y,55,21,open?white:muted);
            Bar(p,180,y,475,12,new Color(.19f,.33f,.4f));
            if(counts[i]>0)Bar(p,180,y,475f*counts[i]/total,12,blue);
            T(p,open?counts[i].ToString():"关闭",657,y,88,20,open?white:warm,TextAnchor.MiddleRight);
        }
        string times="";
        // 按人数向上取整定位各到达比例对应的时刻，未完成的比例不插值。
        foreach(int pct in new[]{50,90,100}){
            int i=Mathf.CeilToInt(pct*total/100f)-1;
            times+=pct+"%    "+(i>=0&&i<arrived?c.ArrivalTimes[i].ToString("F1")+" s":"未达到")+"       ";
        }
        T(p,times,-790,204,1010,27,jade);
        T(p,(GameSettings.Balanced?"动态分流":"距离最短")+"   /   拥堵格 "+f.Stats.CongestionCount+"   /   让行 "+f.crowd.Spacing.YieldCount+" 次",195,204,580,23,white,TextAnchor.MiddleRight);
        string peaks="分层峰值（人/m²）    ";
        for(int i=1;i<=f.FloorCount;i++)peaks+=f.FloorName(i).Split('（')[0]+" "+f.Stats.PeakDensity(i).ToString("F2")+"    ";
        T(p,peaks,-785,-221,1580,23,muted,TextAnchor.MiddleCenter);
        // 个体时间只包含已到达者，底部说明同时区分超时、无效生成与写盘失败。
        string timeLabel=arrived==0?"暂无到达记录":"已到达乘客平均 "+f.Stats.AverageIndividual.ToString("F1")+" 秒    ·    最晚 "+f.Stats.MaxIndividual.ToString("F1")+" 秒";
        string note=!ExperimentLog.Written?"导出失败，请检查目录权限":ExperimentLog.Reason=="invalid_spawn"?"生成数与设置不符，本轮无效":ExperimentLog.Reason=="timeout"?"时限已到，已保存失败路线":"已保存本轮数据";
        T(p,timeLabel+"       /       "+note,-780,-275,1560,24,ExperimentLog.Written?white:warm,TextAnchor.MiddleCenter);
    }
}
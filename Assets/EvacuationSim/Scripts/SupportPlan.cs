using UnityEngine;

// 各比例以 NPC 总人数为分母。配置和人员分配独立于 Unity 的全局随机数。
[System.Serializable]
public sealed class SupportPlan
{
    public bool enabled,nearest;
    public int staff=4,senior=10,child=5,chair=5,injured=5,bags=10;
    public int fault,closure,changeAt=20;
    public float danger=3,need=3,waiting=2,group=1,cost=2;
    public int Staff=>enabled?Mathf.Clamp(staff,0,8):0;
    public string Policy=>!enabled?"常规":Staff==0?"自主":nearest?"就近":"优先级";
    public string Fault=>new[]{"按乘梯情景","直梯层间停留","上行扶梯急停","直梯与两组扶梯故障"}[Mathf.Clamp(fault,0,3)];
    public string Closure=>new[]{"维持原状","首个开放口临时关闭","全部出口暂时不可用"}[Mathf.Clamp(closure,0,2)];
    public int Ride=>!enabled?GameSettings.Ride:fault==2?2:fault==1||fault==3?1:GameSettings.Ride;
    public int Sum=>senior+child*2+chair+injured+bags;
    public void Preset(int n){
        enabled=true;nearest=n==1;staff=n==0?0:n==3?8:4;
        senior=10;child=5;chair=5;injured=5;bags=10;
        danger=3;need=3;waiting=2;group=1;cost=2;
    }
}

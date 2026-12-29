using UnityEngine;
using UnityEngine.UI;

// 超时打开名单，点选某一行可按时间逐段复查。分页复用 6 行，覆盖 NPC、玩家和站务。
public sealed class FailurePages
{
    const int Rows=6;
    readonly Text[,] cells=new Text[Rows,5];
    readonly Button[] buttons=new Button[Rows];
    readonly float[] left={-745,-544,36,255,535};
    readonly float[] widths={190,560,210,265,215};
    readonly Color muted=new Color32(164,201,209,255),bright=new Color32(101,233,202,255);
    readonly string[] head={"未逃脱人员","实际经过楼层","末次目标","最后位置 (X, Z)","截止状态"};
    readonly string[] detail={"采样时间","所在楼层","当时目标","位置 (X, Z)","当时状态"};
    readonly Text[] labels=new Text[5];
    RoundRoutes routes;
    RoundRoutes.Track selected;
    readonly System.Collections.Generic.List<RoundRoutes.Track> filtered=new System.Collections.Generic.List<RoundRoutes.Track>();
    static readonly string[] Filters={"全部","玩家","乘梯","等候通行","滞留","救援中","站务"};
    Button filterButton;
    int filter;
    // 按实际末次状态筛选，避免把排队直接解释为失败原因。
    bool Matches(RoundRoutes.Track t)
    {
        switch(filter){
            case 1:return t.id==-1;
            case 6:return t.id<-1;
            case 2:return t.equipment!=""||t.last.state=="escalator";
            case 3:return t.last.state=="queue";
            case 4:return t.last.state=="stalled"||t.last.state=="no_path"||t.last.state=="off_mesh";
            case 5:return t.last.state=="rescue"||t.last.state=="assisted"||t.last.state=="help"||t.last.state=="staff_assist"||t.last.state=="staff_respond";
            default:return true;
        }
    }

    void Cycle()
    {
        do {
            filter=(filter+1)%Filters.Length;
            filtered.Clear();
            foreach(var t in routes.failures)if(Matches(t))filtered.Add(t);
        }while(filtered.Count==0&&filter!=0);
        filterButton.GetComponentInChildren<Text>().text=Filters[filter]+" "+filtered.Count+"  〉";
        listPage=0;
        Refresh();
    }
    int listPage,pointPage;
    RectTransform panel,charts;
    Text help,page,toggle;
    Button back,previous,next;
    int Index=>selected==null?listPage:pointPage;
    int Count=>selected==null?filtered.Count:selected.points.Count;
    int Pages=>(Count+Rows-1)/Rows;

    Text Label(Transform root,int col,float y,Color color)
    {
        var label=UIUtility.CreateText(root,"Cell","",23,color,TextAnchor.MiddleLeft,
            new Vector2(widths[col],49),new Vector2(left[col]+widths[col]/2,y));
        label.resizeTextForBestFit=true;
        label.resizeTextMinSize=17;
        label.resizeTextMaxSize=23;
        label.raycastTarget=false;
        return label;
    }

    public void Show(Transform parent,RectTransform stats,RoundRoutes report)
    {
        charts=stats;
        routes=report;
        panel=UIUtility.CreateBox(parent,"FailedRoutes",Vector2.zero,Vector2.zero);
        UIUtility.Stretch(panel);
        charts.gameObject.SetActive(false);
        for(int col=0;col<5;col++)labels[col]=Label(panel,col,194,muted);
        for(int i=0;i<Rows;i++){
            int row=i;
            var b=buttons[i]=UIUtility.CreateButton(panel,"Route"+row,"",new Vector2(1550,54),
                new Vector2(0,135-i*59),20,()=>Open(row));
            b.image.color=i%2==0?new Color32(29,63,75,255):new Color32(25,52,65,255);
            for(int col=0;col<5;col++)cells[i,col]=Label(b.transform,col,0,col==0?bright:Color.white);
        }
        help=UIUtility.CreateText(panel,"Hint","",21,muted,TextAnchor.MiddleLeft,new Vector2(742,80),new Vector2(-382,-252));
        previous=UIUtility.CreateButton(panel,"Previous","上一页",new Vector2(150,57),new Vector2(330,-252),22,()=>Turn(-1));
        page=UIUtility.CreateText(panel,"Page","",23,Color.white,TextAnchor.MiddleCenter,new Vector2(230,54),new Vector2(519,-252));
        next=UIUtility.CreateButton(panel,"Next","下一页",new Vector2(150,57),new Vector2(705,-252),22,()=>Turn(1));
        filterButton=UIUtility.CreateButton(panel,"Filter","",new Vector2(197,57),new Vector2(120,-252),21,Cycle);
        back=UIUtility.CreateButton(panel,"BackToList","返回名单",new Vector2(162,57),new Vector2(147,-252),22,()=>{selected=null;Refresh();});
        parent.Find("Again").GetComponent<RectTransform>().anchoredPosition=new Vector2(-540,-376);
        parent.Find("Menu").GetComponent<RectTransform>().anchoredPosition=new Vector2(-180,-376);
        parent.Find("Records").GetComponent<RectTransform>().anchoredPosition=new Vector2(180,-376);
        toggle=UIUtility.CreateButton(parent,"ToggleReport","统计图表",new Vector2(300,66),
            new Vector2(540,-376),25,Toggle).GetComponentInChildren<Text>();
        filter=-1;
        Cycle();
    }

    void Toggle()
    {
        bool show=!panel.gameObject.activeSelf;
        panel.gameObject.SetActive(show);
        charts.gameObject.SetActive(!show);
        toggle.text=show?"统计图表":"失败路线";
    }

    void Turn(int step)
    {
        if(selected==null)listPage+=step;
        else pointPage+=step;
        Refresh();
    }

    void Open(int row)
    {
        if(selected!=null)return;
        selected=filtered[listPage*Rows+row];
        pointPage=0;
        Refresh();
    }

    void Refresh()
    {
        bool list=selected==null;
        back.gameObject.SetActive(!list);
        filterButton.gameObject.SetActive(list);
        for(int j=0;j<5;j++)labels[j].text=(list?head:detail)[j];
        help.text=list?"点击人员查看采样，点右侧按钮筛选。目标为引导出口。"+
            (ExperimentLog.Written?"":"\n数据导出失败，可在此查看记录。"):
            selected.Name+"   /   "+(selected.equipment!=""?selected.equipment+"起始   /   ":"")+"实际位置采样（米）";
        page.text=$"{Index+1}  /  {Pages}";
        previous.interactable=Index>0;
        next.interactable=Index+1<Pages;
        for(int i=0;i<Rows;i++){
            int k=Index*Rows+i;
            buttons[i].gameObject.SetActive(k<Count);
            if(k>=Count)continue;
            var t=list?filtered[k]:selected;
            var p=list?t.last:t.points[k];
            cells[i,0].text=list?t.Name+"    〉":$"{p.time:0.00} 秒";
            cells[i,1].text=list?routes.Levels(t):routes.Floor(p.level);
            cells[i,2].text=p.Target;
            cells[i,3].text=p.Location;
            cells[i,4].text=RoundRoutes.Status(p.state);
        }
    }
}

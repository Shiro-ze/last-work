using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 游戏内 HUD：楼层 / 疏散用时 / 提示 / 灰屏与黑屏过渡 / 结算面板。
/// </summary>
public class GameplayUI : MonoBehaviour
{
    Canvas canvas;
    Text stationText;
    Text help;
    // 紧凑模式整组隐藏车站信息，给观察视图留出空间。
    public void Compact(bool hide){if(stationText)stationText.transform.parent.gameObject.SetActive(!hide);}
    // 随第一人称与俯视模式切换操作提示。
    public void ViewHint(bool overview){
        if(!help)return;
        help.text=overview?"滚轮缩放    右键平移    H 热图    I 信息    V 返回":"WASD 移动    Tab 设置    空格 暂停    M 地图    R 重来    Esc 释放鼠标";
    }
    // 进入险情后撤下漫游时的交互提示，避免继续引导使用直梯。
    public void FireMode(){
        ClearPrompt();
        ViewHint(MetroControl.IsWatching);
    }
    Text floorText;
    Text objectiveText;
    Text timeText;
    Text crowdText;
    Text promptText;
    Text warningText;
    Image fadeImage;
    Image grayOverlay;
    Coroutine grayRoutine;
    GameObject finishPanel;
    Text finishTitle;
    Text finishTime;
    Text finishCrowd;
    Text finishStats;

    Coroutine fadeRoutine;
    Coroutine warningRoutine;

    public bool IsFinishedShown { get; private set; }

    // 在其他组件首次设置站名和楼层前创建显示控件。
    void Awake()
    {
        Build();
    }

    // 分别创建常驻状态、临时消息和过渡遮罩，便于各自控制显示时机。
    void Build()
    {
        canvas = UIUtility.CreateCanvas("GameHUD", 20);
        UIUtility.CreateFullImage(canvas.transform, "Fade", new Color(0f, 0f, 0f, 0f), false);
        fadeImage = canvas.transform.Find("Fade").GetComponent<Image>();
        fadeImage.raycastTarget = false;

        UIUtility.CreateFullImage(canvas.transform, "GrayOverlay", new Color(0.42f, 0.42f, 0.42f, 0f), false);
        grayOverlay = canvas.transform.Find("GrayOverlay").GetComponent<Image>();
        grayOverlay.raycastTarget = false;

        Image panel = UIUtility.CreateBoxImage(canvas.transform, "InfoPanel", new Vector2(560f, 268f), Vector2.zero,
            new Color(0.028f, 0.087f, 0.119f, 0.962f));
        RectTransform rt = panel.rectTransform;
        UIUtility.AnchorTopLeft(rt, 26f, -26f);

        stationText = UIUtility.CreateText(panel.transform, "Station", "", 22, new Color(0.95f, 0.80f, 0.40f),
            TextAnchor.UpperLeft, new Vector2(520f, 34f), Vector2.zero);
        UIUtility.AnchorTopLeft(stationText.rectTransform, 18f, -12f);

        floorText = UIUtility.CreateText(panel.transform, "Floor", "", 24, Color.white,
            TextAnchor.UpperLeft, new Vector2(520f, 36f), Vector2.zero);
        UIUtility.AnchorTopLeft(floorText.rectTransform, 18f, -52f);

        objectiveText = UIUtility.CreateText(panel.transform, "Objective", "目标：跟随颜色线条撤离至车站出口", 21,
            new Color(0.72f, 0.84f, 0.96f), TextAnchor.UpperLeft, new Vector2(520f, 60f), Vector2.zero);
        UIUtility.AnchorTopLeft(objectiveText.rectTransform, 18f, -92f);

        timeText = UIUtility.CreateText(panel.transform, "Time", "疏散用时：0.0 秒", 26, new Color(0.94f, 0.96f, 1f),
            TextAnchor.UpperLeft, new Vector2(520f, 40f), Vector2.zero);
        UIUtility.AnchorTopLeft(timeText.rectTransform, 18f, -164f);

        crowdText = UIUtility.CreateText(panel.transform, "Crowd", "站内乘客：疏散中…", 22, new Color(0.62f, 0.92f, 0.78f),
            TextAnchor.UpperLeft, new Vector2(520f, 36f), Vector2.zero);
        UIUtility.AnchorTopLeft(crowdText.rectTransform, 18f, -206f);

        help = UIUtility.CreateText(canvas.transform, "Help", "WASD 移动    E 电梯    Tab 设置    空格 暂停    M 地图    R 重来    Esc 释放鼠标", 19,
            new Color(0.94f, 0.97f, 1f, 1f), TextAnchor.MiddleCenter, new Vector2(1200f, 34f), Vector2.zero);
        UIUtility.AnchorBottomCenter(help.rectTransform, 0f, 32f);
        var strip=UIUtility.CreateBoxImage(canvas.transform,"HelpStrip",new Vector2(905,45),Vector2.zero,new Color(.04f,.12f,.16f,.87f));
        UIUtility.AnchorBottomCenter(strip.rectTransform,0,26);strip.raycastTarget=false;
        help.transform.SetAsLastSibling();

        promptText = UIUtility.CreateText(canvas.transform, "Prompt", "", 30, new Color(1f, 0.95f, 0.7f),
            TextAnchor.MiddleCenter, new Vector2(1000f, 48f), Vector2.zero);
        UIUtility.AnchorBottomCenter(promptText.rectTransform, 0f, 128f);
        promptText.gameObject.SetActive(false);

        warningText = UIUtility.CreateText(canvas.transform, "Warning", "", 26, new Color(1f, .91f, .64f),
            TextAnchor.MiddleCenter, new Vector2(1200f, 46f), Vector2.zero);
        UIUtility.AnchorBottomCenter(warningText.rectTransform, 0f, 196f);
        var notice=warningText.gameObject.AddComponent<Outline>();
        notice.effectColor=Color.black;notice.effectDistance=Vector2.one*1.4f;
        warningText.gameObject.SetActive(false);

        BuildFinishPanel();
    }

    // 预先创建结算界面，结束时再根据本轮结果填充文字与图表。
    void BuildFinishPanel()
    {
        var result=UIUtility.CreateCanvas("Result",90);
        finishPanel = new GameObject("FinishPanel");
        finishPanel.transform.SetParent(result.transform, false);
        RectTransform p = finishPanel.AddComponent<RectTransform>();
        UIUtility.Stretch(p);
        Image bg = finishPanel.AddComponent<Image>();
        bg.color = new Color32(14,36,47,255);
        UIUtility.CreateBoxImage(p,"HeaderRule",new Vector2(1340,2),new Vector2(0,381),new Color32(42,80,88,255));
        UIUtility.CreateText(p,"Station",GameSettings.StationName+"     /     "+IncidentExercise.Current.label+"     /     演练记录",25,new Color32(164,194,200,255),
            TextAnchor.MiddleCenter,new Vector2(1480,55),new Vector2(0,427));
        UIUtility.CreateBoxImage(p,"StatsBlock",new Vector2(0,0),Vector2.zero,new Color32(26,54,65,255));

        finishTitle = UIUtility.CreateText(finishPanel.transform, "Title", "疏 散 完 成", 54, new Color(0.55f, 0.9f, 0.62f),
            TextAnchor.MiddleCenter, new Vector2(900f, 80f), new Vector2(0f, 324f));
        finishTime = UIUtility.CreateText(finishPanel.transform, "Time", "", 30, Color.white,
            TextAnchor.MiddleCenter, new Vector2(900f, 60f), new Vector2(-390f, 265f));
        finishCrowd = UIUtility.CreateText(finishPanel.transform, "Crowd", "", 24, new Color(0.62f, 0.92f, 0.78f),
            TextAnchor.MiddleCenter, new Vector2(1000f, 44f), new Vector2(310f, 265f));
        finishStats = UIUtility.CreateText(finishPanel.transform, "Stats", "", 25, new Color32(231,243,242,255),
            TextAnchor.MiddleCenter, new Vector2(1600f, 184f), new Vector2(0f, 0f));
        UIUtility.CreateText(finishPanel.transform, "Tip", "本次数据仅描述模拟工况。实际通行请听从站内广播和工作人员指挥。", 20,
            new Color(0.70f, 0.80f, 0.92f), TextAnchor.MiddleCenter, new Vector2(1200f, 40f), new Vector2(0f, -462f));
        UIUtility.CreateButton(finishPanel.transform, "Again", "重新演练", new Vector2(300f, 70f),
            new Vector2(-375f, -376f), 28, delegate { RestartScene(); });
        UIUtility.CreateButton(finishPanel.transform, "Menu", "返回主菜单", new Vector2(300f, 70f),
            new Vector2(0f, -376f), 28, delegate { SceneManager.LoadScene("MainMenu"); });
        UIUtility.CreateButton(finishPanel.transform,"Records",Application.isMobilePlatform?"查看保存位置":"打开数据目录",new Vector2(320,60),new Vector2(375,-376),22,
            ()=>{var dir=GameSettings.DirectoryPath;if(Application.isMobilePlatform){finishCrowd.fontSize=17;finishCrowd.text=dir;return;}if(System.IO.Directory.Exists(dir)) Application.OpenURL(new System.Uri(dir).AbsoluteUri);});
        finishPanel.SetActive(false);
    }

    // 站名由场景流程传入，可包含本轮灾情名称。
    public void SetStation(string name)
    {
        stationText.text = name;
    }

    /// <summary>各层显示名（由场景构建器写入；为空时退回旧版两层文案）。</summary>
    public string[] floorLabels = new string[0];

    // 按楼层号显示车站特有的名称，兼容缺少楼层表的早期场景。
    public void SetFloor(int level)
    {
        if (floorLabels != null && level >= 1 && level <= floorLabels.Length && !string.IsNullOrEmpty(floorLabels[level - 1]))
        {
            floorText.text = "当前楼层：" + floorLabels[level - 1];
            return;
        }
        floorText.text = level == 2 ? "当前楼层：地下二层（乘车层）" : "当前楼层：地下一层（检票层）";
    }

    // 目标栏由当前楼层和放行状态共同决定。
    public void SetObjective(string text)
    {
        objectiveText.text = "目标：" + text;
    }

    // 显示流程管理器传入的秒数，界面本身不累积时间。
    public void SetTime(float seconds)
    {
        timeText.text = "疏散用时：" + seconds.ToString("0.0") + " 秒";
    }

    /// <summary>HUD 中的乘客疏散进度。</summary>
    public void SetCrowd(int remaining, int evacuated, int total,int staffSafe,int staffTotal)
    {
        if (crowdText == null) return;
        crowdText.text=staffTotal>0?$"乘客到达 {evacuated}/{total}    站务到达 {staffSafe}/{staffTotal}    两组合计在途 {remaining+staffTotal-staffSafe}":
            "站内乘客：剩余 " + remaining + " 人 · 已疏散 " + evacuated + " / " + total + " 人";
    }

    // 在玩家可操作设施附近显示上下文提示。
    public void SetPrompt(string text)
    {
        promptText.text = text;
        promptText.gameObject.SetActive(!string.IsNullOrEmpty(text));
    }

    // 退出交互范围或切换阶段时撤下旧提示。
    public void ClearPrompt()
    {
        promptText.gameObject.SetActive(false);
    }

    // 新警告替换旧计时协程，避免旧协程提前隐藏新内容。
    public void FlashWarning(string message, float duration)
    {
        if (warningRoutine != null) StopCoroutine(warningRoutine);
        warningRoutine = StartCoroutine(WarningRoutine(message, duration));
    }

    // 警告持续时长按模拟时间计算，暂停期间保留当前消息。
    IEnumerator WarningRoutine(string message, float duration)
    {
        warningText.text = message;
        warningText.gameObject.SetActive(true);
        yield return new WaitForSeconds(duration);
        warningText.gameObject.SetActive(false);
        warningRoutine = null;
    }

    // 从当前透明度向目标过渡，供电梯换层等场景使用。
    public void FadeTo(float alpha, float duration)
    {
        if (fadeRoutine != null) StopCoroutine(fadeRoutine);
        fadeRoutine = StartCoroutine(FadeRoutine(alpha, duration));
    }

    /// <summary>偏离逃生路线时的灰屏反馈：瞬间变灰，再逐渐淡出。</summary>
    public void FlashGray(float maxAlpha, float duration)
    {
        if (grayRoutine != null) StopCoroutine(grayRoutine);
        grayRoutine = StartCoroutine(GrayRoutine(maxAlpha, duration));
    }

    // 灰屏反馈独立控制，结束时将透明度复位。
    IEnumerator GrayRoutine(float maxAlpha, float duration)
    {
        Color c = grayOverlay.color;
        c.a = maxAlpha;
        grayOverlay.color = c;
        yield return new WaitForSeconds(0.18f);
        float t = 0f;
        float fade = Mathf.Max(0.2f, duration - 0.18f);
        float start = grayOverlay.color.a;
        while (t < fade)
        {
            t += Time.deltaTime;
            c = grayOverlay.color;
            c.a = Mathf.Lerp(start, 0f, Mathf.Clamp01(t / fade));
            grayOverlay.color = c;
            yield return null;
        }
        c = grayOverlay.color;
        c.a = 0f;
        grayOverlay.color = c;
        grayRoutine = null;
    }

    // 逐帧插值遮罩透明度，结束时写入目标值，消除最后一帧的误差。
    IEnumerator FadeRoutine(float targetAlpha, float duration)
    {
        Color c = fadeImage.color;
        float startAlpha = c.a;
        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            c.a = Mathf.Lerp(startAlpha, targetAlpha, Mathf.Clamp01(t / Mathf.Max(0.01f, duration)));
            fadeImage.color = c;
            yield return null;
        }
        c.a = targetAlpha;
        fadeImage.color = c;
        fadeRoutine = null;
    }

    // 直接设置遮罩前先停止未完成的渐变，防止后续帧覆盖设置。
    public void SetFadeAlpha(float alpha)
    {
        if (fadeRoutine != null) StopCoroutine(fadeRoutine);
        fadeRoutine = null;
        Color c = fadeImage.color;
        c.a = alpha;
        fadeImage.color = c;
    }

    // 结算按观察结束或玩家出站区分标题、用时与人群完成情况。
    public void ShowFinish(float seconds, string crowdInfo = null, string statsInfo = null,bool observation=false,int used=-1,bool all=false)
    {
        IsFinishedShown = true;
        finishPanel.SetActive(true);
        finishTitle.text = observation?(all?"全体乘客已到达":"本轮观察结束"):"已到达 "+(used>=0?((char)(65+used)).ToString():"")+" 出口";
        finishTime.text = (observation?"观察时长  ":"个人用时  ") + seconds.ToString("0.0") + " 秒";
        if (finishCrowd != null)
        {
            finishCrowd.text = string.IsNullOrEmpty(crowdInfo) ? "" : crowdInfo;
        }
        var f=FindObjectOfType<GameFlowManager>();
        // 终止原因可以覆盖常规标题，避免把异常中止显示为正常完成。
        if(f&&f.crowd&&f.Stats){
            var c=f.crowd;
            bool stopped=ExperimentLog.Reason=="manual_stop";
            finishTitle.text=f.TimedOut?"时间已到    /    "+f.Routes.failures.Count+" 人逃脱失败":
                stopped?"演练已提前结束":"全员到达开放出口";
            if(f.TimedOut)finishTitle.color=new Color32(255,184,138,255);
            if(c.TotalCrowd!=GameSettings.Count)finishTitle.text+="（生成不足）";
            int total=c.TotalCrowd+c.Response.workers.Count+(f.Participating?1:0);
            int arrived=c.EvacuatedCrowd+c.Response.Evacuated+(f.PlayerArrived?1:0);
            string participation=total>0?$"参演者到达 {arrived}/{total} 人    {100f*arrived/total:0.#}%":"";
            if(c.Rescue.Count>0){
                participation+=$"    /    已协助离梯 {c.Rescue.Assisted} 人";
                if(c.Rescue.Device(-1)!=""&&c.Rescue.WaitTime(-1)+c.Rescue.MoveTime(-1)>0)
                    participation+=$"    /    玩家等候 {c.Rescue.WaitTime(-1):0.0} 秒    协助移动 {c.Rescue.MoveTime(-1):0.0} 秒";
            }
            finishPanel.transform.Find("Tip").GetComponent<Text>().text=participation+"    /    仅供教学模拟";
            finishTime.fontSize=25;
            finishTime.text=$"演练用时  {seconds:0.0} 秒    /    时限  {c.LimitSeconds} 秒";
            string pc=f.Observed?(f.JoinedAt>=0?"临时漫游 · 不计分":"纯观察"):f.PlayerArrived?$"玩家到达 {(char)('A'+used)} 口  {f.PlayerSeconds:0.0} 秒":
                f.PlayerFailed?"玩家逃脱失败":"玩家未到达";
            finishCrowd.resizeTextForBestFit=true;finishCrowd.resizeTextMinSize=17;finishCrowd.resizeTextMaxSize=24;
            finishCrowd.text=pc+$"      NPC 到达 {c.EvacuatedCrowd}/{c.TotalCrowd} 人"+
                (c.Response.Enabled?$"    站务到达 {c.Response.Evacuated}/{c.Response.workers.Count}    协助 {c.Response.Completed}/{c.Response.Requested}":"")+
                (f.TimedOut&&c.Response.Remaining>0?$"    站务失败 {c.Response.Remaining} 人":"");
            var charts=UIUtility.CreateBox(finishPanel.transform,"Charts",Vector2.zero,Vector2.zero);
            UIUtility.Stretch(charts);
            RoundCharts.Draw(charts,f,seconds);
            if(f.TimedOut)new FailurePages().Show(finishPanel.transform,charts,f.Routes);
            return;
        }
        if (finishStats != null)
        {
            finishStats.text = string.IsNullOrEmpty(statsInfo) ? "" : statsInfo;
        }
    }

    // 使用当前场景名重开，保留所选车站。
    void RestartScene()
    {
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }
}

using UnityEngine;

/// <summary>
/// 演示用 HUD：状态、统计指标、操作按钮（中文显示，使用系统中文字体）。
/// 快捷键：F1 触发险情 / F2 重置 / F3 切换视角 / F4 倍速。
/// </summary>
public class EvacuationHUD : MonoBehaviour
{
    public EvacuationManager manager;
    public CameraDirector cameraDirector;

    static Font cjkFont;
    GUIStyle panelStyle;
    GUIStyle titleStyle;
    GUIStyle labelStyle;
    GUIStyle hintStyle;
    GUIStyle buttonStyle;
    GUIStyle centerTitleStyle;
    bool ready;

    // 功能键与屏幕按钮共用管理器和镜头接口，避免维护两套演示状态。
    void Update()
    {
        if (manager == null) return;
        if (Input.GetKeyDown(KeyCode.F1)) manager.TriggerHazard();
        if (Input.GetKeyDown(KeyCode.F2)) manager.ResetSimulation();
        if (Input.GetKeyDown(KeyCode.F3) && cameraDirector != null) cameraDirector.NextMode();
        if (Input.GetKeyDown(KeyCode.F4)) CycleSpeed();
    }

    // 循环修改旧版演示的速度倍率，供行人位移和疏散计时使用。
    void CycleSpeed()
    {
        if (manager == null) return;
        if (manager.SpeedMultiplier < 1.5f) manager.SpeedMultiplier = 2f;
        else if (manager.SpeedMultiplier < 3f) manager.SpeedMultiplier = 4f;
        else manager.SpeedMultiplier = 1f;
    }

    // 首次绘制时准备界面样式，后续重绘复用字体和颜色设置。
    void EnsureStyles()
    {
        if (ready) return;
        if (cjkFont == null)
        {
            cjkFont = Font.CreateDynamicFontFromOSFont(new string[] { "Microsoft YaHei", "微软雅黑", "SimHei", "Arial" }, 16);
        }
        panelStyle = new GUIStyle(GUI.skin.box);
        panelStyle.font = cjkFont;
        titleStyle = new GUIStyle(GUI.skin.label);
        titleStyle.font = cjkFont;
        titleStyle.fontSize = 20;
        titleStyle.fontStyle = FontStyle.Bold;
        labelStyle = new GUIStyle(GUI.skin.label);
        labelStyle.font = cjkFont;
        labelStyle.fontSize = 15;
        hintStyle = new GUIStyle(GUI.skin.label);
        hintStyle.font = cjkFont;
        hintStyle.fontSize = 13;
        hintStyle.normal.textColor = new Color(0.85f, 0.88f, 0.92f);
        buttonStyle = new GUIStyle(GUI.skin.button);
        buttonStyle.font = cjkFont;
        buttonStyle.fontSize = 15;
        centerTitleStyle = new GUIStyle(GUI.skin.label);
        centerTitleStyle.font = cjkFont;
        centerTitleStyle.fontSize = 24;
        centerTitleStyle.fontStyle = FontStyle.Bold;
        centerTitleStyle.alignment = TextAnchor.MiddleCenter;
        centerTitleStyle.normal.textColor = new Color(1f, 0.86f, 0.35f);
        ready = true;
    }

    // 即时模式面板读取当前演练状态，并把按钮操作交给管理器。
    void OnGUI()
    {
        if (manager == null) return;
        EnsureStyles();
        GUI.skin.font = cjkFont;

        float w = 350f;
        GUILayout.BeginArea(new Rect(12f, 12f, w, 470f), panelStyle);
        GUILayout.Label("地铁疏散仿真 Demo", titleStyle);
        GUILayout.Space(2f);
        GUILayout.Label("项目：基于 Unity 的地铁人流疏散模拟", hintStyle);
        GUILayout.Space(6f);

        string stateText;
        Color oldColor = GUI.color;
        if (manager.CurrentState == EvacuationManager.SimState.Ready)
        {
            stateText = "初始化完成 — 等待触发险情";
            GUI.color = new Color(0.6f, 0.95f, 0.65f);
        }
        else if (manager.CurrentState == EvacuationManager.SimState.Evacuating)
        {
            stateText = "疏散中 — 人员正在向出口移动";
            GUI.color = new Color(1f, 0.55f, 0.35f);
        }
        else
        {
            stateText = "仿真结束 — 全部人员疏散完成";
            GUI.color = new Color(0.6f, 0.9f, 1f);
        }
        GUILayout.Label("状态：" + stateText, labelStyle);
        GUI.color = oldColor;

        GUILayout.Space(4f);
        GUILayout.Label("总人数：" + manager.TotalAgents + "    已疏散：" + manager.EvacuatedCount + " / 剩余：" + manager.ActiveAgentCount, labelStyle);
        GUILayout.Label("疏散用时：" + manager.ElapsedTime.ToString("F1") + " 秒", labelStyle);
        GUILayout.Label("站台密度：" + manager.PlatformDensity.ToString("F2") + " 人/㎡（" + manager.PlatformPeople + " 人）", labelStyle);
        GUILayout.Label("站厅密度：" + manager.HallDensity.ToString("F2") + " 人/㎡（" + manager.HallPeople + " 人）", labelStyle);
        GUILayout.Label("拥堵点位：" + manager.CongestionZone + "（峰值 " + manager.CongestionCount + " 人）", labelStyle);

        GUILayout.Space(8f);
        GUI.enabled = manager.CurrentState == EvacuationManager.SimState.Ready;
        if (GUILayout.Button("触 发 险 情（F1）", buttonStyle, GUILayout.Height(34f)))
        {
            manager.TriggerHazard();
        }
        GUI.enabled = true;
        if (GUILayout.Button("重 置 仿 真（F2）", buttonStyle, GUILayout.Height(30f)))
        {
            manager.ResetSimulation();
        }
        string camName = cameraDirector != null ? CameraDirector.ModeNames[cameraDirector.Mode] : "-";
        if (GUILayout.Button("切换视角：" + camName + "（F3）", buttonStyle, GUILayout.Height(30f)))
        {
            if (cameraDirector != null) cameraDirector.NextMode();
        }
        if (GUILayout.Button("倍速：" + manager.SpeedMultiplier.ToString("0") + "x（F4）", buttonStyle, GUILayout.Height(30f)))
        {
            CycleSpeed();
        }

        GUILayout.Space(6f);
        GUILayout.Label("自由视角：WASD 移动，右键拖动旋转，滚轮前后", hintStyle);
        GUILayout.EndArea();

        // 本轮结束后再显示最终结果及下一轮操作入口。
        if (manager.CurrentState == EvacuationManager.SimState.Finished)
        {
            Rect box = new Rect(Screen.width * 0.5f - 260f, Screen.height * 0.5f - 90f, 520f, 160f);
            GUI.Box(box, GUIContent.none, panelStyle);
            GUILayout.BeginArea(new Rect(box.x + 16f, box.y + 14f, box.width - 32f, box.height - 28f));
            GUILayout.Label("疏散完成", centerTitleStyle);
            GUILayout.Label("全部 " + manager.TotalAgents + " 人完成疏散，用时 " + manager.FinishTime.ToString("F1") + " 秒", labelStyle);
            GUILayout.Space(6f);
            if (GUILayout.Button("再来一次（F2）", buttonStyle, GUILayout.Height(32f)))
            {
                manager.ResetSimulation();
            }
            GUILayout.EndArea();
        }
    }
}

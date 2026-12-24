using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

/// <summary>
/// 游玩页面右上角「设置」按钮：点击弹出设置面板，
/// 可切换控制方式（键盘 WASD / 触屏摇杆）、调节音量与移动速度，并可退出回到开始页面。
/// </summary>
public class SettingsPanelUI : MonoBehaviour
{
    public PlayerController player;
    public TouchControls touchControls;

    Canvas canvas;
    GameObject panelGo;
    RectTransform panel;
    Text volumeValue;
    Text speedValue;
    Image wasdImage;
    Image joystickImage;

    bool isOpen;
    bool touchWasActive;
    float storedScale;bool storedPause;

    static readonly Color BtnNormal = new Color(0.13f, 0.22f, 0.34f, 0.96f);
    static readonly Color BtnSelected = new Color32(9,127,115,255);

    // 查找当前场景的输入组件，创建设置入口并初始化隐藏面板。
    void Start()
    {
        if (player == null) player = FindObjectOfType<PlayerController>();
        if (touchControls == null) touchControls = FindObjectOfType<TouchControls>();

        canvas = UIUtility.CreateCanvas("SettingsCanvas", 60);
        canvas.transform.SetParent(transform, false);
        BuildSettingsButton();
        BuildPanel();
        panelGo.SetActive(false);
        RefreshValues();
        RefreshModeButtons();
    }

    // 大地图打开时由地图处理退出键，避免一次按键关闭两个界面。
    void Update()
    {
        if(MetroAtlas.Visible)return;
        if (!isOpen) return;
        if (Input.GetKeyDown(KeyCode.Escape)) Close();
    }

    // 常驻入口与弹窗分开创建，关闭面板后仍能重新进入。
    void BuildSettingsButton()
    {
        Button b = UIUtility.CreateButton(canvas.transform, "SettingsButton", "设置", new Vector2(124f, 46f),
            Vector2.zero, 22, Open);
        RectTransform rt = b.GetComponent<RectTransform>();
        UIUtility.AnchorTopRight(rt, -28f, -28f);
        Image img = b.targetGraphic as Image;
        if (img != null) img.color = new Color(0.1f, 0.24f, 0.4f, 0.94f);
    }

    // 组合音量、移动速度和控制方式等可即时调整的设置项。
    void BuildPanel()
    {
        panelGo = UIUtility.CreateFullImage(canvas.transform,"Modal",new Color(0.02f,0.06f,0.09f,.74f),true).gameObject;
        panel = UIUtility.CreateBox(panelGo.transform, "SettingsPanel", new Vector2(720f, 540f), Vector2.zero);
        Image bg = panel.gameObject.AddComponent<Image>();
        bg.color = new Color32(14,36,47,255);

        UIUtility.CreateText(panel, "Title", "演练设置", 30, new Color(0.9f, 0.95f, 1f), TextAnchor.MiddleLeft,
            new Vector2(640f, 44f), new Vector2(0f, 222f));
        UIUtility.CreateText(panel, "Sub", "设置会立即生效，并保存到本机。", 16, new Color(0.65f, 0.75f, 0.85f),
            TextAnchor.MiddleLeft, new Vector2(640f, 24f), new Vector2(0f, 186f));

        // 控制方式
        UIUtility.CreateText(panel, "LblMode", "控制方式：", 22, Color.white, TextAnchor.MiddleLeft,
            new Vector2(240f, 44f), new Vector2(-210f, 132f));
        Button wasdB = UIUtility.CreateButton(panel, "ModeWASD", "键盘 WASD", new Vector2(176f, 52f),
            new Vector2(-24f, 132f), 20, () => ApplyMode(0));
        Button joyB = UIUtility.CreateButton(panel, "ModeJoystick", "触屏摇杆", new Vector2(176f, 52f),
            new Vector2(166f, 132f), 20, () => ApplyMode(1));
        wasdImage = wasdB.targetGraphic as Image;
        joystickImage = joyB.targetGraphic as Image;

        // 音量
        UIUtility.CreateText(panel, "LblVolume", "音量：", 22, Color.white, TextAnchor.MiddleLeft,
            new Vector2(240f, 40f), new Vector2(-210f, 52f));
        Button volDown = UIUtility.CreateButton(panel, "VolDown", "-", new Vector2(58f, 50f),
            new Vector2(-40f, 52f), 26, () => ChangeVolume(-0.1f));
        volumeValue = UIUtility.CreateText(panel, "VolValue", "80%", 22, new Color(0.9f, 0.95f, 1f),
            TextAnchor.MiddleCenter, new Vector2(120f, 40f), new Vector2(70f, 52f));
        Button volUp = UIUtility.CreateButton(panel, "VolUp", "+", new Vector2(58f, 50f),
            new Vector2(180f, 52f), 26, () => ChangeVolume(0.1f));

        // 移动速度
        UIUtility.CreateText(panel, "LblSpeed", "移动速度：", 22, Color.white, TextAnchor.MiddleLeft,
            new Vector2(240f, 40f), new Vector2(-210f, -28f));
        Button spdDown = UIUtility.CreateButton(panel, "SpdDown", "-", new Vector2(58f, 50f),
            new Vector2(-40f, -28f), 26, () => ChangeSpeed(-0.1f));
        speedValue = UIUtility.CreateText(panel, "SpdValue", "1.0x", 22, new Color(0.9f, 0.95f, 1f),
            TextAnchor.MiddleCenter, new Vector2(120f, 40f), new Vector2(70f, -28f));
        Button spdUp = UIUtility.CreateButton(panel, "SpdUp", "+", new Vector2(58f, 50f),
            new Vector2(180f, -28f), 26, () => ChangeSpeed(0.1f));

        UIUtility.CreateText(panel, "Tip",
            "键盘 WASD：WASD 移动、鼠标转视角；触屏摇杆：左侧摇杆移动、右侧拖动转视角。",
            16, new Color(0.68f, 0.78f, 0.88f), TextAnchor.MiddleLeft, new Vector2(640f, 48f), new Vector2(0f, -104f));

        Button resume = UIUtility.CreateButton(panel, "Resume", "继续演练", new Vector2(210f, 58f),
            new Vector2(-120f, -206f), 22, Close);
        Button quit = UIUtility.CreateButton(panel, "BackToMenu", "返回主菜单", new Vector2(210f, 58f),
            new Vector2(120f, -206f), 22, BackToMenu);
        Image quitImg = quit.targetGraphic as Image;
        if (quitImg != null) quitImg.color = new Color(0.32f, 0.16f, 0.16f, 0.96f);
    }

    // 调节音量后同步实际监听器和百分比显示。
    void ChangeVolume(float delta)
    {
        GameSettings.Volume = Mathf.Clamp01(GameSettings.Volume + delta);
        AudioListener.volume = GameSettings.Volume;
        RefreshValues();
    }

    // 步速倍率作用于玩家，模拟乘客的速度由实验参数另行控制。
    void ChangeSpeed(float delta)
    {
        GameSettings.MoveSpeed = Mathf.Clamp(GameSettings.MoveSpeed + delta, 0.6f, 2f);
        RefreshValues();
    }

    // 从已限制范围的设置值生成文字，避免界面显示越界的输入。
    void RefreshValues()
    {
        if (volumeValue != null) volumeValue.text = GameSettings.VolumeText;
        if (speedValue != null) speedValue.text = GameSettings.MoveSpeedText;
    }

    // 通过互斥高亮指示当前选中的控制方式。
    void RefreshModeButtons()
    {
        bool wasd = GameSettings.ControlMode == 0;
        if (wasdImage != null) wasdImage.color = wasd ? BtnSelected : BtnNormal;
        if (joystickImage != null) joystickImage.color = wasd ? BtnNormal : BtnSelected;
    }

    // 记录新输入模式，设置面板仍打开时保持游戏摇杆关闭。
    void ApplyMode(int mode)
    {
        GameSettings.ControlMode = mode;
        if (player != null)
        {
            player.touchMode = mode == 1;
            player.LockCursor(false);
        }
        if(touchControls)touchControls.Enable(false);
        RefreshModeButtons();
    }

    // 保存进入面板前的模拟速度和音频状态，再暂停游戏并释放光标。
    public void Open()
    {
        if (isOpen || MetroAtlas.Visible || (player.InputLocked && !MetroControl.IsWatching)) return;
        storedScale=Time.timeScale;storedPause=AudioListener.pause;
        Time.timeScale=0;AudioListener.pause=true;
        isOpen = true;
        panelGo.SetActive(true);
        if (player != null)
        {
            player.InputLocked = true;
            player.LockCursor(false);
        }
        if (touchControls != null)
        {
            touchWasActive = touchControls.Active;
            if (touchWasActive) touchControls.Enable(false);
        }
        RefreshValues();
        RefreshModeButtons();
    }

    // 关闭时恢复原来的暂停状态，按视角与控制模式重新分配输入。
    public void Close()
    {
        if (!isOpen) return;
        isOpen = false;Time.timeScale=storedScale;AudioListener.pause=storedPause;
        panelGo.SetActive(false);
        if (player != null)
        {
            player.InputLocked = MetroControl.IsWatching;
            player.touchMode = GameSettings.ControlMode == 1;
            if (GameSettings.ControlMode == 1||MetroControl.Blocked) player.LockCursor(false);
            else player.LockCursor(true);
        }
        if (touchControls != null && !MetroControl.IsWatching) touchControls.ApplyControlMode();
    }

    // 返回选站前先关闭设置，由流程管理器判断是否需要保存本轮。
    public void BackToMenu()
    {
        AudioListener.volume = GameSettings.Volume;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        var f=FindObjectOfType<GameFlowManager>();if(f){Close();f.ConfirmLeave(false);}else SceneManager.LoadScene("MainMenu");
    }

    public bool IsOpen { get { return isOpen; } }
}


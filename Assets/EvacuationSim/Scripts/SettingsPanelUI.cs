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

    void Update()
    {
        if(MetroAtlas.Visible)return;
        if (!isOpen) return;
        if (Input.GetKeyDown(KeyCode.Escape)) Close();
    }

    void BuildSettingsButton()
    {
        Button b = UIUtility.CreateButton(canvas.transform, "SettingsButton", "设置", new Vector2(124f, 46f),
            Vector2.zero, 22, Open);
        RectTransform rt = b.GetComponent<RectTransform>();
        UIUtility.AnchorTopRight(rt, -28f, -28f);
        Image img = b.targetGraphic as Image;
        if (img != null) img.color = new Color(0.1f, 0.24f, 0.4f, 0.94f);
    }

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

    void ChangeVolume(float delta)
    {
        GameSettings.Volume = Mathf.Clamp01(GameSettings.Volume + delta);
        AudioListener.volume = GameSettings.Volume;
        RefreshValues();
    }

    void ChangeSpeed(float delta)
    {
        GameSettings.MoveSpeed = Mathf.Clamp(GameSettings.MoveSpeed + delta, 0.6f, 2f);
        RefreshValues();
    }

    void RefreshValues()
    {
        if (volumeValue != null) volumeValue.text = GameSettings.VolumeText;
        if (speedValue != null) speedValue.text = GameSettings.MoveSpeedText;
    }

    void RefreshModeButtons()
    {
        bool wasd = GameSettings.ControlMode == 0;
        if (wasdImage != null) wasdImage.color = wasd ? BtnSelected : BtnNormal;
        if (joystickImage != null) joystickImage.color = wasd ? BtnNormal : BtnSelected;
    }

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

    public void BackToMenu()
    {
        AudioListener.volume = GameSettings.Volume;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        var f=FindObjectOfType<GameFlowManager>();if(f){Close();f.ConfirmLeave(false);}else SceneManager.LoadScene("MainMenu");
    }

    public bool IsOpen { get { return isOpen; } }
}


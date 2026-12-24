using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 移动端触屏操作：
///   左下角虚拟摇杆控制移动，右侧拖动转视角，右下角 E（电梯交互）与 R（重新开始）按钮。
/// 由场景构建器挂在 SceneSystems 上；仅在移动平台或 forceShow 时启用。
/// </summary>
public class TouchControls : MonoBehaviour
{
    public PlayerController player;
    public bool forceShow = false;
    public float joystickRadius = 88f;

    Canvas canvas;
    Button liftButton;
    Text liftHint;
    // 险情开始时撤下直梯按钮，同步修改原先的操作提示。
    public void FireMode(){
        if(liftButton)liftButton.gameObject.SetActive(false);
        if(liftHint)liftHint.text="左侧摇杆移动 · 右侧转动视角 · 按疏散指引转移";
    }
    RectTransform knob;
    RectTransform stickBase;
    bool active;

    public bool Active { get { return active; } }

    // 确认存在玩家后才创建触控层，避免菜单场景出现无效摇杆。
    void Start()
    {
        if (player == null) player = FindObjectOfType<PlayerController>();
        if (player == null) return;
        Build();
        ApplyControlMode();
    }

    /// <summary>按当前设置（0=键盘 WASD，1=触屏摇杆）刷新触屏 UI 与输入模式。</summary>
    public void ApplyControlMode()
    {
        Enable(forceShow || GameSettings.ControlMode == 1);
    }

    // 同步触控画布和玩家输入方式，避免键鼠和触屏同时驱动角色。
    public void Enable(bool on)
    {
        active = on;
        if (player != null)
        {
            player.touchMode = on;
            if (on)
            {
                player.virtualMove = Vector2.zero;
                player.LockCursor(false);
            }
            else
            {
                player.virtualMove = Vector2.zero;
                player.virtualLook = Vector2.zero;
            }
        }
        if (canvas != null) canvas.gameObject.SetActive(on);
    }

    // 把移动摇杆、转向区域和功能按钮放在同一触控画布上。
    void Build()
    {
        GameObject canvasGo = new GameObject("TouchCanvas");
        canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 45;
        CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600f, 900f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.6f;
        canvasGo.AddComponent<GraphicRaycaster>();
        if (FindObjectOfType<EventSystem>() == null)
        {
            GameObject es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }

        // ---- 左半屏：摇杆
        RectTransform left = Panel("TouchMoveArea", canvas.transform, new Vector2(0f, 0f), new Vector2(0.5f, 1f));
        Image leftImg = left.gameObject.AddComponent<Image>();
        leftImg.color = new Color(1f, 1f, 1f, 0.02f);
        leftImg.raycastTarget = true;

        stickBase = Panel("JoystickBase", left, new Vector2(0f, 0f), new Vector2(0f, 0f));
        stickBase.sizeDelta = new Vector2(joystickRadius * 2f, joystickRadius * 2f);
        var safe=Screen.safeArea;
        // 将设备安全区的像素偏移换算为画布坐标，避免摇杆贴住屏幕边缘。
        stickBase.anchoredPosition=new Vector2(170f+safe.xMin*1600f/Mathf.Max(1,Screen.width),170f+safe.yMin*900f/Mathf.Max(1,Screen.height));
        Image baseImg = stickBase.gameObject.AddComponent<Image>();
        baseImg.color = new Color(0.55f, 0.68f, 0.85f, 0.28f);
        baseImg.raycastTarget = false;

        knob = Panel("JoystickKnob", stickBase, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
        knob.sizeDelta = new Vector2(78f, 78f);
        knob.anchoredPosition = Vector2.zero;
        Image knobImg = knob.gameObject.AddComponent<Image>();
        knobImg.color = new Color(0.85f, 0.92f, 1f, 0.6f);
        knobImg.raycastTarget = false;

        TouchJoystick joy = left.gameObject.AddComponent<TouchJoystick>();
        joy.player = player;
        joy.baseRect = stickBase;
        joy.knob = knob;
        joy.radius = joystickRadius;

        // ---- 右半屏：转视角
        RectTransform right = Panel("TouchLookArea", canvas.transform, new Vector2(0.5f, 0f), new Vector2(1f, 1f));
        Image rightImg = right.gameObject.AddComponent<Image>();
        rightImg.color = new Color(1f, 1f, 1f, 0.02f);
        rightImg.raycastTarget = true;
        TouchLook look = right.gameObject.AddComponent<TouchLook>();
        look.player = player;

        // ---- 右下角按钮：E / R
        Button eBtn = RoundButton("BtnE", canvas.transform, new Vector2(-330f, 150f), 112f, new Color(0.15f, 0.42f, 0.75f, 0.85f), "E");
        liftButton=eBtn;
        // 逐个询问场内直梯，只触发第一个允许交互且足够近的停靠点。
        eBtn.onClick.AddListener(() =>
        {
            foreach(var lift in FindObjectsOfType<ElevatorInteract>())if(lift.TryUseElevator())break;
        });

        Button rBtn = RoundButton("BtnR", canvas.transform, new Vector2(-330f, 290f), 84f, new Color(0.35f, 0.35f, 0.4f, 0.8f), "R");
        rBtn.onClick.AddListener(() =>
        {
            if(!MetroControl.Blocked)FindObjectOfType<GameFlowManager>().ConfirmLeave(true);
        });

        Text hint = Label(canvas.transform, "左侧摇杆移动 · 右侧拖动转视角 · E 电梯 · R 重新开始", 18,
            new Color(1f, 1f, 1f, 0.65f));
        liftHint=hint;
        RectTransform hintRt = hint.rectTransform;
        hintRt.anchorMin = new Vector2(0.5f, 1f);
        hintRt.anchorMax = new Vector2(0.5f, 1f);
        hintRt.sizeDelta = new Vector2(900f, 28f);
        hintRt.anchoredPosition = new Vector2(0f, -34f);
    }

    // 用归一化锚点定义触摸区域，使其随父画布缩放。
    static RectTransform Panel(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax)
    {
        GameObject go = new GameObject(name);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        return rt;
    }

    // 将按钮背景、尺寸与文字放在同一节点下，统一定位交互范围。
    static Button RoundButton(string name, Transform parent, Vector2 pos, float size, Color color, string label)
    {
        GameObject go = new GameObject(name);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = new Vector2(1f, 0f);
        rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(size, size);
        rt.anchoredPosition = pos;
        Image img = go.AddComponent<Image>();
        img.color = color;
        Button b = go.AddComponent<Button>();
        b.targetGraphic = img;

        Text t = Label(rt, label, 34, Color.white);
        RectTransform trt = t.rectTransform;
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;
        return b;
    }

    // 按父控件范围排布按钮文字，复用项目的中文字体。
    static Text Label(Transform parent, string text, int size, Color color)
    {
        GameObject go = new GameObject("Label");
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        Text t = go.AddComponent<Text>();
        t.font = UIUtility.ChineseFont;
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = TextAnchor.MiddleCenter;
        t.raycastTarget = false;
        return t;
    }
}

/// <summary>左下角虚拟摇杆：把拖动量换算成 PlayerController.virtualMove。</summary>
public class TouchJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    public PlayerController player;
    public RectTransform baseRect;
    public RectTransform knob;
    public float radius = 88f;

    // 按下时立即按当前触点计算方向，无需等待第一次拖动。
    public void OnPointerDown(PointerEventData eventData) { OnDrag(eventData); }

    // 把屏幕触点换算到摇杆局部空间，限制行程后映射到单位圆内。
    public void OnDrag(PointerEventData eventData)
    {
        if (player == null || baseRect == null) return;
        Vector2 local;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(baseRect, eventData.position, null, out local);
        Vector2 clamped = Vector2.ClampMagnitude(local, radius);
        if (knob != null) knob.anchoredPosition = clamped;
        player.virtualMove = clamped / radius;
    }

    // 如果在拖动时隐藏控件，主动补一次松手处理。
    void OnDisable(){OnPointerUp(null);}
    // 清空移动向量并复位摇杆图标，使逻辑输入和视觉反馈一致。
    public void OnPointerUp(PointerEventData eventData)
    {
        if (player != null) player.virtualMove = Vector2.zero;
        if (knob != null) knob.anchoredPosition = Vector2.zero;
    }
}

/// <summary>右侧拖动区域：把拖动像素增量写入 PlayerController.virtualLook。</summary>
public class TouchLook : MonoBehaviour, IDragHandler
{
    public PlayerController player;

    // 累加一帧内的拖动增量并限制幅度，减少突然滑动造成的视角跳变。
    public void OnDrag(PointerEventData eventData)
    {
        if (player == null) return;
        player.virtualLook += eventData.delta;
        if (player.virtualLook.magnitude > 60f)
        {
            player.virtualLook = player.virtualLook.normalized * 60f;
        }
    }
}

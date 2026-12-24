using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 运行时创建 UGUI 元素的小工具（统一使用系统中文字体）。
/// </summary>
public static class UIUtility
{
    static Font cachedFont;

    public static Font ChineseFont
    {
        get
        {
            if (cachedFont == null)
            {
                cachedFont = Font.CreateDynamicFontFromOSFont(
                    new string[] { "Microsoft YaHei", "微软雅黑", "SimHei", "Noto Sans CJK SC", "Arial" }, 26);
                if (cachedFont == null) cachedFont = Font.CreateDynamicFontFromOSFont("Arial", 26);
            }
            return cachedFont;
        }
    }

    public static void EnsureEventSystem()
    {
        if (Object.FindObjectOfType<EventSystem>() != null) return;
        GameObject go = new GameObject("EventSystem");
        go.AddComponent<EventSystem>();
        go.AddComponent<StandaloneInputModule>();
    }

    public static Canvas CreateCanvas(string name, int sortingOrder)
    {
        EnsureEventSystem();
        GameObject go = new GameObject(name);
        Canvas canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        CanvasScaler scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        // Expand：任何窗口比例下都保证 1920x1080 的完整画面不被裁切
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        go.AddComponent<GraphicRaycaster>();
        return canvas;
    }

    public static Image CreateFullImage(Transform parent, string name, Color color, bool raycastTarget)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        Image image = go.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = raycastTarget;
        return image;
    }

    public static RectTransform CreateBox(Transform parent, string name, Vector2 size, Vector2 anchoredPosition)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;
        rt.anchoredPosition = anchoredPosition;
        return rt;
    }

    public static Image CreateBoxImage(Transform parent, string name, Vector2 size, Vector2 anchoredPosition, Color color)
    {
        RectTransform rt = CreateBox(parent, name, size, anchoredPosition);
        Image image = rt.gameObject.AddComponent<Image>();
        image.color = color;
        return image;
    }

    public static Text CreateText(Transform parent, string name, string content, int fontSize, Color color,
        TextAnchor anchor, Vector2 size, Vector2 anchoredPosition)
    {
        RectTransform rt = CreateBox(parent, name, size, anchoredPosition);
        Text text = rt.gameObject.AddComponent<Text>();
        text.font = ChineseFont;
        text.fontSize = fontSize;
        text.text = content;
        text.color = color;
        text.alignment = anchor;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        return text;
    }

    public static Button CreateButton(Transform parent, string name, string label, Vector2 size, Vector2 anchoredPosition,
        int fontSize, UnityAction onClick)
    {
        RectTransform rt = CreateBox(parent, name, size, anchoredPosition);
        Image image = rt.gameObject.AddComponent<Image>();
        image.color = new Color(0.13f, 0.22f, 0.34f, 0.96f);
        Button button = rt.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(0.75f, 0.87f, 1f);
        colors.pressedColor = new Color(0.55f, 0.75f, 1f);
        button.colors = colors;
        if (onClick != null) button.onClick.AddListener(onClick);

        Text text = CreateText(rt, "Label", label, fontSize, Color.white, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = Vector2.zero;
        text.rectTransform.offsetMax = Vector2.zero;
        return button;
    }

    /// <summary>在世界空间创建一块面向 +Z 的文字牌（用于电梯等 3D 标识）。</summary>
    public static GameObject CreateWorldLabel(string name, string content, Vector3 worldPosition, Quaternion rotation, float textWorldHeight, Color color, float canvasWidth, float canvasHeight)
    {
        GameObject go = new GameObject(name);
        go.transform.position = worldPosition;
        go.transform.rotation = rotation;
        Canvas canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        RectTransform rt = canvas.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(canvasWidth, canvasHeight);
        float scale = textWorldHeight / 90f;
        rt.localScale = new Vector3(scale, scale, scale);
        Text text = CreateText(go.transform, "Text", content, 90, color, TextAnchor.MiddleCenter, new Vector2(canvasWidth, canvasHeight), Vector2.zero);
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        return go;
    }

    public static void AnchorTopLeft(RectTransform rt, float x, float y)
    {
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, y);
    }

    public static void AnchorTopRight(RectTransform rt, float x, float y)
    {
        rt.anchorMin = new Vector2(1f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(1f, 1f);
        rt.anchoredPosition = new Vector2(x, y);
    }

    public static void AnchorBottomLeft(RectTransform rt, float x, float y)
    {
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(0f, 0f);
        rt.pivot = new Vector2(0f, 0f);
        rt.anchoredPosition = new Vector2(x, y);
    }

    public static void AnchorBottomCenter(RectTransform rt, float x, float y)
    {
        rt.anchorMin = new Vector2(0.5f, 0f);
        rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(x, y);
    }

    public static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }
}

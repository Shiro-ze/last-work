using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 移动端 / 小屏 UI 适配：
///   - 统一调整场景内所有 CanvasScaler 的参考分辨率与匹配方式（横屏适配）；
///   - 窄屏时缩小小地图与 HUD 面板，避免遮挡视野。
/// 由场景构建器挂到场景根物体上，运行期自动执行。
/// </summary>
public class MobileUIAdapter : MonoBehaviour
{
    public bool forceMobileLayout = false;
    CanvasScaler[] scalers;

    int lastW, lastH;

    void Start()
    {
        Apply();
    }

    void Update()
    {
        if (Screen.width != lastW || Screen.height != lastH)
        {
            Apply();
        }
    }

    public void Apply()
    {
        lastW = Screen.width;
        lastH = Screen.height;
        float aspect = (lastH > 0) ? (float)lastW / lastH : 1.78f;
        bool narrow = forceMobileLayout || Application.isMobilePlatform || aspect < 1.5f;

        // 每次重新收集（HUD/小地图可能在 Start 之后才建出 Canvas）
        scalers = FindObjectsOfType<CanvasScaler>(true);


        for (int i = 0; i < scalers.Length; i++)
        {
            CanvasScaler sc = scalers[i];
            if (sc == null || sc.GetComponent<Canvas>().renderMode==RenderMode.WorldSpace || sc.name=="StationLibrary" || sc.name=="Result") continue;
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            if (narrow)
            {
                sc.referenceResolution = new Vector2(1600f, 900f);
                sc.matchWidthOrHeight = 0.85f;
            }
            else
            {
                sc.referenceResolution = new Vector2(1600f, 900f);
                sc.matchWidthOrHeight = 0.6f;
            }
        }

        GameObject small = GameObject.Find("MiniMapSmall");
        if (small != null)
        {
            float k = narrow ? 0.86f : 1f;
            small.transform.localScale = new Vector3(k, k, 1f);
        }
    }
}
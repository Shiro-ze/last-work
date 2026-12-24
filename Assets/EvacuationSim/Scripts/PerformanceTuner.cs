using UnityEngine;

/// <summary>
/// 性能调节：
///   - 移动端/低端机自动降低像素灯数量、关闭实时阴影、限制帧率；
///   - 桌面端锁 60 帧，保持演示流畅。
/// 由场景构建器挂到场景根物体上。
/// </summary>
public class PerformanceTuner : MonoBehaviour
{
    public int desktopTargetFps = 60;
    public int mobileTargetFps = 45;
    public bool disableShadowsOnMobile = true;

    // 进入场景时按平台和用户画质选项统一设置渲染开销。
    void Awake()
    {
        bool mobile = Application.isMobilePlatform;
        Application.targetFrameRate = mobile ? mobileTargetFps : desktopTargetFps;
        QualitySettings.vSyncCount = 0;

        // 移动端或低画质减少逐像素光源并限制阴影和抗锯齿开销。
        if (mobile||GameSettings.Low)
        {
            QualitySettings.pixelLightCount = 2;
            if (disableShadowsOnMobile) QualitySettings.shadows = ShadowQuality.Disable;
            QualitySettings.shadowDistance = 20f;
            QualitySettings.antiAliasing = 0;
        }
        else
        {
            // 常规画质保留硬阴影和两倍抗锯齿，限制远处阴影绘制距离。
            QualitySettings.pixelLightCount = 4;
            QualitySettings.shadows = ShadowQuality.HardOnly;QualitySettings.antiAliasing=2;
            QualitySettings.shadowDistance = 30f;
        }

        Camera cam = Camera.main;
        if (cam != null)
        {
            cam.farClipPlane = Mathf.Min(cam.farClipPlane, mobile ? 160f : 240f);
        }
    }
}

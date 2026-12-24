using UnityEngine;

/// <summary>
/// 车站设施标识牌：在运行时用世界空间 Canvas 生成中文标识（客服中心、安检、卫生间、方向牌等）。
/// 由 B1B2SceneBuilder 在生成场景时挂载并填写 signs 数组。
/// </summary>
public class FacilitySigns : MonoBehaviour
{
    [System.Serializable]
    public struct SignDef
    {
        public string text;
        public Vector3 position;
        public float yaw;
        public float textWorldHeight;
        public Color color;
        public float canvasWidth;
        public float canvasHeight;
    }

    public SignDef[] signs = new SignDef[0];

    void Start(){PlaceSigns();}

    public void PlaceSigns()
    {
        if (signs == null) return;
        for (int i = 0; i < signs.Length; i++)
        {
            SignDef d = signs[i];
            if (string.IsNullOrEmpty(d.text)) continue;
            UIUtility.CreateWorldLabel("Sign_" + i + "_" + d.text, d.text, d.position,
                Quaternion.Euler(0f, d.yaw, 0f), d.textWorldHeight, d.color,
                d.canvasWidth <= 0f ? 900f : d.canvasWidth,
                d.canvasHeight <= 0f ? 220f : d.canvasHeight);
        }
    }
}

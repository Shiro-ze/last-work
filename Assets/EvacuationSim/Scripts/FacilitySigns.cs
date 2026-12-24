using UnityEngine;

/// <summary>
/// 车站设施标识牌：在运行时用世界空间 Canvas 生成中文标识（客服中心、安检、卫生间、方向牌等）。
/// 由 B1B2SceneBuilder 在生成场景时挂载并填写 signs 数组。
/// </summary>
public class FacilitySigns : MonoBehaviour
{
    // 每块标牌保存世界坐标、朝向、字高和画布尺寸，可在场景中逐项配置。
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

    // 启动时统一生成标牌，后续通过所属节点控制可见性。
    void Start(){PlaceSigns();}

    // 跳过空白标牌，缺省画布尺寸按通用宽高补全。
    public void PlaceSigns()
    {
        if (signs == null) return;
        for (int i = 0; i < signs.Length; i++)
        {
            SignDef d = signs[i];
            if (string.IsNullOrEmpty(d.text)) continue;
            var sign=UIUtility.CreateWorldLabel("Sign_" + i + "_" + d.text, d.text, d.position,
                Quaternion.Euler(0f, d.yaw, 0f), d.textWorldHeight, d.color,
                d.canvasWidth <= 0f ? 900f : d.canvasWidth,
                d.canvasHeight <= 0f ? 220f : d.canvasHeight);
            // 两套闸机指示牌保留各自父节点，疏散放行时可整组切换。
            if(name=="NormalGateSignals"||name=="ReleasedGateSignals")sign.transform.SetParent(transform,true);
        }
    }
}

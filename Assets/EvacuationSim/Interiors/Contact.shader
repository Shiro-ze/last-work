// 设施底部的柔边接触阴影，使用顶点颜色分别控制核心区域和暗度。
Shader "Hangzhou/Contact" {
SubShader {
 Tags {"Queue"="Transparent-40" "RenderType"="Transparent" "IgnoreProjector"="True"}
 Pass {
  // 将输出灰度乘到已有画面，白色区域保持原亮度，深色区域压暗地面。
  Blend Zero SrcColor
  ZWrite Off Cull Off
  CGPROGRAM
  #pragma vertex vert
  #pragma fragment frag
  #include "UnityCG.cginc"
  // 顶点颜色的红绿通道描述两个轴的核心范围，蓝通道描述阴影强度。
  struct tin {float4 vertex:POSITION; float2 uv:TEXCOORD0; float4 color:COLOR;};
  struct tfrag {float4 pos:SV_POSITION; float4 info:TEXCOORD0; float2 uv:TEXCOORD1;};
  // 把纹理坐标中心移到原点，使四边共享同一套衰减计算。
  tfrag vert(tin i){tfrag o;o.pos=UnityObjectToClipPos(i.vertex);o.uv=i.uv*2-1;o.info=i.color;return o;}
  float4 frag(tfrag i):SV_Target{
    // 只在核心范围之外计算到边缘的相对距离，限制分母以避免除零。
    float2 q=saturate((abs(i.uv)-i.info.rg)/max(.001,1-i.info.rg));
    float d=saturate(length(q));
    // 组合两种平滑衰减曲线，让靠近设备的位置较暗，外围平缓过渡。
    float a=1-i.info.b*(.6*pow(1-d,3)+.4*(1-smoothstep(0,1,d)));
    return float4(a,a,a,1);
  }
  ENDCG
 }
}
}

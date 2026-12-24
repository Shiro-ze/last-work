// 站内玻璃使用双面透明混合，按视角和环境供电状态调整反光。
Shader "Hangzhou/StationGlass" {
Properties { _Tint("Tint", Color)=(.2,.32,.4,.49) }
SubShader {
 Tags {"Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True"}
 Pass {
  // 保留背景透视效果，关闭深度写入，薄玻璃从正反两面都可见。
  Blend SrcAlpha OneMinusSrcAlpha
  ZWrite Off Cull Off
  CGPROGRAM
  #pragma vertex vert
  #pragma fragment frag
  #include "UnityCG.cginc"
  struct v2f { float4 pos:SV_POSITION; float3 wp:TEXCOORD0; float3 normal:TEXCOORD1;};
  float4 _Tint;float _StationPowerLoss;
  // 把顶点位置和法线转换到世界空间，供片元计算观察方向。
  v2f vert(appdata_base i){v2f o;o.pos=UnityObjectToClipPos(i.vertex);o.wp=mul(unity_ObjectToWorld,i.vertex).xyz;o.normal=UnityObjectToWorldNormal(i.normal);return o;}
  float4 frag(v2f i):SV_Target {
   float3 n=normalize(i.normal);
   float3 v=normalize(_WorldSpaceCameraPos-i.wp);
   // 用法线与视线夹角估算菲涅耳反射，掠射角越大，边缘反射越明显。
   float fres=pow(1-abs(dot(n,v)),3.0);
   // 依据反射方向与表面高度近似表现环境亮度和条形灯倒影。
   float3 r=reflect(-v,n);
   float y=i.wp.y+r.y*3;
   float env=saturate(.45+.38*r.y);
   float3 color=_Tint.rgb*(.7+env*.45)+float3(.11,.16,.19)*fres+.077*pow(abs(sin(y*1.31)),44);
   // 停电时压低玻璃亮度，透明度仍由材质底色和观察角度共同决定。
   return float4(color*(1-_StationPowerLoss*.7),saturate(_Tint.a+fres*.21));
  }
  ENDCG
 }
}
}

Shader "Hangzhou/Contact" {
SubShader {
 Tags {"Queue"="Transparent-40" "RenderType"="Transparent" "IgnoreProjector"="True"}
 Pass {
  Blend Zero SrcColor
  ZWrite Off Cull Off
  CGPROGRAM
  #pragma vertex vert
  #pragma fragment frag
  #include "UnityCG.cginc"
  struct tin {float4 vertex:POSITION; float2 uv:TEXCOORD0; float4 color:COLOR;};
  struct tfrag {float4 pos:SV_POSITION; float4 info:TEXCOORD0; float2 uv:TEXCOORD1;};
  tfrag vert(tin i){tfrag o;o.pos=UnityObjectToClipPos(i.vertex);o.uv=i.uv*2-1;o.info=i.color;return o;}
  float4 frag(tfrag i):SV_Target{
    float2 q=saturate((abs(i.uv)-i.info.rg)/max(.001,1-i.info.rg));
    float d=saturate(length(q));
    float a=1-i.info.b*(.6*pow(1-d,3)+.4*(1-smoothstep(0,1,d)));
    return float4(a,a,a,1);
  }
  ENDCG
 }
}
}

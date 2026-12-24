Shader "Hangzhou/StationGlass" {
Properties { _Tint("Tint", Color)=(.2,.32,.4,.49) }
SubShader {
 Tags {"Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True"}
 Pass {
  Blend SrcAlpha OneMinusSrcAlpha
  ZWrite Off Cull Off
  CGPROGRAM
  #pragma vertex vert
  #pragma fragment frag
  #include "UnityCG.cginc"
  struct v2f { float4 pos:SV_POSITION; float3 wp:TEXCOORD0; float3 normal:TEXCOORD1;};
  float4 _Tint;float _StationPowerLoss;
  v2f vert(appdata_base i){v2f o;o.pos=UnityObjectToClipPos(i.vertex);o.wp=mul(unity_ObjectToWorld,i.vertex).xyz;o.normal=UnityObjectToWorldNormal(i.normal);return o;}
  float4 frag(v2f i):SV_Target {
   float3 n=normalize(i.normal);
   float3 v=normalize(_WorldSpaceCameraPos-i.wp);
   float fres=pow(1-abs(dot(n,v)),3.0);
   float3 r=reflect(-v,n);
   float y=i.wp.y+r.y*3;
   float env=saturate(.45+.38*r.y);
   float3 color=_Tint.rgb*(.7+env*.45)+float3(.11,.16,.19)*fres+.077*pow(abs(sin(y*1.31)),44);
   return float4(color*(1-_StationPowerLoss*.7),saturate(_Tint.a+fres*.21));
  }
  ENDCG
 }
}
}

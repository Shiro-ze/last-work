Shader "Hangzhou/StationSurface" {
Properties {
    _Tint ("Finish", Color) = (1,1,1,1)
    _Kind ("Surface type", Float) = 0
    _Glow ("Lighting", Float) = 0
    _MainTex("Art", 2D) = "white" {}
}
SubShader {
    Tags { "RenderType"="Opaque" "Queue"="Geometry" }
    Pass {
        CGPROGRAM
        #pragma vertex vert
        #pragma fragment frag
        #pragma target 3.0
        #pragma multi_compile_fog
        #include "UnityCG.cginc"
        struct vin {float4 vertex:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; fixed4 color:COLOR;};
        struct vout {float4 pos:SV_POSITION; float3 world:TEXCOORD0; float3 norm:TEXCOORD1; float2 uv:TEXCOORD2; UNITY_FOG_COORDS(3) float4 color:COLOR;};
        float _Kind,_Glow,_StationPowerLoss; float4 _Tint;
        sampler2D _MainTex;
        vout vert(vin v) {
            vout o;
            o.pos=UnityObjectToClipPos(v.vertex);
            o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
            o.norm=UnityObjectToWorldNormal(v.normal);
            o.uv=v.uv; o.color=v.color;
            UNITY_TRANSFER_FOG(o,o.pos);
            return o;
        }
        float noise(float2 p){
            float3 q=frac(float3(p.xyx)*float3(.1031,.1030,.0973));
            q+=dot(q,q.yzx+33.33);return frac((q.x+q.y)*q.z);
        }
        float joints(float2 p, float s) {
            float2 fw=max(fwidth(p),.0002);
            float2 d=abs(frac(p+.5)-.5);
            float2 j=saturate((s-d)/fw+.5)*saturate(s*2/fw);
            return max(j.x,j.y);
        }
        float strip(float p,float w){float a=max(fwidth(p),.0008);return saturate((w-abs(frac(p+.5)-.5))/a+.5)*saturate(w*2/a);}
        float4 frag(vout i):SV_Target {
            float3 p=i.world,n=normalize(i.norm),v=normalize(_WorldSpaceCameraPos-p);
            float3 c=_Tint.rgb;
            float lit=_Glow;
            if(_Kind==4){c=i.color.rgb;lit=i.color.a;}
            float side=saturate(.79+.21*n.y-.067*n.x-.082*n.z);
            float3 light=lerp(float3(.91,.94,1),float3(1,.965,.91),.5+.48*sin(p.z*.76))*side;
            float spill=.86+.14*cos(p.z*1.0472);
            float rim=pow(1-saturate(dot(n,v)),3);
            if(_Kind==1 || _Kind==6){
                float2 q=p.xz/1.20;
                if(_Kind==6) q*=2;
                float grain=noise(floor(p.xz*246));
                float nearFade=saturate(1-length(p-_WorldSpaceCameraPos)*.093);
                c*=(.829+.082*noise(floor(q))+.21*(grain-.5)*nearFade)*(1-.52*joints(q,.0028));
                float2 r=p.xz-v.xz*3.78/max(.12,v.y);
                float bloom=strip(r.y/6,.068)*(.32+.68*strip(r.x/4,.355));
                float streak=strip((r.x+1.3)/4.5,.052);
                c*=.92+.08*spill;
                if(_Kind==1)c+=(bloom*.094+streak*.055)*(.37+rim)*(.78+grain*.27)+.046*rim;
                if(_Kind==6)c*=.985+.075*sin(p.z*.73);
                if(n.y<-.6)c*=.61;
            }else if(_Kind==2) {
                float2 q=float2(abs(n.x)>.5?p.z:p.x,p.y);
                c*=(1-.46*joints(q/float2(1.52,.80),.0028))*(.91+.13*spill);
            }else if(_Kind==3) {
                c*=(1-.4*joints(p.xz/float2(1.23,1.96),.005))*(.82+.18*spill);
            }else if(_Kind==5) {
                c*=tex2D(_MainTex,i.uv).rgb;lit=1;
            }else if(_Kind==7) {
                c*=.85+.15*strip(p.x*72,.2);
                if(abs(i.uv.y-.5)>.44 && abs(n.y)>.8)c=float3(.99,.65,.026);
            }else if(_Kind==8){
                c*=.92+.08*cos(p.x*88)*saturate(.08/max(.001,fwidth(p.x)));
            }else if(_Kind==9){
                c*=.78+.18*spill+.045*cos(p.x*2.75);c+=.025*rim;
            }else if(_Kind==10){
                c*=.85+.15*cos(4.0*(v.x+v.z)+p.y*3);c+=.029*rim;
            }
            float3 col=c*lerp(light,1.08,lit);
            col*=lerp(1,lerp(.13,.50,lit),saturate(_StationPowerLoss));
            float4 f=float4(col,1);
            UNITY_APPLY_FOG(i.fogCoord,f);
            return f;
        }
        ENDCG
    }
}
Fallback "Diffuse"
}

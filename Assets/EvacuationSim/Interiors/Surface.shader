// 站内不透明饰面共用一个着色器，按材质类型生成地砖、墙面、标牌和金属细节。
Shader "Hangzhou/StationSurface" {
Properties {
    _Tint ("Finish", Color) = (1,1,1,1)
    // 类型编号由 StationInteriors 设置，发光权重用于区分普通表面和灯光部件。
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
        // 传递世界坐标、法线、贴图坐标和顶点色，让相邻构件可以共用连续纹理。
        vout vert(vin v) {
            vout o;
            o.pos=UnityObjectToClipPos(v.vertex);
            o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
            o.norm=UnityObjectToWorldNormal(v.normal);
            o.uv=v.uv; o.color=v.color;
            UNITY_TRANSFER_FOG(o,o.pos);
            return o;
        }
        // 按二维位置生成稳定的伪随机值，用于模拟不同砖块的色差和表面细粒。
        float noise(float2 p){
            float3 q=frac(float3(p.xyx)*float3(.1031,.1030,.0973));
            q+=dot(q,q.yzx+33.33);return frac((q.x+q.y)*q.z);
        }
        // 用屏幕空间导数估算像素覆盖范围，减轻远处砖缝的锯齿和闪烁。
        float joints(float2 p, float s) {
            float2 fw=max(fwidth(p),.0002);
            float2 d=abs(frac(p+.5)-.5);
            float2 j=saturate((s-d)/fw+.5)*saturate(s*2/fw);
            return max(j.x,j.y);
        }
        // 一维周期条纹共用于灯带反光和踏面凹槽，线宽随投影范围平滑过渡。
        float strip(float p,float w){float a=max(fwidth(p),.0008);return saturate((w-abs(frac(p+.5)-.5))/a+.5)*saturate(w*2/a);}
        // 在世界空间计算视线、表面朝向和沿站体纵向变化的环境亮度。
        float4 frag(vout i):SV_Target {
            float3 p=i.world,n=normalize(i.norm),v=normalize(_WorldSpaceCameraPos-p);
            float3 c=_Tint.rgb;
            float lit=_Glow;
            // 合并构件使用顶点色保存底色，透明通道在这里代表发光权重。
            if(_Kind==4){c=i.color.rgb;lit=i.color.a;}
            float side=saturate(.79+.21*n.y-.067*n.x-.082*n.z);
            float3 light=lerp(float3(.91,.94,1),float3(1,.965,.91),.5+.48*sin(p.z*.76))*side;
            float spill=.86+.14*cos(p.z*1.0472);
            float rim=pow(1-saturate(dot(n,v)),3);
            // 两类地面按世界坐标分砖，细颗粒随观察距离增加逐渐淡出。
            if(_Kind==1 || _Kind==6){
                float2 q=p.xz/1.20;
                if(_Kind==6) q*=2;
                float grain=noise(floor(p.xz*246));
                float nearFade=saturate(1-length(p-_WorldSpaceCameraPos)*.093);
                c*=(.829+.082*noise(floor(q))+.21*(grain-.5)*nearFade)*(1-.52*joints(q,.0028));
                // 沿观察方向估算顶灯反射落点，再用周期条纹近似亮斑和反光带。
                float2 r=p.xz-v.xz*3.78/max(.12,v.y);
                float bloom=strip(r.y/6,.068)*(.32+.68*strip(r.x/4,.355));
                float streak=strip((r.x+1.3)/4.5,.052);
                c*=.92+.08*spill;
                if(_Kind==1)c+=(bloom*.094+streak*.055)*(.37+rim)*(.78+grain*.27)+.046*rim;
                if(_Kind==6)c*=.985+.075*sin(p.z*.73);
                if(n.y<-.6)c*=.61;
            }else if(_Kind==2) {
                // 依据墙面法线选择横向坐标，转角两面都以高度作为纵轴。
                float2 q=float2(abs(n.x)>.5?p.z:p.x,p.y);
                c*=(1-.46*joints(q/float2(1.52,.80),.0028))*(.91+.13*spill);
            }else if(_Kind==3) {
                c*=(1-.4*joints(p.xz/float2(1.23,1.96),.005))*(.82+.18*spill);
            }else if(_Kind==5) {
                // 站内图面按原始纹理坐标采样，提高发光权重以保持可读性。
                c*=tex2D(_MainTex,i.uv).rgb;lit=1;
            }else if(_Kind==7) {
                // 踏面以密集条纹表现凹槽，在上下边缘添加黄色提示。
                c*=.85+.15*strip(p.x*72,.2);
                if(abs(i.uv.y-.5)>.44 && abs(n.y)>.8)c=float3(.99,.65,.026);
            }else if(_Kind==8){
                c*=.92+.08*cos(p.x*88)*saturate(.08/max(.001,fwidth(p.x)));
            }else if(_Kind==9){
                c*=.78+.18*spill+.045*cos(p.x*2.75);c+=.025*rim;
            }else if(_Kind==10){
                // 金属高光随视角和高度变化，边缘额外提亮。
                c*=.85+.15*cos(4.0*(v.x+v.z)+p.y*3);c+=.029*rim;
            }
            // 先混合环境亮度和自发光，再统一施加停电影响并应用雾效。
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

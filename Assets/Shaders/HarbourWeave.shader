Shader "Orcos4/Harbour weave"
{
    Properties
    {
        [MainTexture] _BaseMap("Quaternius cloth",2D)="white"{}
        _Role("Insignia",Float)=0
        [Toggle(_PLATE)] _Plate("Metal fittings",Float)=0
        _MetalTint("Alloy", Color)=(.68,.74,.79,1)
        _Piping("Edge inlay", Color)=(.91,.73,.38,1)
        _Cull("Cull",Float)=2
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Canvas"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma shader_feature_local_fragment _ _PLATE
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _MetalTint, _Piping;
                half _Role, _Plate;
            CBUFFER_END
            struct Vertex { float4 p : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; float3 rest : TEXCOORD2; };
            struct Data
            {
                float4 p : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float3 rest : TEXCOORD3;
                half fog : TEXCOORD4;
            };
            Data Vert(Vertex v)
            {
                Data o;
                o.world=TransformObjectToWorld(v.p.xyz);
                o.p=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(v.n);
                o.uv=v.uv;
                o.rest=v.rest;
                o.fog=ComputeFogFactor(o.p.z);
                return o;
            }

            float stroke(float2 p, float2 a, float2 b)
            {
                float2 d=b-a;
                return length(p-a-d*saturate(dot(p-a,d)/dot(d,d)));
            }
            float crest(float2 p)
            {
                float2 q=float2(abs(p.x),p.y);
                if(_Role<.5) // North star
                {
                    float2 a=abs(p);
                    float4 arms=float4(a.x,a.y,abs(p.x+p.y),abs(p.x-p.y));
                    return min(max(arms.x,arms.y)*.19+min(arms.x,arms.y)-.135,
                            max(arms.z,arms.w)*.18+min(arms.z,arms.w)-.115);
                }
                if(_Role<1.5) // Anchor
                {
                    float d=abs(length(p-float2(0,.39))-.145)-.058;
                    d=min(d,stroke(q,float2(0,.26),float2(0,-.52))-.065);
                    d=min(d,stroke(q,float2(0,.12),float2(.26,.12))-.055);
                    d=min(d,stroke(q,float2(0,-.52),float2(.4,-.32))-.065);
                    return min(d,stroke(q,float2(.4,-.32),float2(.45,-.14))-.074);
                }
                if(_Role<2.5) // Three hits
                {
                    p.x-=.33*p.y;
                    return min(stroke(p,float2(0,-.53),float2(0,.52)),stroke(float2(abs(p.x),p.y),float2(.31,-.34),float2(.31,.35)))-.082;
                }
                if(_Role<3.5) // Flame with an ember cut-out
                {
                    q.x=abs(p.x-.11*sin(p.y*6));
                    float d=length(float2(q.x,p.y+.13))-.41;
                    d=min(d,max(.52*p.y+q.x-.32,-p.y-.14));
                    return max(d,.175-length(p+float2(0,.25)));
                }
                // Rift
                return min(abs(q.x*1.12+abs(p.y)*.78-.46)-.072,length(p)-.135);
            }

            half4 Frag(Data i):SV_Target
            {
                #if defined(_PLATE)
                // Transitions between reflected sand, dark water and sky make
                // the original armour bevels readable even without a probe.
                half3 n=normalize(i.normal);
                half3 v=GetWorldSpaceNormalizeViewDir(i.world);
                half3 reflected=reflect(-v,n);
                half horizon=smoothstep(-.17h,.14h,reflected.y);
                half3 indirect=lerp(half3(.24,.17,.118),half3(.62,.85,1.08),horizon);
                indirect+=smoothstep(.26h,.32h,reflected.y)*(1-smoothstep(.33h,.6h,reflected.y))*.48h;
                indirect*=.74h+.26h*abs(reflected.x+reflected.z*.4h);
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                half key=saturate(dot(n,sun.direction))*sun.shadowAttenuation;
                half rim=1-saturate(dot(n,v));
                float a=abs(i.rest.x);
                float band=lerp(a,i.rest.y,smoothstep(.66,.93,i.rest.y));
                // Two slim brass grooves follow the shoulder, cuff and boot
                // in bind space. Their width fades below a pixel.
                float groove=abs(frac(band*9.3+.38)-.5);
                float pixel=fwidth(band)*9.3;
                float gold=(1-smoothstep(.031,.059+min(.13,pixel),abs(groove-.124))) * saturate(1-pixel*1.72);
                half3 metal=lerp(_MetalTint.rgb,_Piping.rgb,gold);
                half3 col=metal*(half3(.131,.15,.191)+indirect*.83h+sun.color*key*.42h);
                col+=rim*rim*half3(.17,.21,.23);
                col+=sun.color*pow(saturate(dot(reflected,sun.direction)),65)*sun.shadowAttenuation*1.28h;
                return half4(MixFog(col,i.fog),1);
                #else
                half3 base=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb;
                float2 p=i.rest.xy;
                float2 badgePoint=(p-float2(0,.323))/.117;
                badgePoint.y=-badgePoint.y;
                float2 weave=p*1460;
                float fiber=sin(weave.x)*sin(weave.y+weave.x*.21);
                base*=1+fiber*.072*saturate(1-max(fwidth(weave.x),fwidth(weave.y))*.3);
                float soft=clamp(fwidth(badgePoint.x)+fwidth(badgePoint.y),.012,.22)*.47;
                float r=length(badgePoint);
                float seam=abs(r-.83);
                float threadLine=1-smoothstep(.04-soft,.04+soft,seam);
                float badge=(1-smoothstep(.98-soft,.98+soft,r))*smoothstep(.064,.090,i.rest.z);
                float mark=1-smoothstep(-soft,soft,crest(badgePoint));
                float thread=atan2(badgePoint.y,badgePoint.x)*29;
                float stitch=(1-smoothstep(.017-soft,.017+soft,abs(r-.938)))*smoothstep(-.3,.25,sin(thread));
                float ink=saturate(threadLine+mark+stitch*.85);
                half3 bronze=lerp(half3(.60h,.285h,.067h),half3(.99h,.77h,.33h),saturate(badgePoint.y*.55+.6));
                half3 dye=lerp(half3(.008h,.025h,.056h),bronze,ink);
                base=lerp(base,dye,badge);
                half3 n=normalize(i.normal);
                half3 v=GetWorldSpaceNormalizeViewDir(i.world);
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                half key=saturate(dot(n,sun.direction)*.85h+.15h)*sun.shadowAttenuation;
                half velvet=pow(1-saturate(dot(v,n)),3);
                half3 fill=half3(.45h,.50h,.585h)+n.y*.15h;
                half3 col=base*(fill+sun.color*key*.61h);
                half shine=pow(saturate(dot(n,SafeNormalize(sun.direction+v))),23);
                col+=sun.color*key*shine*(.025h+badge*ink*.39h)+velvet*half3(.053h,.057h,.066h);
                return half4(MixFog(col,i.fog),1);
                #endif
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}

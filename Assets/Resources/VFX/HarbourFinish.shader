Shader "Orcos4/Harbour finish"
{
    Properties
    {
        _Paint("Coachwork",Color)=(.12,.42,.68,1)
        _Marine("Marine finish",Float)=0
        _Cull("Cull mode",Float)=2
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Harbour"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Paint;
                half _Marine;
            CBUFFER_END

            struct Vertex
            {
                float4 p : POSITION;
                float3 n : NORMAL;
                half4 swatch : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Data
            {
                float4 vertex : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                float4 localFog : TEXCOORD2;
                half4 tint : COLOR;
            };
            Data Vert(Vertex v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Data o;
                o.world = TransformObjectToWorld(v.p.xyz);
                o.vertex = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(v.n);
                o.tint = half4(SRGBToLinear(v.swatch.rgb), v.swatch.a);
                o.localFog = float4(v.p.xyz, ComputeFogFactor(o.vertex.z));
                return o;
            }

            // Compact analytic horizon for curved paint and glass. The thin
            // vertical reflections break up the strip of bright sky at the quay.
            half3 Horizon(half3 ray)
            {
                half sky=smoothstep(-.07h,.21h,ray.y);
                half3 horizon=lerp(half3(.048,.108,.139),half3(.62,.85,.97),sky);
                horizon=lerp(horizon,half3(.108,.34,.64),smoothstep(.20h,.88h,ray.y));
                float a=ray.x*26.0 + ray.z*18.0;
                float reflection=1-smoothstep(.011,.028+min(.14,fwidth(a)),abs(frac(a)-.5));
                return horizon*(1-reflection*.37h*(1-smoothstep(.16h,.49h,abs(ray.y))));
            }

            half4 Frag(Data i):SV_Target
            {
                float3 p=i.localFog.xyz;
                half part=round(i.tint.a*255.0h);
                half3 base=i.tint.rgb;
                half3 n=normalize(i.normal);
                half3 v=GetWorldSpaceNormalizeViewDir(i.world);
                half3 reflected=reflect(-v,n);
                half3 env=Horizon(reflected);
                half rim=1-saturate(dot(n,v));
                half fresnel=rim*rim*(.45h+.55h*rim);
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                half shade=sun.shadowAttenuation;
                half direct=saturate(dot(n,sun.direction)*.85h+.15h)*shade;
                half gloss=.085h;
                half polish=.024h;
                half glow=0;
                half power=32;
                float joint=p.x*8.14;
                float derivative=fwidth(joint);
                float ripple=dot(p.xz,float2(32.4,1.98));
                float thread=dot(p.xz,float2(14.1,14.1));
                float threadFade=saturate(1-fwidth(thread)*1.5);
                if (part==1 || part==11)
                {
                    base=_Paint.rgb*lerp(base,half3(1,1,1),_Marine)*(part==11?.46h:1.0h);
                    polish=.134h;
                    gloss=.79h;
                    power=85;
                }
                else if (part==2)
                {
                    polish=.59h;
                    gloss=1.61h;
                    power=98;
                }
                else if (part==3)
                {
                    half band=smoothstep(.19h,.29h,reflected.y)*(1-smoothstep(.31h,.43h,reflected.y));
                    base*=.43h;
                    env*=half3(.43,.64,.78)*(.88h+band*.49h);
                    gloss=1.18h;
                    power=91;
                    polish=.53h;
                }
                else if (part==4)
                {
                    float d=abs(frac(joint)-.5);
                    float seam=(1-smoothstep(.011,.023+min(.09,derivative),d))*saturate(1-derivative);
                    float grain=sin(ripple+sin(ripple*2.7)*.75);
                    base*=1-.76*seam+.086*grain*saturate(1-derivative*3);
                    gloss=.072h;
                }
                else if (part==5 || part==6 || part==7)
                {
                    float d=abs(frac(thread)-.5);
                    base*=1-.19*threadFade*(1-smoothstep(.013,.085,d));
                    polish=.013h;
                    gloss=.041h;
                }
                else if (part==8)
                {
                    gloss=1.05h;
                    glow=.24h;
                    power=69;
                }
                else if (part==0 && _Marine>.5h)
                {
                    polish=.065h;
                    gloss=.31h;
                    power=67;
                }
                half3 ambient=lerp(half3(.225,.216,.188),half3(.60,.704,.784),saturate(n.y*.51h+.52h));
                half3 diffuse=base*(ambient+sun.color*direct*.66h+glow);
                half3 colour=lerp(diffuse,env,saturate(polish*(.75h+fresnel*1.35h)+fresnel*.061h));
                half spec=pow(saturate(dot(reflected,sun.direction)),power);
                colour+=sun.color*spec*gloss*shade;
                // Ground bounce and contact at the waterline and tyre patches.
                colour*=lerp(.57h,1.0h,smoothstep(-.02h,.51h,p.y));
                return half4(MixFog(colour,i.localFog.w),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}

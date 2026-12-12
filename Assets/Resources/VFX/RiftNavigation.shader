Shader "Orcos4/Rift Navigation"
{
    Properties
    {
        _Alert("Alert", Range(0,1))=0
        _Layer("Layer", Float)=0
    }
    SubShader
    {
        Tags { "Queue"="Transparent-5" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Compass"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half _Alert;
                half _Layer;
            CBUFFER_END
            struct Varyings
            {
                float4 clip:SV_POSITION;
                float2 uv:TEXCOORD0;
                float3 world:TEXCOORD1;
                float3 normal:TEXCOORD2;
            };
            Varyings Vert(float3 position:POSITION,float2 uv:TEXCOORD0,float3 normal:NORMAL)
            {
                Varyings o;
                o.clip=TransformObjectToHClip(position);
                o.uv=uv;
                o.world=TransformObjectToWorld(position);
                o.normal=TransformObjectToWorldNormal(normal);
                return o;
            }
            float Line(float d, float thickness, float aa) { return 1-smoothstep(thickness,thickness+aa,abs(d)); }
            half4 Frag(Varyings i):SV_Target
            {
                half3 aqua=lerp(half3(.016,.86,1),half3(1,.21,.03),_Alert);
                float3 view=GetWorldSpaceNormalizeViewDir(i.world);
                float t=_Time.y;
                if (_Layer>.5)
                {
                    half3 n=normalize(i.normal);
                    if (_Layer<1.5)
                    {
                        // Only the front of the sphere. The core occludes the centre.
                        half a=1-smoothstep(.27,.75,1-saturate(dot(view,n)));
                        return half4(aqua,.27*a);
                    }
                    float spec=pow(saturate(dot(n,normalize(view+float3(-.25,.84,.42)))),14);
                    float bands=saturate(dot(n,half3(.3,.88,.25))*.75+.41);
                    half3 brass=lerp(half3(.19,.064,.019),half3(1,.63,.11),bands);
                    half3 alloy=lerp(half3(.008,.11,.21),aqua,bands);
                    half3 rim=lerp(brass,alloy,step(2.5,_Layer));
                    rim+=half3(1,.96,.78)*(spec*.9+smoothstep(.96,1.0,cos(i.uv.x*25.13274-t))*.32);
                    return half4(rim,1);
                }

                float2 p=i.uv*2-1;
                float r=length(p);
                float aa=max(.002,fwidth(r)*.9);
                float a=atan2(p.y,p.x+.00001);
                float ring=Line(r-.835,.009,aa)+Line(r-.73,.004,aa);
                float turns=a/6.2831853;
                float tick=Line(frac(turns*48+.5)-.5,.047,aa*6);
                tick*=smoothstep(.742,.755,r)*(1-smoothstep(.799,.81,r));
                float arc=Line(r-.893,.015,aa)*smoothstep(.06,.18,abs(sin(a*4-.32*t)));
                float2 q=abs(p);
                float longPoint=max(q.x,q.y)*.13+min(q.x,q.y);
                float2 d=abs(float2(p.x+p.y,p.x-p.y))*.707107;
                float shortPoint=max(d.x,d.y)*.13+min(d.x,d.y);
                float star=1-smoothstep(.079,.079+aa,longPoint);
                star=max(star,.7*(1-smoothstep(.053,.053+aa,shortPoint)));
                float glint=pow(.5+.5*cos(a*3-t*1.28),16.0);
                float ink=Line(r-.835,.025,aa)+Line(r-.73,.014,aa)+Line(r-.89,.038,aa)*arc;
                float halo=exp(-r*r*5.7);
                float disc=(1-smoothstep(.815,.846,r));
                half3 gold=half3(1,.73,.25);
                half3 color=lerp(half3(.012,.065,.132),aqua,halo*.6);
                color=lerp(color,aqua,saturate(ring+tick+shortPoint*star));
                color=lerp(color,gold,saturate(star+arc+tick*.38));
                color+=.26*glint*(arc+ring+star);
                return half4(color,saturate(.37*disc+ink*.6+star+arc+ring+tick+.19*halo));
            }
            ENDHLSL
        }
    }
}

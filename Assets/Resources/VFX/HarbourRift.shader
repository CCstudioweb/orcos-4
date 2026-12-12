Shader "Orcos4/Harbour Rift"
{
    Properties { _Alert("Alert", Range(0,1))=0 }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Current"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half _Alert;
            CBUFFER_END
            struct Varyings
            {
                float4 clip:SV_POSITION;
                float2 disk:TEXCOORD0;
            };
            Varyings Vert(float3 position:POSITION)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(position);
                float3 center = TransformObjectToWorld(0);
                float3 view = GetWorldSpaceNormalizeViewDir(center);
                float3 x = normalize(cross(float3(0,1,.0001),view));
                float3 y = cross(view,x);
                float3 unit = normalize(world-center);
                o.disk = float2(dot(unit,x),dot(unit,y));
                o.clip = TransformWorldToHClip(world);
                return o;
            }

            half4 Frag(Varyings i):SV_Target
            {
                float t=_Time.y;
                float2 p=i.disk;
                float r=max(length(p),.0001);
                float theta=atan2(p.y,p.x+.00001);
                float waves=theta*3+r*12-t*1.86+.44*sin(4*theta+r*8+t*.93);
                float crest=.5+.5*sin(waves);
                float ridges=sin(waves*2.0+1.6*sin(3*r+t*2)+r*7);
                float silk=pow(saturate(crest),7.0) + .55*pow(saturate(ridges),9.0);
                half3 dark=lerp(half3(.005,.028,.115),half3(.18,.012,.016),_Alert);
                half3 azure=lerp(half3(.00,.32,.82),half3(1,.123,.028),_Alert);
                half3 light=lerp(half3(.18,.97,1),half3(1,.71,.22),_Alert);
                half3 color=lerp(dark,azure,saturate(.13+.31*crest+.19*ridges+r*.24));
                color=lerp(color,light,saturate(silk*(.25+.74*r)));
                float lip=smoothstep(.86,.994,r);
                color+=lip*light*.82;
                float curl=r-.27+.054*sin(theta*3-t*2+r*4);
                color+=light*(.44*exp(-16*abs(curl))+.22*exp(-24*abs(r-.76)));
                // A slender four-point glint at the heart, with a bright horizon.
                float core=exp(-r*7.7);
                float flare=exp(-abs(p.x)*69.0-abs(p.y)*6.8)+exp(-abs(p.y)*84.0-abs(p.x)*5.8);
                color+=half3(.83,.99,1)*((2.3*core+.75*flare)*(.96+.09*sin(t*3)));
                color=lerp(color,half3(.94,1,1),smoothstep(.963,.992,r));
                return half4(color,1);
            }
            ENDHLSL
        }
    }
}

Shader "Salou/TerrassaPool"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct Varyings { float4 clip:SV_POSITION; float3 world:TEXCOORD0; half fog:TEXCOORD1; };
            Varyings Vert(float3 position:POSITION)
            {
                Varyings o;
                o.world=TransformObjectToWorld(position);
                o.clip=TransformWorldToHClip(o.world);
                o.fog=ComputeFogFactor(o.clip.z);
                return o;
            }
            float2 swell(float2 p, float t)
            {
                return sin(p+sin(p.yx*1.41+t*.6)+t) + .47*sin(p.yx*2.35-t*1.4+sin(p));
            }
            half4 Frag(Varyings input):SV_Target
            {
                float2 p=input.world.xz;
                float t=_Time.y*.76;
                float3 view=GetWorldSpaceNormalizeViewDir(input.world);
                float2 slope=swell(p*4,t)+.34*swell(p*12,-t);
                float3 n=normalize(float3(slope.x*.065,1,slope.y*.065));
                float2 floorPos=p-view.xz*.78+ .049*slope;
                float2 uv=floorPos*9;
                float2 edge=abs(frac(uv)-.5);
                float aa=max(.01,max(fwidth(uv.x),fwidth(uv.y)));
                float grout=smoothstep(.463-aa*.45,.463+aa*.45,max(edge.x,edge.y))*saturate(1-aa);
                float2 caustic=swell(floorPos*5.2,t*.53)+swell(floorPos.yx*4.3,-t*.47);
                float light=pow(saturate(1-abs(caustic.x*caustic.y)*.55),6);
                Light sun=GetMainLight(TransformWorldToShadowCoord(input.world));
                float3 water=float3(.018,.36,.44)+float3(.12,.32,.26)*(light*.62+grout*.28+.17*slope.y);
                water*=.68+.32*sun.shadowAttenuation;
                float fresnel=pow(1-saturate(dot(view,n)),3);
                float3 sky=lerp(float3(.45,.74,.91),float3(.96,.97,1),saturate(.6+slope.x*.32));
                float spec=pow(saturate(dot(n,normalize(sun.direction+view))),180);
                return half4(MixFog(lerp(water,sky,.05+.61*fresnel)+spec*sun.color*sun.shadowAttenuation,input.fog),1);
            }
            ENDHLSL
        }
    }
}


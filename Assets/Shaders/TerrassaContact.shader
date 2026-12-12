Shader "Salou/TerrassaContact"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-5" }
        Pass
        {
            Blend Zero OneMinusSrcAlpha
            ZWrite Off
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Varyings { float4 clip:SV_POSITION; float2 uv:TEXCOORD0; };
            Varyings Vert(float3 position:POSITION,float2 uv:TEXCOORD0)
            {
                Varyings o;
                o.clip=TransformObjectToHClip(position);
                o.uv=uv;
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                half a=saturate(1-dot(i.uv,i.uv));
                return half4(0,0,0,.39*a*a);
            }
            ENDHLSL
        }
    }
}

Shader "Orcos4/SalouSigns"
{
    Properties { _MainTex ("Font", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZTest LEqual ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            struct Data { float4 position:SV_POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            Data vert(float4 vertex:POSITION, float2 uv:TEXCOORD0, half4 color:COLOR)
            {
                Data o;
                o.position=TransformObjectToHClip(vertex.xyz);
                o.uv=uv;
                o.color=color;
                return o;
            }
            half4 frag(Data i):SV_Target
            {
                i.color.a *= SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv).a;
                return i.color;
            }
            ENDHLSL
        }
    }
}

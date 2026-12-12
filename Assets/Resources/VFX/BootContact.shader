Shader "Orcos4/Boot Contact"
{
    SubShader
    {
        Tags { "Queue"="Transparent-35" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Occlusion"
            ZWrite Off
            Cull Off
            Offset -1, -1
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _LeftBoot;
                float4 _RightBoot;
                float _Opacity;
            CBUFFER_END
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 local : TEXCOORD0;
            };
            Varyings Vert(float3 position : POSITION)
            {
                Varyings o;
                o.pos = TransformObjectToHClip(position);
                o.local = position.xz;
                return o;
            }
            half Contact(float2 p, float4 foot)
            {
                float2 v = (p-foot.xy) * float2(5.2,3.55);
                half falloff = saturate(1-dot(v,v));
                return falloff * falloff * foot.z;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float2 scaled = i.local * float2(1.37,1.97);
                half ambient = saturate(1-dot(scaled,scaled));
                half contact = max(Contact(i.local,_LeftBoot),Contact(i.local,_RightBoot));
                return half4(.026,.034,.059, _Opacity * (.24 * ambient * ambient + .50 * contact));
            }
            ENDHLSL
        }
    }
}

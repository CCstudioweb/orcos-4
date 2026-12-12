Shader "Orcos4/Trap Preview"
{
    Properties { _BaseColor("Color", Color)=(.1,.95,.8,.49) }
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Plan"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END
            struct Varyings
            {
                float4 position:SV_POSITION;
                float3 world:TEXCOORD0;
                half3 normal:TEXCOORD1;
                float height:TEXCOORD2;
            };
            Varyings Vert(float3 position:POSITION, float3 normal:NORMAL)
            {
                Varyings o;
                o.world = TransformObjectToWorld(position);
                o.position = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(normal);
                o.height = position.y;
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                half3 n=normalize(i.normal);
                half rim=1-saturate(dot(n,GetWorldSpaceNormalizeViewDir(i.world)));
                half facing=saturate(dot(n,half3(-.44,.78,.42))*.56+.44);
                half scan=1-smoothstep(.012,.065,abs(frac(i.height*.58-_Time.y*.52)-.5));
                half3 tint=lerp(_BaseColor.rgb*(.62+facing*.42),half3(.94,1,1),rim*rim*.64+scan*.24);
                return half4(tint,saturate(_BaseColor.a+rim*.28+scan*.14));
            }
            ENDHLSL
        }
    }
}

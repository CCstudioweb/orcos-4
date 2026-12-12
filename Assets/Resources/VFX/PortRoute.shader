Shader "Orcos4/Port Route"
{
    SubShader
    {
        Tags { "Queue" = "Transparent-12" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Course"
            Cull Off
            ZWrite Off
            Offset -1, -1
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Varyings
            {
                float4 clip : SV_POSITION;
                half4 color : COLOR0;
            };

            Varyings Vert(float3 position:POSITION, float2 info:TEXCOORD0, half4 tint:COLOR)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(position);
                float eye = distance(world, GetCameraPositionWS());
                float pulse = saturate(1.0 - abs(frac(info.x * .054 - _Time.y * .48) - .5) * 5);
                o.clip = TransformWorldToHClip(world);
                half brightness = .54 + .46 * pulse;
                o.color = half4(lerp(tint.rgb, half3(1,.98,.89), pulse * info.y * .46), tint.a * brightness * (1-smoothstep(29,63,eye)));
                return o;
            }
            half4 Frag(Varyings i) : SV_Target { return i.color; }
            ENDHLSL
        }
    }
}

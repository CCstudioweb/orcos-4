Shader "Orcos4/PortCombat"
{
    SubShader
    {
        Tags { "Queue"="Transparent+64" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Vertex { float3 p: POSITION; half4 color: COLOR; float3 fx: TEXCOORD0; };
            struct Varyings { float4 pos: SV_POSITION; half4 color: COLOR; half3 fx: TEXCOORD0; };
            Varyings Vert(Vertex i)
            {
                Varyings o;
                o.pos = TransformObjectToHClip(i.p);
                o.color = i.color;
                o.fx = i.fx;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half2 xy = i.fx.xy;
                half mode = i.fx.z;
                half v = abs(xy.y);
                half falloff = saturate(1.0h - v);
                half peak = saturate(1.0h - v * 5.2h);
                half opacity;
                if (mode < 0.5h)
                {
                    half2 p = abs(half2(xy.x*2-1, xy.y));
                    half d = dot(p,p);
                    half glow = saturate(1-d);
                    half rays = saturate(1-min(p.x, p.y)*24) * glow;
                    peak = saturate(1-d*20 + rays*.6h);
                    opacity = glow*glow*(.36h + .57h*peak) + rays*.55h;
                }
                else if (mode < 1.5h)
                {
                    half tip = saturate(min(xy.x*4,(1-xy.x)*1.6h));
                    opacity = saturate((tip - v)*4.0h);
                }
                else if (mode < 2.5h)
                {
                    peak = saturate(1-abs(xy.y-.47h)*6);
                    opacity = saturate(falloff*.66h + peak*.9h);
                }
                else
                {
                    opacity = saturate(xy.x*1.35h)*(falloff*falloff*.72h + peak*.72h);
                }
                half3 col = lerp(i.color.rgb, half3(1,.99h,.92h), peak*.77h);
                return half4(col, saturate(opacity * i.color.a));
            }
            ENDHLSL
        }
    }
}

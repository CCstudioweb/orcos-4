Shader "Hidden/Orcos4/Harbour mirror"
{
    Properties { _Timber("Decking",Float)=0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off
            ZWrite On
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half _Timber;
            CBUFFER_END
            struct Vertex
            {
                float4 p : POSITION;
                half3 n : NORMAL;
                half4 rgba : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Data
            {
                float4 clipPos : SV_POSITION;
                half4 color : COLOR;
                float height : TEXCOORD0;
            };
            Data Vert(Vertex v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Data o;
                float3 w=TransformObjectToWorld(v.p.xyz);
                o.height=w.y;
                w.y=-w.y;
                o.clipPos=TransformWorldToHClip(w);
                half3 n=TransformObjectToWorldNormal(v.n);
                half kind=round(v.rgba.a*255);
                half3 body=SRGBToLinear(v.rgba.rgb);
                if (kind==1 || kind==11) body=half3(.021,.083,.15);
                body=lerp(body,half3(.26,.17,.092),_Timber);
                half falloff=.52h+.47h*saturate(dot(n,_MainLightPosition.xyz));
                o.color=half4(body*half3(.68,.88,.92)*falloff,saturate(1-w.y*(-.059)));
                return o;
            }
            half4 Frag(Data i):SV_Target
            {
                clip(i.height+.035);
                return i.color;
            }
            ENDHLSL
        }
    }
}

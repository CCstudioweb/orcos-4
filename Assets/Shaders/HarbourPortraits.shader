Shader "Orcos4/Harbour portraits"
{
    Properties
    {
        [MainTexture] _BaseMap("Portrait",2D)="white"{}
        _Skin("Skin",Color)=(.69,.45,.36,1)
        _Gain("Exposure and tint",Vector)=(1,1,1,0)
        _Cull("Cull",Float)=2
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Portrait"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _Skin, _Gain;
            CBUFFER_END
            struct Vertex
            {
                float4 p : POSITION;
                float3 n : NORMAL;
                half4 paint : COLOR;
                float2 uv : TEXCOORD0;
                float2 info : TEXCOORD1;
            };
            struct Data
            {
                float4 p : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                float4 detail : TEXCOORD2;
                half4 paint : COLOR;
                half fog : TEXCOORD3;
            };
            Data Vert(Vertex v)
            {
                Data o;
                o.world=TransformObjectToWorld(v.p.xyz);
                o.p=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(v.n);
                o.detail=float4(v.uv,v.info);
                o.paint=v.paint;
                o.fog=ComputeFogFactor(o.p.z);
                return o;
            }

            half4 Frag(Data i):SV_Target
            {
                float2 uv=i.detail.xy;
                half kind=i.detail.z;
                half3 n=normalize(i.normal);
                half3 view=GetWorldSpaceNormalizeViewDir(i.world);
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                half key=saturate(dot(n,sun.direction)*.73h+.27h);
                half3 h=SafeNormalize(sun.direction+view);
                half spec=saturate(dot(n,h));
                half rim=1-saturate(dot(n,view));
                half light=sun.shadowAttenuation*.87h+.13h;
                half3 fill=half3(.77h,.79h,.84h)+n.y*.18h;
                half3 sunlit=sun.color*(key*light*.49h);
                half3 col;
                if(kind<.5h)
                {
                    half3 face=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,uv).rgb*_Gain.xyz;
                    half luma=dot(face,half3(.27h,.60h,.13h));
                    face=lerp(face,luma.xxx,.093h);
                    // The photographs already contain directional light. Reduce
                    // extreme contrast in shadow without washing out the eyes.
                    face=face/(1+.38h*face) + sqrt(saturate(face)) * _Gain.w;
                    col=lerp(face,_Skin.rgb,saturate(i.detail.w));
                    col*=fill+sunlit*.79h;
                    col+=pow(spec,20)*.048h*light + rim*rim*.028h;
                }
                else if (kind>5.5h)
                {
                    col=half3(.067,.038,.023)*(fill+sunlit)*i.detail.w;
                }
                else if (abs(kind-2)<.3h)
                {
                    col=_Skin.rgb*(fill+sunlit*.77h)*i.detail.w;
                    col+=pow(spec,18)*.028h*light;
                }
                else
                {
                    bool frame=abs(kind-3)<.2h || kind>4.5h;
                    half3 dye=SRGBToLinear(i.paint.rgb);
                    half detail=1;
                    if(!frame)
                    {
                        float angle=uv.x*68 + sin(uv.y*5.4)*.68;
                        detail+=.08h*sin(angle)*saturate(1-fwidth(angle)*.37);
                    }
                    col=dye*(fill*.91h+sunlit*1.25h)*detail;
                    half sheen=frame ? pow(spec,50)*.43h : pow(spec,13)*.056h;
                    col+=sun.color*sheen*light + half3(.068,.070,.081)*rim*rim*(.48h+.52h*key);
                }
                return half4(MixFog(col,i.fog),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}

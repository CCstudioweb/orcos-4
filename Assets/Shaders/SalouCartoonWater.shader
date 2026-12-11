Shader "Orcos4/SalouCartoonWater"
{
    Properties
    {
        _ShallowColor ("Shallow Turquoise", Color) = (0.11, 0.67, 0.75, 1)
        _MidColor ("Mediterranean Azure", Color) = (0.05, 0.48, 0.68, 1)
        _DeepColor ("Deep Mediterranean", Color) = (0.03, 0.27, 0.49, 1)
        _FoamColor ("Foam Highlight", Color) = (0.91, 0.98, 1.0, 1)
        _SkyTint ("Fresnel Sky Tint", Color) = (0.58, 0.84, 0.99, 1)
        _WaveScale ("Wave Scale", Float) = 0.14
        _WaveSpeed ("Wave Speed", Float) = 0.55
        _FoamStrength ("Foam Strength", Range(0, 1)) = 0.82
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 worldPos : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _MidColor;
                half4 _DeepColor;
                half4 _FoamColor;
                half4 _SkyTint;
                float _WaveScale;
                float _WaveSpeed;
                float _FoamStrength;
            CBUFFER_END

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float valueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = hash21(i);
                float b = hash21(i + float2(1.0, 0.0));
                float c = hash21(i + float2(0.0, 1.0));
                float d = hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float waveFbm(float2 p)
            {
                float v = 0.0;
                float a = 0.55;
                float2x2 rot = float2x2(0.80, -0.60, 0.60, 0.80);
                for (int i = 0; i < 3; i++)
                {
                    v += a * valueNoise(p);
                    p = mul(rot, p) * 2.04 + float2(7.3, 11.7);
                    a *= 0.48;
                }
                return v;
            }

            float distToSegment(float2 p, float2 a, float2 b)
            {
                float2 pa = p - a;
                float2 ba = b - a;
                float h = saturate(dot(pa, ba) / max(dot(ba, ba), 0.0001));
                return length(pa - ba * h);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 wp = TransformObjectToWorld(IN.positionOS.xyz);
                float t = _Time.y * _WaveSpeed;
                float wA = sin(wp.x * 0.19 + wp.z * 0.14 + t * 1.9);
                float wB = cos(wp.x * 0.11 - wp.z * 0.23 + t * 1.4);
                wp.y += (wA + wB) * 0.045;
                OUT.worldPos = wp;
                OUT.positionHCS = TransformWorldToHClip(wp);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 xz = IN.worldPos.xz;
                float t = _Time.y * _WaveSpeed;

                // Dual-layer scrolling organic stylized Mediterranean waves
                float2 uv1 = xz * _WaveScale + float2(t * 0.34, t * 0.22);
                float2 uv2 = xz * (_WaveScale * 1.65) + float2(-t * 0.28, t * 0.31);
                float n1 = waveFbm(uv1);
                float n2 = waveFbm(uv2);
                float combined = n1 * 0.58 + n2 * 0.42;

                // Distance to Salou harbor quays, breakwater, and wooden pontoons for subtle shore/pier foam
                float dNorthQuay = distToSegment(xz, float2(-41.0, -65.5), float2(31.3, -71.5));
                float dEastQuay = distToSegment(xz, float2(31.3, -71.5), float2(52.2, -193.0));
                float dEspigon = distToSegment(xz, float2(48.0, -204.0), float2(-132.0, -196.0));
                float dPierA = distToSegment(xz, float2(-20.6, -61.0), float2(-25.5, -147.3));
                float dPierB = distToSegment(xz, float2(4.4, -65.6), float2(4.2, -155.0));
                float dBeachW = distToSegment(xz, float2(-115.0, -49.0), float2(-260.0, -15.0));
                float dBeachE = distToSegment(xz, float2(70.0, -140.0), float2(290.0, -135.0));

                float dShore = min(min(min(dNorthQuay, dEastQuay), dEspigon), min(min(dPierA, dPierB), min(dBeachW, dBeachE)));

                // Shallow turquoise inside marina & near beaches -> Mid azure -> Deep Mediterranean offshore
                float harborShallow = saturate(1.0 - dShore / 26.0);
                float offshoreDepth = saturate((-xz.y - 95.0) / 170.0);
                float depthT = saturate(offshoreDepth * 0.85 + (1.0 - harborShallow) * 0.45);

                half3 baseCol = lerp(_ShallowColor.rgb, _MidColor.rgb, saturate(depthT * 1.45));
                baseCol = lerp(baseCol, _DeepColor.rgb, saturate((depthT - 0.45) * 1.8));

                // Subtle cartoon-stepped wave bands (crisp stylized highlights, no polka dots)
                float band1 = smoothstep(0.56, 0.62, combined);
                float band2 = smoothstep(0.68, 0.73, combined);
                baseCol = lerp(baseCol, baseCol + half3(0.05, 0.11, 0.13), band1 * 0.55);

                // Animated shore & pontoon edge foam ribbons
                float shoreWave = sin(dShore * 2.2 - t * 3.0 + n1 * 4.2);
                float innerFoam = (1.0 - smoothstep(1.2, 3.8 + n2 * 1.6, dShore));
                float outerFoam = (1.0 - smoothstep(3.2, 7.5, dShore)) * smoothstep(0.45, 0.72, shoreWave);
                float shoreFoam = saturate(innerFoam * 0.92 + outerFoam * 0.52);

                // Soft Fresnel sky reflection + sunlit cartoon water glints
                float3 viewDir = normalize(_WorldSpaceCameraPos.xyz - IN.worldPos);
                float3 waveNormal = normalize(float3((n1 - 0.5) * 0.28, 1.0, (n2 - 0.5) * 0.28));
                float fresnel = pow(1.0 - saturate(dot(waveNormal, viewDir)), 3.2);

                float3 sunDir = normalize(float3(0.36, 0.68, 0.63));
                float3 halfVec = normalize(sunDir + viewDir);
                float spec = smoothstep(0.965, 0.985, dot(waveNormal, halfVec));

                half3 col = lerp(baseCol, _SkyTint.rgb, fresnel * 0.34);
                col = lerp(col, _FoamColor.rgb, saturate((band2 * 0.22 + shoreFoam * 0.78) * _FoamStrength));
                col += _FoamColor.rgb * (spec * 0.48);

                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}

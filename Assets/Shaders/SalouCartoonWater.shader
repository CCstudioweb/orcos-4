Shader "Orcos4/SalouCartoonWater"
{
    Properties
    {
        [HideInInspector] _MooringStrength ("Local reflections",Float) = 0
        _ShallowColor ("Shallow Turquoise", Color) = (0.09, 0.72, 0.79, 1)
        _MidColor ("Mediterranean Azure", Color) = (0.04, 0.50, 0.72, 1)
        _DeepColor ("Deep Mediterranean", Color) = (0.02, 0.25, 0.49, 1)
        _FoamColor ("Foam Highlight", Color) = (0.94, 0.99, 1.0, 1)
        _SkyTint ("Fresnel Sky Tint", Color) = (0.56, 0.84, 1.0, 1)
        _WaveHeight ("Wave height", Float) = 0.048
        _WaveScale ("Wave Scale", Float) = 0.15
        _WaveSpeed ("Wave Speed", Float) = 0.62
        _FoamStrength ("Foam Strength", Range(0, 1)) = 0.84
        _SparkleStrength ("Sun Sparkle Strength", Range(0, 2)) = 1.05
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
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_MooringMirror);
            SAMPLER(sampler_MooringMirror);

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                float fogFactor : TEXCOORD1;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _MidColor;
                half4 _DeepColor;
                half4 _FoamColor;
                half4 _SkyTint;
                float _MooringStrength;
                float _WaveScale;
                float _WaveHeight;
                float _WaveSpeed;
                float _FoamStrength;
                float _SparkleStrength;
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
                float wC = sin((wp.x - wp.z) * 0.31 + t * 2.3) * 0.35;
                wp.y += (wA + wB + wC) * _WaveHeight;
                OUT.worldPos = wp;
                OUT.positionHCS = TransformWorldToHClip(wp);
                OUT.fogFactor = ComputeFogFactor(OUT.positionHCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 xz = IN.worldPos.xz;
                float t = _Time.y * _WaveSpeed;

                // Dual-layer scrolling organic stylized Mediterranean waves
                xz += float2(0, .055 * sin(xz.x * 2.4 + t));
                float2 uv1 = xz * _WaveScale + float2(t * 0.36, t * 0.24);
                float2 uv2 = xz * (_WaveScale * 1.72) + float2(-t * 0.30, t * 0.33);
                float n1 = waveFbm(uv1);
                float n2 = waveFbm(uv2);
                float combined = n1 * 0.56 + n2 * 0.44;

                // Crisp high-frequency micro-ripple for sunlit sparkle glints
                float micro = valueNoise(xz * 0.95 + float2(t * 0.9, -t * 0.7)) * valueNoise(xz * 1.35 + float2(-t * 0.6, t * 0.8));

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
                float harborShallow = saturate(1.0 - dShore / 30.0);
                float offshoreDepth = saturate((-xz.y - 95.0) / 175.0);
                float depthT = saturate(offshoreDepth * 0.85 + (1.0 - harborShallow) * 0.44);

                half3 baseCol = lerp(_ShallowColor.rgb, _MidColor.rgb, saturate(depthT * 1.40));
                baseCol = lerp(baseCol, _DeepColor.rgb, saturate((depthT - 0.42) * 1.85));

                // Subtle sunlit shallow-water caustic shimmer near quays & beaches
                float caustics = smoothstep(0.46, 0.72, n1 * n2 * 1.85) * harborShallow;
                baseCol += half3(0.06, 0.16, 0.14) * caustics;

                // Short wind waves above deep, sheltered water.
                baseCol *= half3(.42, .61, .65);
                float band1 = smoothstep(0.55, 0.62, combined);
                float band2 = smoothstep(0.68, 0.74, combined);
                baseCol = lerp(baseCol, baseCol + half3(0.05, 0.12, 0.14), band1 * 0.16);

                // Animated shore & pontoon edge foam ribbons
                float shoreWave = sin(dShore * 2.2 - t * 3.1 + n1 * 4.2);
                float innerFoam = (1.0 - smoothstep(0.05, 0.45 + n2 * 0.85, dShore));
                float outerFoam = (1.0 - smoothstep(0.35, 1.7, dShore)) * smoothstep(0.45, 0.72, shoreWave);
                float shoreFoam = saturate(innerFoam * 0.44 + outerFoam * 0.22);

                // Soft Fresnel sky reflection + dual-tier sunlit sparkle glints (pairs cleanly with ACES + subtle Bloom)
                float3 viewDir = normalize(_WorldSpaceCameraPos.xyz - IN.worldPos);
                float ripple = valueNoise(xz * float2(1.7, 7.5) + float2(t, -t*1.7)) - .5;
                float crossWind = valueNoise(xz * float2(5.3,1.3) + float2(-t*1.03,t*.87)) - .5;
                float3 waveNormal = normalize(float3((n1 - .5)*.15 + ripple*.055 + crossWind*.095,
                    1, (n2 - .5)*.19 + ripple*.205 + crossWind*.053));
                float fresnel = pow(1.0 - saturate(dot(waveNormal, viewDir)), 3.0);

                float3 sunDir = normalize(_MainLightPosition.xyz);
                float3 halfVec = normalize(sunDir + viewDir);
                float ndh = saturate(dot(waveNormal, halfVec));
                float specBroad = smoothstep(0.955, 0.985, ndh);
                float specGlint = smoothstep(0.972, 0.994, ndh) * smoothstep(0.34, 0.62, micro);

                float3 sky = lerp(half3(.101,.306,.548),_SkyTint.rgb,fresnel);
                half3 col = lerp(baseCol, sky, fresnel * .66 + .061);
                if (_MooringStrength > .5)
                {
                    float2 screen = GetNormalizedScreenSpaceUV(IN.positionHCS);
                    float2 dist = float2(waveNormal.x*.063,waveNormal.z*.119);
                    float2 wobble = float2(crossWind*.0019,ripple*.0058);
                    float2 uv = screen + dist + wobble;
                    half4 shape = SAMPLE_TEXTURE2D(_MooringMirror, sampler_MooringMirror, uv);
                    half4 crest = SAMPLE_TEXTURE2D(_MooringMirror, sampler_MooringMirror, uv - dist*.76);
                    shape = lerp(shape,crest,.368h);
                    half3 boat = shape.rgb*half3(.62,.85,.96)+half3(.008,.045,.061);
                    float edge = saturate(70*min(min(uv.x,1-uv.x),min(uv.y,1-uv.y)));
                    col = lerp(col,boat,shape.a*edge*(.47+.36*fresnel));
                }
                col = lerp(col, _FoamColor.rgb, saturate((band2 * 0.20 + shoreFoam * 0.78) * _FoamStrength));
                col += half3(1.0, 0.98, 0.90) * ((specBroad * 0.29 + specGlint * 0.78) * _SparkleStrength);

                float shadow = MainLightRealtimeShadow(TransformWorldToShadowCoord(IN.worldPos));
                col *= lerp(half3(.39,.55,.64), half3(1,1,1), lerp(shadow,1,GetMainLightShadowFade(IN.worldPos)));
                col = MixFog(col, IN.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}

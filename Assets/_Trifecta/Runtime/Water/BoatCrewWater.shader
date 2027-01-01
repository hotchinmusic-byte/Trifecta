Shader "Trifecta/BoatCrewWater"
{
    Properties
    {
        _DeepColor ("Deep Ocean Color", Color) = (0.02, 0.11, 0.21, 1)
        _ShallowColor ("Mid/Crest Water Color", Color) = (0.04, 0.29, 0.36, 1)
        _SubsurfaceColor ("Subsurface Crest Glow", Color) = (0.08, 0.56, 0.58, 1)
        _SkyHorizonColor ("Sky Reflection Tint", Color) = (0.58, 0.76, 0.88, 1)
        _FoamColor ("Foam & Wake Color", Color) = (0.93, 0.96, 0.98, 1)

        _Smoothness ("Surface Smoothness", Range(0.2, 0.98)) = 0.88
        _SpecularIntensity ("Sun Specular Intensity", Range(0.0, 4.0)) = 1.65
        _SubsurfaceStrength ("Subsurface Scatter Strength", Range(0.0, 2.0)) = 0.75
        _MicroRippleScale ("Micro Ripple Scale", Float) = 0.28
        _MicroRippleStrength ("Micro Ripple Strength", Range(0.0, 0.5)) = 0.14
        _FoamScale ("Foam Noise Scale", Float) = 0.42
        _FoamCrestThreshold ("Whitecap Crest Threshold", Range(0.1, 1.0)) = 0.42
        _WakeFoamBoost ("Wake & Splash Foam Boost", Range(0.2, 3.0)) = 1.45
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            #define MAX_GERSTNER_WAVES 6
            #define WATER_GRAVITY 9.81

            // Material properties (SRP Batcher compatible)
            CBUFFER_START(UnityPerMaterial)
                half4 _DeepColor;
                half4 _ShallowColor;
                half4 _SubsurfaceColor;
                half4 _SkyHorizonColor;
                half4 _FoamColor;
                float _Smoothness;
                float _SpecularIntensity;
                float _SubsurfaceStrength;
                float _MicroRippleScale;
                float _MicroRippleStrength;
                float _FoamScale;
                float _FoamCrestThreshold;
                float _WakeFoamBoost;
            CBUFFER_END

            // Global ocean state pushed by BoatCrewOcean.cs
            float _OceanTime;
            float _WaterLevel;
            int _WaveCount;
            float4 _GerstnerWavesA[MAX_GERSTNER_WAVES]; // (dirX, dirZ, steepness, wavelength)
            float4 _GerstnerWavesB[MAX_GERSTNER_WAVES]; // (speedScale, 0, 0, 0)

            TEXTURE2D(_DynamicWaveTex);
            SAMPLER(sampler_DynamicWaveTex);
            float4 _DynamicWaveRect; // (originX, originZ, invWorldSize, worldSize)
            float _DynamicHeightScale;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float crestFoam : TEXCOORD2;
                float waveHeight : TEXCOORD3;
                float fogFactor : TEXCOORD4;
            };

            // Fast hash & 2D value noise for procedural Pacific micro-ripples and lacy foam
            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise2D(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);

                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));

                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float Fbm2D(float2 p)
            {
                float v = 0.0;
                float amp = 0.5;
                for (int i = 0; i < 3; i++)
                {
                    v += amp * ValueNoise2D(p);
                    p = p * 2.03 + float2(17.1, 31.7);
                    amp *= 0.5;
                }
                return v;
            }

            float ComputeDynamicMask(float2 uv)
            {
                // Smoothly fade dynamic wake/splash field to zero near grid boundary
                float2 edge = min(uv, 1.0 - uv);
                float minEdge = min(edge.x, edge.y);
                return smoothstep(0.01, 0.08, minEdge);
            }

            void EvaluateGerstner(float2 worldXZ, out float3 displacement, out float3 normalWS, out float crestFoam)
            {
                displacement = float3(0.0, 0.0, 0.0);
                float3 tangent = float3(1.0, 0.0, 0.0);
                float3 binormal = float3(0.0, 0.0, 1.0);
                float foamAccum = 0.0;

                int count = min(_WaveCount, MAX_GERSTNER_WAVES);
                [unroll]
                for (int i = 0; i < MAX_GERSTNER_WAVES; i++)
                {
                    float4 wA = _GerstnerWavesA[i];
                    float steepness = wA.z;
                    if (i < count && steepness > 0.0001)
                    {
                        float2 dir = wA.xy;
                        float wavelength = max(0.1, wA.w);
                        float speedScale = _GerstnerWavesB[i].x;

                        float k = 6.2831853 / wavelength;
                        float c = sqrt(WATER_GRAVITY / k) * speedScale;
                        float f = k * (dot(dir, worldXZ) - c * _OceanTime);
                        float a = steepness / k;

                        float sinF, cosF;
                        sincos(f, sinF, cosF);

                        displacement.x += dir.x * (a * cosF);
                        displacement.y += a * sinF;
                        displacement.z += dir.y * (a * cosF);

                        tangent.x -= dir.x * dir.x * (steepness * sinF);
                        tangent.y += dir.x * (steepness * cosF);
                        tangent.z -= dir.x * dir.y * (steepness * sinF);

                        binormal.x -= dir.x * dir.y * (steepness * sinF);
                        binormal.y += dir.y * (steepness * cosF);
                        binormal.z -= dir.y * dir.y * (steepness * sinF);

                        foamAccum += max(0.0, sinF - 0.55) * steepness * 2.2;
                    }
                }

                normalWS = normalize(cross(binormal, tangent));
                crestFoam = saturate(foamAccum);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;

                float3 baseWS = TransformObjectToWorld(IN.positionOS.xyz);
                baseWS.y = _WaterLevel;

                float3 disp;
                float3 nWS;
                float crestFoam;
                EvaluateGerstner(baseWS.xz, disp, nWS, crestFoam);

                float3 displacedWS = baseWS + disp;

                // Sample dynamic wake & shell splash displacement
                float2 dynUV = (displacedWS.xz - _DynamicWaveRect.xy) * _DynamicWaveRect.z;
                float dynMask = ComputeDynamicMask(dynUV);
                float4 dynSample = SAMPLE_TEXTURE2D_LOD(_DynamicWaveTex, sampler_DynamicWaveTex, saturate(dynUV), 0);
                float dynHeight = dynSample.r * _DynamicHeightScale * dynMask;
                displacedWS.y += dynHeight;

                OUT.positionWS = displacedWS;
                OUT.positionCS = TransformWorldToHClip(displacedWS);
                OUT.normalWS = nWS;
                OUT.crestFoam = crestFoam;
                OUT.waveHeight = disp.y + dynHeight;
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 viewDirWS = normalize(GetWorldSpaceViewDir(IN.positionWS));

                // Sample dynamic wake/splash height, foam, and analytical slope (R=h, G=foam, B=dH/dx, A=dH/dz)
                float2 dynUV = (IN.positionWS.xz - _DynamicWaveRect.xy) * _DynamicWaveRect.z;
                float dynMask = ComputeDynamicMask(dynUV);
                float4 dynSample = SAMPLE_TEXTURE2D(_DynamicWaveTex, sampler_DynamicWaveTex, saturate(dynUV));
                float dynFoam = dynSample.g * dynMask;
                float2 dynGrad = dynSample.ba * _DynamicHeightScale * dynMask;

                // Dual scrolling micro-ripple normal detail (gives Pacific surface shimmer up close)
                float2 uvA = IN.positionWS.xz * _MicroRippleScale + float2(_OceanTime * 0.42, _OceanTime * 0.19);
                float2 uvB = IN.positionWS.xz * (_MicroRippleScale * 1.73) + float2(-_OceanTime * 0.27, _OceanTime * 0.36);

                float eps = 0.12;
                float nA0 = ValueNoise2D(uvA);
                float nAx = ValueNoise2D(uvA + float2(eps, 0.0));
                float nAz = ValueNoise2D(uvA + float2(0.0, eps));

                float nB0 = ValueNoise2D(uvB);
                float nBx = ValueNoise2D(uvB + float2(eps, 0.0));
                float nBz = ValueNoise2D(uvB + float2(0.0, eps));

                float2 microSlope = (float2(nAx - nA0, nAz - nA0) + float2(nBx - nB0, nBz - nB0) * 0.65) * (_MicroRippleStrength / eps);

                // Fade micro-ripples in far distance to avoid specular aliasing
                float camDist = length(_WorldSpaceCameraPos - IN.positionWS);
                float detailFade = saturate(1.0 - camDist / 260.0);
                microSlope *= detailFade;

                float3 normalWS = normalize(float3(
                    IN.normalWS.x - dynGrad.x - microSlope.x,
                    IN.normalWS.y,
                    IN.normalWS.z - dynGrad.y - microSlope.y
                ));

                // Main directional light (sun)
                Light mainLight = GetMainLight();
                float3 lightDir = normalize(mainLight.direction);
                float3 lightColor = mainLight.color;

                float ndotl = saturate(dot(normalWS, lightDir));
                float ndotv = saturate(dot(normalWS, viewDirWS));

                // Fresnel reflectance (Schlick approximation for water F0 ~ 0.02)
                float fresnel = 0.02 + 0.98 * pow(1.0 - ndotv, 5.0);

                // Base water absorption color: deeper navy in troughs, richer teal on crests
                float crestFactor = saturate(IN.waveHeight * 0.35 + 0.45);
                half3 waterBody = lerp(_DeepColor.rgb, _ShallowColor.rgb, crestFactor);

                // Backlit subsurface scattering glow through thin wave crests
                float backLight = pow(saturate(dot(viewDirWS, -lightDir + normalWS * 0.45)), 3.0);
                float sssMask = saturate(crestFactor * 0.75 + IN.crestFoam * 0.5) * (1.0 - ndotv * 0.4);
                half3 sss = _SubsurfaceColor.rgb * lightColor * (backLight * 0.85 + 0.25) * sssMask * _SubsurfaceStrength;

                // Diffuse + ambient water body
                half3 ambient = SampleSH(normalWS) * 0.55;
                half3 litWater = waterBody * (lightColor * (ndotl * 0.65 + 0.35) + ambient) + sss;

                // Sky Fresnel reflection
                half3 skyRefl = lerp(_SkyHorizonColor.rgb * 0.65, _SkyHorizonColor.rgb * 1.15, fresnel);
                half3 surfaceColor = lerp(litWater, skyRefl, saturate(fresnel * 0.82));

                // Crisp sun specular highlight (Blinn-Phong tuned for ocean glitter)
                float3 halfVec = normalize(lightDir + viewDirWS);
                float specPower = exp2(4.0 + _Smoothness * 7.5);
                float spec = pow(saturate(dot(normalWS, halfVec)), specPower) * _SpecularIntensity;
                surfaceColor += lightColor * spec;

                // Lacy whitecaps on steep swells + bright persistent foam in PT-boat wakes & shell splashes
                float foamNoise = Fbm2D(IN.positionWS.xz * _FoamScale + float2(_OceanTime * 0.14, -_OceanTime * 0.09));
                float crestWhitecap = smoothstep(_FoamCrestThreshold, _FoamCrestThreshold + 0.35, IN.crestFoam + (foamNoise - 0.5) * 0.42);
                float wakeFoam = saturate(dynFoam * _WakeFoamBoost * (0.65 + foamNoise * 0.75));
                float totalFoam = saturate(max(crestWhitecap * 0.85, wakeFoam));

                half3 foamLit = _FoamColor.rgb * (lightColor * (ndotl * 0.55 + 0.45) + ambient * 0.5);
                half3 finalColor = lerp(surfaceColor, foamLit, totalFoam);

                finalColor = MixFog(finalColor, IN.fogFactor);
                return half4(finalColor, 1.0);
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Lit"
}

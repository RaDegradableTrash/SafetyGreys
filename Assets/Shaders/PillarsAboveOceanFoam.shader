Shader "PillarsAbove/OceanFoam"
{
    Properties
    {
        _ShallowColor ("Water Color", Color) = (0.035, 0.17, 0.25, 1)
        _MidColor ("Water Color Mid", Color) = (0.035, 0.17, 0.25, 1)
        _DeepColor ("Water Color Deep", Color) = (0.035, 0.17, 0.25, 1)
        _HorizonColor ("Soft Reflection", Color) = (0.30, 0.38, 0.42, 1)
        _DiffuseTint ("Diffuse Tint", Color) = (0.17, 0.22, 0.25, 1)
        _ShoreRippleColor ("Shore Ripple Color", Color) = (0.36, 0.45, 0.47, 1)
        _CloudReflectionColor ("Cloud Reflection Color", Color) = (0.76, 0.84, 0.86, 1)
        _CloudReflectionStrength ("Cloud Reflection Strength", Range(0, 1.5)) = 0.72
        _CloudReflectionScale ("Cloud Reflection Scale", Range(0.005, 0.12)) = 0.018
        _CloudReflectionDrift ("Cloud Reflection Drift", Range(0, 2)) = 0.28
        _Alpha ("Base Alpha", Range(0, 1)) = 1

        _WaveAmplitude ("Wave Amplitude", Range(0.05, 5.0)) = 2.25
        _WaveSpeed ("Wave Speed", Range(0.05, 4.0)) = 0.64
        _PrimaryWaveLength ("Primary Wave Length", Range(8.0, 180.0)) = 52
        _SecondaryWaveLength ("Secondary Wave Length", Range(3.0, 80.0)) = 21
        _GerstnerSteepness ("Wave Steepness", Range(0, 1)) = 0.52
        _MicroRippleStrength ("Micro Ripple Strength", Range(0, 2)) = 0.22
        _SimulationTex ("Interactive Ripple Texture", 2D) = "black" {}
        _Displacement ("Interactive Ripple Displacement", Range(0, 5)) = 0.65
        _NormalStrength ("Interactive Ripple Normal Strength", Range(0, 8)) = 1
        _WaterUvMin ("Water UV World Min", Vector) = (0, 0, 0, 0)
        _WaterUvSize ("Water UV World Size", Vector) = (1, 1, 0, 0)
        _ShoreSegmentCount ("Shore Segment Count", Float) = 0
        _ShoreCenterRadius ("Shore Center Radius", Vector) = (0, 0, 9, 0)
        _CoastDistanceField ("Actual Shore Distance", 2D) = "black" {}
        _CoastFieldMinSize ("Coast Field Min And Size", Vector) = (0, 0, 1, 1)
        _HasCoastDistanceField ("Use Actual Shore Distance", Float) = 0

        _FoamColor ("Foam Color", Color) = (0.64, 0.67, 0.66, 1)
        _ShoreFoamDistance ("Shore Ripple Distance", Range(0.1, 16)) = 11.5
        _ShoreFoamStrength ("Shore Ripple Strength", Range(0, 2)) = 1.05
        _ShoreRingDistance ("Shore Bloom Ring Distance", Range(0.1, 12)) = 7.5
        _ShoreRingStrength ("Shore Bloom Ring Strength", Range(0, 2)) = 0.82
        _ShoreRingCount ("Shore Bloom Ring Count", Range(1, 12)) = 3.4
        _ShoreRingSpread ("Shore Bloom Ring Spread", Range(0.05, 1)) = 0.58
        _CrestFoamThreshold ("Crest Foam Threshold", Range(0, 1.5)) = 0.62
        _CrestFoamWidth ("Crest Foam Width", Range(0.02, 0.8)) = 0.26
        _CrestFoamStrength ("Crest Foam Strength", Range(0, 2)) = 0.78
        _FoamScale ("Foam Detail Scale", Range(0.03, 1)) = 0.18
        _FoamDrift ("Foam Drift", Range(0, 3)) = 0.46

        _Smoothness ("Highlight Sharpness", Range(16, 512)) = 72
        _SunGlitterStrength ("Sun Glitter", Range(0, 4)) = 0.42
        _ReflectionStrength ("Soft Reflection", Range(0, 2)) = 0.38
        _DiffuseStrength ("Wrapped Diffuse", Range(0, 2)) = 0.32
        _ShadowStrength ("Realtime Shadow Strength", Range(0, 1)) = 0.78
        _FresnelPower ("Fresnel Power", Range(1, 8)) = 3.2
        _DepthColorRange ("Depth Color Range", Range(2, 80)) = 28
    }

    SubShader
    {
        Tags { "Queue" = "Geometry+20" "RenderType" = "Opaque" }
        LOD 250
        ZWrite On
        Cull Back

        Pass
        {
            Tags { "LightMode" = "ForwardBase" }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "PillarsAboveWaterMotion.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"
            #include "PillarsAboveSeaAtmosphere.cginc"
            #include "PillarsAboveLighting.cginc"
            half4 _SeaReflectionZenith;

            fixed4 _ShallowColor;
            fixed4 _MidColor;
            fixed4 _DeepColor;
            fixed4 _HorizonColor;
            fixed4 _DiffuseTint;
            fixed4 _ShoreRippleColor;
            fixed4 _CloudReflectionColor;
            fixed4 _FoamColor;
            float _CloudReflectionStrength;
            float _CloudReflectionScale;
            float _CloudReflectionDrift;
            float _Alpha;

            float _WaveAmplitude;
            float _WaveSpeed;
            float _PrimaryWaveLength;
            float _SecondaryWaveLength;
            float _GerstnerSteepness;
            float _MicroRippleStrength;
            sampler2D _SimulationTex;
            float4 _SimulationTex_TexelSize;
            float _Displacement;
            float _NormalStrength;
            float4 _WaterUvMin;
            float4 _WaterUvSize;
            float _ShoreSegmentCount;
            float4 _ShoreCenterRadius;
            float4 _ShoreSegments[128];
            sampler2D _CoastDistanceField;
            float4 _CoastFieldMinSize;
            float _HasCoastDistanceField;

            float _ShoreFoamDistance;
            float _ShoreFoamStrength;
            float _ShoreRingDistance;
            float _ShoreRingStrength;
            float _ShoreRingCount;
            float _ShoreRingSpread;
            float _CrestFoamThreshold;
            float _CrestFoamWidth;
            float _CrestFoamStrength;
            float _FoamScale;
            float _FoamDrift;

            float _Smoothness;
            float _SunGlitterStrength;
            float _ReflectionStrength;
            float _DiffuseStrength;
            float _ShadowStrength;
            float _FresnelPower;
            float _DepthColorRange;

            sampler2D _CameraDepthTexture;
            static const float TwoPi = 6.28318530718;
            static const int MaxShoreSegments = 128;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldPosition : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
                float4 screenPosition : TEXCOORD2;
                float eyeDepth : TEXCOORD3;
                float height01 : TEXCOORD4;
                float crestEnergy : TEXCOORD5;
                UNITY_FOG_COORDS(6)
                SHADOW_COORDS(7)
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 345.45));
                p += dot(p, p + 34.345);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 cell = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(cell);
                float b = Hash21(cell + float2(1, 0));
                float c = Hash21(cell + float2(0, 1));
                float d = Hash21(cell + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float Fbm(float2 p)
            {
                float value = 0.0;
                value += ValueNoise(p) * 0.52;
                p = mul(float2x2(0.80, -0.60, 0.60, 0.80), p) * 2.03 + 17.7;
                value += ValueNoise(p) * 0.29;
                p = mul(float2x2(0.80, -0.60, 0.60, 0.80), p) * 2.11 + 9.2;
                value += ValueNoise(p) * 0.19;
                return value;
            }

            float ActualShoreDistance(float2 worldXZ)
            {
                float2 uv = (worldXZ - _CoastFieldMinSize.xy) / max(_CoastFieldMinSize.zw, .001);
                float2 clampedUv = saturate(uv);
                float field = tex2Dlod(_CoastDistanceField, float4(clampedUv, 0, 0)).r;
                return field + length((uv - clampedUv) * _CoastFieldMinSize.zw);
            }

            void SampleShore(float2 worldXZ, out float shoreDistance, out float roundedDistance, out float alongShoreNoise)
            {
                if (_HasCoastDistanceField > .5)
                {
                    shoreDistance = abs(ActualShoreDistance(worldXZ));
                    roundedDistance = shoreDistance;
                    alongShoreNoise = Fbm(worldXZ * .13);
                    return;
                }
                float2 shoreCenter = _ShoreCenterRadius.xy;
                float shoreRadius = max(_ShoreCenterRadius.z, 0.001);
                float2 fromCenter = worldXZ - shoreCenter;
                float angle = atan2(fromCenter.y, fromCenter.x);
                float radiusNoise = (Fbm(float2(cos(angle), sin(angle)) * 2.8 + 13.4) - 0.5) * 2.2
                    + (Fbm(float2(cos(angle * 2.1), sin(angle * 2.1)) * 1.9 - 4.7) - 0.5) * 1.1;
                roundedDistance = abs(length(fromCenter) - (shoreRadius + radiusNoise));
                shoreDistance = roundedDistance;
                alongShoreNoise = Fbm(worldXZ * 0.13);

                float closestDistanceSq = 1.0e20;
                float closestAlong = 0.0;
                float closestSeed = 0.0;
                int count = (int)min(_ShoreSegmentCount, (float)MaxShoreSegments);
                for (int index = 0; index < MaxShoreSegments; index++)
                {
                    if (index >= count)
                    {
                        break;
                    }

                    float4 segment = _ShoreSegments[index];
                    float2 a = segment.xy;
                    float2 b = segment.zw;
                    float2 ab = b - a;
                    float segmentLengthSq = max(dot(ab, ab), 0.0001);
                    float t = saturate(dot(worldXZ - a, ab) / segmentLengthSq);
                    float2 closest = lerp(a, b, t);
                    float distanceSq = dot(worldXZ - closest, worldXZ - closest);
                    if (distanceSq < closestDistanceSq)
                    {
                        closestDistanceSq = distanceSq;
                        closestAlong = t;
                        closestSeed = Hash21(float2(index, index * 1.37));
                    }
                }

                if (count > 0)
                {
                    shoreDistance = sqrt(closestDistanceSq);
                    alongShoreNoise = Fbm(float2(closestAlong * 5.0 + closestSeed * 11.0, closestSeed * 17.0));
                }
            }

            float3 OceanPosition(float3 worldPosition, out float3 normal, out float crestEnergy)
            {
                float3 spectrum=OceanSpectrum(worldPosition.xz,_Time.y,_WaveAmplitude,_WaveSpeed,_PrimaryWaveLength);
                float h=spectrum.x;
                normal=normalize(float3(-spectrum.y*1.5,1,-spectrum.z*1.5));
                crestEnergy = 0;
                worldPosition.y += h;
                return worldPosition;
            }

            float2 WaterWorldUv(float3 worldPosition)
            {
                return saturate((worldPosition.xz - _WaterUvMin.xy) / max(_WaterUvSize.xy, float2(0.001, 0.001)));
            }

            v2f vert(appdata v)
            {
                v2f o;
                float3 baseWorldPosition = mul(unity_ObjectToWorld, v.vertex).xyz;
                float3 worldNormal;
                float crestEnergy;
                float3 worldPosition = OceanPosition(baseWorldPosition, worldNormal, crestEnergy);
                float2 texel = _SimulationTex_TexelSize.xy;
                float2 rippleUv = WaterWorldUv(baseWorldPosition);
                float ripple = tex2Dlod(_SimulationTex, float4(rippleUv, 0.0, 0.0)).r;
                float rippleLeft = tex2Dlod(_SimulationTex, float4(rippleUv - float2(texel.x, 0.0), 0.0, 0.0)).r;
                float rippleRight = tex2Dlod(_SimulationTex, float4(rippleUv + float2(texel.x, 0.0), 0.0, 0.0)).r;
                float rippleDown = tex2Dlod(_SimulationTex, float4(rippleUv - float2(0.0, texel.y), 0.0, 0.0)).r;
                float rippleUp = tex2Dlod(_SimulationTex, float4(rippleUv + float2(0.0, texel.y), 0.0, 0.0)).r;
                float2 rippleGradient = float2(rippleRight - rippleLeft, rippleUp - rippleDown) * _NormalStrength;
                worldPosition.y += ripple * _Displacement;
                worldNormal = normalize(worldNormal + float3(-rippleGradient.x, 0.0, -rippleGradient.y));

                o.pos = UnityWorldToClipPos(worldPosition);
                o.worldPosition = worldPosition;
                o.worldNormal = worldNormal;
                o.screenPosition = ComputeScreenPos(o.pos);
                o.eyeDepth = -mul(UNITY_MATRIX_V, float4(worldPosition, 1.0)).z;
                o.height01 = saturate((worldPosition.y - baseWorldPosition.y) / max(_WaveAmplitude, 0.001) * 0.5 + 0.5);
                o.crestEnergy = crestEnergy;
                UNITY_TRANSFER_FOG(o, o.pos);
                TRANSFER_SHADOW_WPOS(o, worldPosition);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 geometricNormal = normalize(i.worldNormal);

                // Broad geometric swells only: no micro-normal texture, whitecaps,
                // glitter or moving white cloud reflections on the open sea.
                float3 normal = geometricNormal;
                float3 viewDirection = normalize(_WorldSpaceCameraPos.xyz - i.worldPosition);
                float3 lightDirection = normalize(_WorldSpaceLightPos0.xyz);
                UNITY_LIGHT_ATTENUATION(attenuation, i, i.worldPosition);
                float wrappedDiffuse = saturate((dot(normal, lightDirection) + .38) / 1.38);
                float coastDistance = _HasCoastDistanceField > .5 ? ActualShoreDistance(i.worldPosition.xz)
                    : max(0, length(i.worldPosition.xz - _ShoreCenterRadius.xy) - _ShoreCenterRadius.w);
                fixed3 waterColor = WaterDepthColor(i.worldPosition.xz, coastDistance, _DepthColorRange,
                    _ShallowColor.rgb, _MidColor.rgb, _DeepColor.rgb);
                // Absorption retains a deep body colour beneath reflected light.
                waterColor *= lerp(.70, .92, wrappedDiffuse);
                // Cast shadows attenuate direct/body light, not the reflected open sky.
                waterColor *= lerp(1.0 - _ShadowStrength, 1.0, attenuation);
                float bodyExposure = _SeaWaterExposure > .001h ? _SeaWaterExposure : 1.0h;
                waterColor *= bodyExposure;
                // Broad Fresnel reflection gives a liquid surface without white glitter
                // or a moving depth-color pattern. No micro-ripple normal overlay.
                float fresnel=.02+.98*pow(1-saturate(dot(normal,viewDirection)),5);
                float3 reflected=reflect(-viewDirection,normal);
                float3 reflectedSky=lerp(_SeaHazeColor.rgb,_SeaReflectionZenith.rgb,smoothstep(0,.65,reflected.y));
                waterColor=lerp(waterColor,reflectedSky,fresnel*.85);
                float sunSpec=pow(saturate(dot(normal,normalize(viewDirection+_IslandSunDirection.xyz))),256);
                float moonSpec=pow(saturate(dot(normal,normalize(viewDirection+_IslandMoonDirection.xyz))),320);
                waterColor+=(_IslandSunRadiance.rgb*sunSpec*2.5+_IslandMoonRadiance.rgb*moonSpec)*attenuation;
                // Depth colors are stationary; wave normals contribute only subtle lighting.
                // Reflected sky remains visible inside cast shadows.

                // White contact foam is strictly confined to the actual coastline.
                float shoreDistance = abs(coastDistance);
                float shoreNoise = WaterNoise(i.worldPosition.xz * .32 + float2(_Time.y*.08, -_Time.y*.05));
                float contact = (1.0 - smoothstep(.12, _ShoreFoamDistance, shoreDistance))
                    * smoothstep(.25, .8, shoreNoise) * _ShoreFoamStrength;
                float foam = saturate(contact);
                waterColor = lerp(waterColor, _FoamColor.rgb * bodyExposure, foam * .42);

                // Only sea fades into offshore cloud banks. The coast-distance
                // clearance protects island waters even at maximum camera zoom;
                // no fog term is applied to terrain or player building materials.
                float seaDistance = distance(_WorldSpaceCameraPos.xyz, i.worldPosition);
                float aerial = smoothstep(_SeaHazeDistances.x, _SeaHazeDistances.y, seaDistance) * _SeaHazeStrength;
                waterColor = lerp(waterColor, SeaHazeRadiance(-viewDirection), aerial);
                float3 cloudColor=0; float cloudAlpha=0;
                if (coastDistance > 60) SeaVolumeClouds(-viewDirection, seaDistance, cloudColor, cloudAlpha);
                cloudAlpha *= smoothstep(60,220,coastDistance);
                waterColor = lerp(waterColor, cloudColor, cloudAlpha * _SeaHazeStrength);
                float alpha = _Alpha;
                fixed4 outputColor = fixed4(waterColor, alpha);
                UNITY_APPLY_FOG(i.fogCoord, outputColor);
                return outputColor;
            }
            ENDCG
        }
    }

    Fallback Off
}

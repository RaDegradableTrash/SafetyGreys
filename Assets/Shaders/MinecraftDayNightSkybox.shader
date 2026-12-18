Shader "Cementery/Skybox/MinecraftDayNight"
{
    Properties
    {
        _SkyTint ("Sky Tint", Color) = (0.53, 0.72, 1, 1)
        _GroundColor ("Ground Color", Color) = (0.42, 0.45, 0.5, 1)
        _HazeColor ("Horizon Haze Color", Color) = (0.55, 0.65, 0.70, 1)
        _HazeStrength ("Horizon Haze Strength", Range(0, 1)) = 0
        _SunColor ("Sun Color", Color) = (1, 0.956, 0.84, 1)
        _Exposure ("Exposure", Range(0, 8)) = 1
        _AtmosphereThickness ("Atmosphere Thickness", Range(0, 5)) = 1
        _SunSize ("Sun Size", Range(0.00001, 0.002)) = 0.00012
        _SunSoftness ("Sun Softness", Range(0.000001, 0.0002)) = 0.000025
        _GodrayStrength ("Godray Strength", Range(0, 1)) = 0
        _GodrayPower ("Godray Power", Range(0.5, 8)) = 2.6
        _GodrayTint ("Godray Tint", Color) = (1, 0.82, 0.62, 1)
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off
        Fog { Mode Off }

        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "PillarsAboveSeaAtmosphere.cginc"

            fixed4 _SkyTint;
            fixed4 _GroundColor;
            fixed4 _HazeColor;
            float _HazeStrength;
            fixed4 _SunColor;
            float _Exposure;
            float _AtmosphereThickness;
            float _SunSize;
            float3 _SkySunDirection, _SkyMoonDirection;
            float _SkyDaylight;
            float _SunSoftness;
            float _GodrayStrength;
            float _GodrayPower;
            fixed4 _GodrayTint;

            struct appdata
            {
                float4 vertex : POSITION;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 dir : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = normalize(mul((float3x3)unity_ObjectToWorld, v.vertex.xyz));
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 viewDir = normalize(i.dir);
                float upMask = saturate(viewDir.y * 0.5 + 0.5);
                float horizon = 1.0 - abs(viewDir.y);
                horizon = pow(saturate(horizon), lerp(3.0, 1.0, saturate(_AtmosphereThickness / 5.0)));

                float3 gradient = lerp(_GroundColor.rgb, _SkyTint.rgb, upMask);
                gradient += _SkyTint.rgb * horizon * 0.2;

                float3 sunDir = normalize(_SkySunDirection + float3(0,.00001,0));
                float sunDot = dot(viewDir, sunDir);
                float sunEdge = max(0.000001, _SunSoftness);
                float sunDisk = smoothstep(1.0 - _SunSize - sunEdge, 1.0 - _SunSize, sunDot);
                sunDisk = pow(sunDisk, 1.4);

                float sunForward = saturate(dot(viewDir, sunDir));
                float sunCone = pow(sunForward, lerp(96.0, 14.0, saturate(_GodrayStrength)));
                float rayPatternA = sin((viewDir.x * 51.0 + viewDir.z * 37.0) + _Time.y * 0.32);
                float rayPatternB = sin((viewDir.x * -29.0 + viewDir.y * 43.0) - _Time.y * 0.21);
                float rayPattern = saturate(rayPatternA * rayPatternB * 0.5 + 0.5);
                rayPattern = pow(rayPattern, max(0.5, _GodrayPower));
                float horizonMask = saturate(1.0 - abs(viewDir.y) * 0.7);
                float godray = sunCone * rayPattern * horizonMask * saturate(_GodrayStrength);

                float3 col = gradient;
                col += _GodrayTint.rgb * godray;
                col *= _Exposure;
                // The fogged ocean and lower sky meet at one atmospheric color.
                float haze = 1.0 - smoothstep(0.005, 0.12, viewDir.y);
                col = lerp(col, _HazeColor.rgb, haze * _HazeStrength);
                half3 atmosphere = SeaHazeRadiance(viewDir);
                col = lerp(col, atmosphere, (1.0 - smoothstep(.005, .14, viewDir.y)) * _SeaHazeStrength);
                float moonDot = dot(viewDir,normalize(_SkyMoonDirection+float3(0,.00001,0)));
                float moonDisk=smoothstep(1-_SunSize*.7-sunEdge,1-_SunSize*.7,moonDot);
                col += _SunColor.rgb*sunDisk*_Exposure*saturate(_SkyDaylight*5)*smoothstep(0,.04,viewDir.y);
                col += float3(.63,.72,.83)*moonDisk*(1-saturate(_SkyDaylight*4))*smoothstep(0,.04,viewDir.y);
                float3 cloudColor; float cloudAlpha;
                SeaVolumeClouds(viewDir, 8000, cloudColor, cloudAlpha);
                col = lerp(col, cloudColor, cloudAlpha * _SeaHazeStrength);

                return fixed4(col, 1.0);
            }
            ENDCG
        }
    }

    FallBack Off
}

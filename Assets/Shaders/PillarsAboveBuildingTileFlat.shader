// Stylized building shading with shared contour normals and cel-banded lighting.
// Planar faces stay flat; rounded authored seams share normals across mesh pieces.
Shader "PillarsAbove/BuildingTileFlat"
{
    Properties
    {
        _Color        ("Base Color",   Color)  = (0.73, 0.74, 0.75, 1)
        _ShadowTint   ("Shadow Tint",  Color)  = (0.46, 0.46, 0.52, 1)
        _LightTint    ("Light Tint",   Color)  = (1.10, 1.04, 0.92, 1)
        _AmbientBoost ("Ambient Boost", Range(0,1)) = 0.5
        _Banding ("Cel Banding Strength", Range(0,1)) = 1
        _Bands        ("Cel Bands",    Range(1,8))  = 3
        _RimColor     ("Rim Color",    Color)  = (0.18, 0.20, 0.26, 1)
        _RimPower     ("Rim Power",    Range(0.5, 8)) = 3.0
        _RimStrength  ("Rim Strength", Range(0, 1))  = 0.3
        _Cull         ("Cull Mode",    Float)  = 0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "PerformanceChecks"="False" }
        LOD 150

        Pass
        {
            Name "FORWARD"
            Tags { "LightMode" = "ForwardBase" }
            Cull [_Cull]

            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"
            #include "PillarsAboveLighting.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
            };

            struct v2f
            {
                float4 pos      : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                float3 worldNormal : TEXCOORD3;
                UNITY_FOG_COORDS(1)
                SHADOW_COORDS(2)
            };

            half4 _Color;
            half4 _ShadowTint;
            half4 _LightTint;
            half  _AmbientBoost;
            half  _Bands;
            half _Banding;
            half4 _RimColor;
            half  _RimPower;
            half  _RimStrength;
            half4 _IslandSkyLight, _IslandGroundLight;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                UNITY_TRANSFER_FOG(o, o.pos);
                TRANSFER_SHADOW(o);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // Use contour normals so triangulation does not create artificial sharp creases.
                float3 flatN = normalize(i.worldNormal);

                float3 viewDir = normalize(_WorldSpaceCameraPos - i.worldPos);

                // Double-sided: flip the face normal toward the viewer so back
                // faces light correctly when Cull is Off.
                flatN = dot(flatN, viewDir) < 0.0 ? -flatN : flatN;

                float3 lightDir = normalize(_WorldSpaceLightPos0.xyz);
                float ndl = dot(flatN, lightDir);

                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos);

                // Broad diffuse illumination, shared with the terrain. No fixed
                // dark-side paint or camera-dependent rim: daylight and shadows
                // now come from the same scene lights and sky illumination.
                half wrapped = saturate((ndl + 0.25) / 1.25);
                half3 sky = lerp(_IslandGroundLight.rgb, _IslandSkyLight.rgb, saturate(flatN.y * 0.5 + 0.5));
                sky *= IslandAmbientFaceWeight(flatN);
                half3 col = _Color.rgb * (sky + IslandDirectionalLight(flatN) * atten * 0.65);

                UNITY_APPLY_FOG(i.fogCoord, col);
                return fixed4(col, 1.0);
            }
            ENDCG
        }

        // Cast shadows (so tiles shadow each other, the water and the pillar).
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            Cull [_Cull]
            ZWrite On
            ZTest LEqual

            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_shadowcaster
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;

            };

            struct v2f
            {
                V2F_SHADOW_CASTER;
            };

            v2f vert(appdata v)
            {
                v2f o;
                // Shared seam vertices must cast from one position regardless of their normals.
                TRANSFER_SHADOW_CASTER(o)
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }
    }

    Fallback "VertexLit"
}

Shader "PillarsAbove/IslandMistVolume"
{
    Properties
    {
        _CoastField ("Signed Shore Distance", 2D) = "black" {}
        _MistColor ("Mist", Color) = (.55,.65,.70,1)
        _BandWidth ("Shore Band Width", Float) = 22
        _Clearance ("Land Clearance", Float) = 3.5
        _MaxOpacity ("Maximum Opacity", Range(0,1)) = .32
    }
    SubShader
    {
        Tags { "Queue"="Transparent+40" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        ZTest Always
        Cull Front
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "PillarsAboveSeaAtmosphere.cginc"
            sampler2D _CoastField;
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            float3 _BoundsMin, _BoundsMax;
            float4 _MistColor;
            float _BandWidth, _Clearance, _MaxOpacity;
            struct appdata { float4 vertex:POSITION; };
            struct v2f { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float4 screen:TEXCOORD1; };
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.world = mul(unity_ObjectToWorld,v.vertex).xyz;
                o.screen = ComputeScreenPos(o.pos);
                return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                float3 forward = -UNITY_MATRIX_V[2].xyz;
                float3 direction = normalize(i.world - _WorldSpaceCameraPos);
                float3 origin = _WorldSpaceCameraPos;
                if (unity_OrthoParams.w > .5)
                {
                    direction = forward;
                    origin = i.world - direction * dot(i.world - origin,direction);
                }
                float3 inverse = 1.0 / (direction + (step(0,direction)*2-1)*.00001);
                float3 t0 = (_BoundsMin-origin)*inverse;
                float3 t1 = (_BoundsMax-origin)*inverse;
                float3 enter = min(t0,t1), leave = max(t0,t1);
                float start = max(0,max(enter.x,max(enter.y,enter.z)));
                float finish = min(leave.x,min(leave.y,leave.z));
                float rawDepth = SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture,UNITY_PROJ_COORD(i.screen));
                float sceneDepth = LinearEyeDepth(rawDepth);
                if (unity_OrthoParams.w > .5)
                {
                    #if defined(UNITY_REVERSED_Z)
                    rawDepth = 1-rawDepth;
                    #endif
                    sceneDepth = lerp(_ProjectionParams.y,_ProjectionParams.z,rawDepth);
                }
                finish = min(finish,sceneDepth/max(.001,dot(direction,forward)));
                if (finish <= start) return 0;
                float stride = (finish-start)/24.0;
                float opacity = 0;
                [loop] for (int stepIndex=0; stepIndex<24; stepIndex++)
                {
                    float3 p = origin + direction*(start+(stepIndex+.5)*stride);
                    float2 uv = (p.xz-_BoundsMin.xz)/(_BoundsMax.xz-_BoundsMin.xz);
                    float coast = tex2Dlod(_CoastField,float4(uv,0,0)).r;
                    // The actual land mask is negative. Every density sample is
                    // outside it; camera distance never contributes to density.
                    float band = smoothstep(_Clearance,_Clearance+4,coast)*(1-smoothstep(_BandWidth*.65,_BandWidth,coast));
                    if (band <= .001) continue;
                    float height = (p.y-_BoundsMin.y)/(_BoundsMax.y-_BoundsMin.y);
                    float2 wind = _Time.y * float2(.006, -.003);
                    float billow = .28 + SeaCloudNoise(p.xz * .035 + wind) * .25;
                    float layer = saturate(1-abs(height-billow)*2.3);
                    float cloud = smoothstep(.18, .78, SeaCloudNoise(p.xz * .09 + float2(p.y*.035,-p.y*.045) + wind));
                    float density = band*layer*layer*cloud*.085;
                    opacity += (1-opacity)*(1-exp(-density*stride));
                }
                // Scale the integrated density instead of hard-clamping it;
                // dense puffs retain soft internal gradients rather than flat cores.
                return fixed4(_MistColor.rgb,opacity*_MaxOpacity);
            }
            ENDCG
        }
    }
    Fallback Off
}

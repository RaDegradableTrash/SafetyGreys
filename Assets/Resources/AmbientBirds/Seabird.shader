Shader "PillarsAbove/AmbientBird"
{
 Properties { _Color("Plumage",Color)=(.8,.8,.8,1) }
 SubShader {
 Tags { "RenderType"="Opaque" }
 Cull Off
 CGPROGRAM
 #pragma surface surf Lambert fullforwardshadows
 #pragma target 3.0
 #pragma multi_compile_instancing
 fixed4 _Color;
 struct Input {float3 worldPos;};
 void surf(Input IN,inout SurfaceOutput o) {o.Albedo=_Color.rgb;o.Alpha=1;}
 ENDCG
 }
 Fallback "Diffuse"
}

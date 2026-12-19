#ifndef PILLARS_ABOVE_LIGHTING_INCLUDED
#define PILLARS_ABOVE_LIGHTING_INCLUDED
float4 _IslandSunDirection, _IslandMoonDirection;
half4 _IslandSunRadiance, _IslandMoonRadiance;
half3 IslandDirectionalLight(float3 n)
{
    n=normalize(n);
    half sun=saturate((dot(n,_IslandSunDirection.xyz)+.25)/1.25);
    half moon=saturate((dot(n,_IslandMoonDirection.xyz)+.25)/1.25);
    return _IslandSunRadiance.rgb*sun + _IslandMoonRadiance.rgb*moon;
}

// Anisotropic environment fill separates the two main vertical plane families,
// including when the sun is below the horizon. Keep it in world space so orbiting
// the camera cannot flip the material's light/dark sides. Rounded normals blend
// smoothly, while horizontal decks keep their existing illumination.
half IslandAmbientFaceWeight(half3 worldNormal)
{
    half3 n = normalize(worldNormal);
    half vertical = 1.0h - abs(n.y);
    return lerp(1.0h, 0.58h + 0.56h * abs(n.x), vertical);
}

#endif

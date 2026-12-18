#ifndef PILLARS_ABOVE_LIGHTING_INCLUDED
#define PILLARS_ABOVE_LIGHTING_INCLUDED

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

#ifndef PILLARS_ABOVE_SEA_ATMOSPHERE_INCLUDED
#define PILLARS_ABOVE_SEA_ATMOSPHERE_INCLUDED

half4 _SeaHazeColor;
float4 _SeaHazeDistances;
half _SeaHazeStrength;
half _SeaWaterExposure;

float SeaCloudHash(float2 p)
{
    p = frac(p * float2(123.34, 345.45));
    p += dot(p, p + 34.345);
    return frac(p.x * p.y);
}

float SeaCloudNoise(float2 p)
{
    float2 cell = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(SeaCloudHash(cell), SeaCloudHash(cell + float2(1,0)), f.x),
        lerp(SeaCloudHash(cell + float2(0,1)), SeaCloudHash(cell + 1), f.x), f.y);
}

half SeaCloudMask(float3 direction)
{
    // Identical world-direction sampling on sky and ocean avoids a finite-mesh
    // horizon seam. Slow drift gives broad, soft offshore cloud banks.
    float2 p = direction.xz * 7.0 + float2(direction.y * 5.0, direction.y * -8.0);
    p += _WorldSpaceCameraPos.xz * .00018 + _Time.y * float2(.003, -.0015);
    float cloud = SeaCloudNoise(p) * .60 + SeaCloudNoise(p * 2.03 + 13.7) * .28
        + SeaCloudNoise(p * 4.11 - 7.3) * .12;
    return smoothstep(.27, .76, cloud);
}

half3 SeaCloudRadiance(half cloud)
{
    return _SeaHazeColor.rgb * lerp(.84h, 1.10h, cloud);
}

half3 SeaHazeRadiance(float3 direction)
{
    return SeaCloudRadiance(SeaCloudMask(direction));
}

#endif

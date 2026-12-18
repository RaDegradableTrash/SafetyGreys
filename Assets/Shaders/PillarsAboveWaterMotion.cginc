#ifndef PILLARS_ABOVE_WATER_MOTION_INCLUDED
#define PILLARS_ABOVE_WATER_MOTION_INCLUDED
// Shared by ocean vertices, yellow logical grids and terrain waterline clipping.
// X/Z positions stay fixed; only the sampled height changes with time.
float WaterHash(float2 p)
{
    p = frac(p * float2(.1031, .1030));
    p += dot(p, p.yx + 33.33);
    return frac((p.x + p.y) * p.x);
}
float WaterNoise(float2 p)
{
    float2 cell = floor(p), f = frac(p);
    f = f*f*f*(f*(f*6.0-15.0)+10.0);
    return lerp(lerp(WaterHash(cell), WaterHash(cell+float2(1,0)), f.x),
                lerp(WaterHash(cell+float2(0,1)), WaterHash(cell+1), f.x), f.y);
}
float WaterNoiseHeight(float2 xz, float time, float amplitude, float speed, float primary, float secondary)
{
    float t = time * speed;
    float broad = WaterNoise(xz / max(primary, .01) + float2(t*.075, -t*.046));
    float crossing = WaterNoise(xz / max(secondary, .01) + float2(19.3-t*.052, 8.7+t*.061));
    return ((broad*.72 + crossing*.28)*2.0 - 1.0)*amplitude;
}
// Static bathymetry approximation from actual coast distance, independent of waves,
// screen depth, camera movement and time. Blue shallows stay anchored to islands.
float WaterRestDepth(float2 xz, float coastDistance)
{
    return max(0, coastDistance) * lerp(.72, 1.12, WaterNoise(xz*.012 + 27.4));
}
float3 WaterDepthColor(float2 xz, float coastDistance, float range,
    float3 shallow, float3 middle, float3 deep)
{
    float depth = saturate(WaterRestDepth(xz, coastDistance) / max(range, .01));
    return lerp(lerp(shallow, middle, smoothstep(0, .38, depth)), deep, smoothstep(.28, 1, depth));
}
#endif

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
// Ballistic rise/fall: constant downward acceleration over most of the cycle.
// A short pressure-return interval rounds the trough instead of snapping velocity.
float WaterGravityCrest(float phase)
{
    float u=frac(phase), edge=.04;
    if(u<edge) u=u*u*(2*edge-u)/(edge*edge);
    else if(u>1-edge) { float v=1-u; u=1-v*v*(2*edge-v)/(edge*edge); }
    return 1-8*(u-.5)*(u-.5);
}
float WaterNoiseHeight(float2 xz, float time, float amplitude, float speed, float primary, float secondary)
{
    float period=sqrt(16*max(amplitude,.1)/9.81)*(4.2/max(speed,.01));
    float phaseA=dot(xz,float2(.91,.42))/max(primary,.01)+WaterNoise(xz/max(primary,.01))*.35;
    float phaseB=dot(xz,float2(-.72,.69))/max(secondary,.01)+WaterNoise(xz/max(secondary,.01)+float2(19.3,8.7))*.25;
    return amplitude*(WaterGravityCrest(time/period+phaseA)*.84
        +WaterGravityCrest(time/period*.81+phaseB)*.16);
}
// Static bathymetry approximation from actual coast distance, independent of waves,
// screen depth, camera movement and time. Blue shallows stay anchored to islands.
float WaterRestDepth(float2 xz, float coastDistance)
{
    return max(0, coastDistance);
}
float3 WaterDepthColor(float2 xz, float coastDistance, float range,
    float3 shallow, float3 middle, float3 deep)
{
    float depth = saturate(WaterRestDepth(xz, coastDistance) / max(range, .01));
    return lerp(lerp(shallow, middle, smoothstep(0, .38, depth)), deep, smoothstep(.28, 1, depth));
}
#endif

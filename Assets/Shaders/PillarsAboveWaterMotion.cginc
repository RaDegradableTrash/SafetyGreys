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
// Compact stochastic gravity spectrum. Seeded phases and directional spreading,
// not a repeated crest profile. Geometry keeps X/Z fixed for logical placement.
// Analytic slope is evaluated with height, avoiding five separate wave evaluations.
float3 OceanSpectrum(float2 xz, float time, float energy, float speed, float primary)
{
    float3 surface=0;
    [unroll] for(int mode=0;mode<16;mode++)
    {
        float seed=mode*1.0;
        float r=WaterHash(float2(seed+1,13.7));
        float angle=.48+(r-.5)*2.4;
        if(mode%5==4) angle+=1.35;
        float2 direction=float2(cos(angle),sin(angle));
        float bandJitter=(WaterHash(float2(seed+23,7.9))-.5)*.65;
        float wavelength=max(primary,8)*3.684210526*pow(.88,seed+bandJitter);
        float k=6.28318530718/wavelength;
        // Rayleigh magnitude plus uniform phase gives Gaussian complex seed coefficients.
        float gaussianMagnitude=clamp(sqrt(-2*log(max(WaterHash(float2(seed+41,5.3)),.0001)))*.65,.35,1.6);
        float amplitude=.22*pow(.88,seed)*gaussianMagnitude*min(max(energy,0),3.0);
        float phase=dot(xz,direction)*k-sqrt(9.81*k)*time*(speed/4.2)
            +WaterHash(float2(seed+7,3.1))*6.28318530718;
        float sine,cosine; sincos(phase,sine,cosine);
        surface.x+=amplitude*sine;
        surface.yz+=amplitude*k*cosine*direction;
    }
    return surface;
}
float OceanHeight(float2 xz, float time, float amplitude, float speed, float primary, float secondary)
{
    return OceanSpectrum(xz,time,amplitude,speed,primary).x;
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

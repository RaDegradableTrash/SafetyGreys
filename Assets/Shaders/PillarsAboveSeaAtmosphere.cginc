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
    // A smooth horizon, independent of directional 2D-noise projection.
    return _SeaHazeColor.rgb * lerp(.98h, 1.02h, saturate(direction.y*.5+.5));
}

float4 _SeaIslandBounds; // xz center, clear radius, sea height
float CloudHash3(float3 p)
{
    p = frac(p*.1031);
    p += dot(p,p.yxz+33.33);
    return frac((p.x+p.y)*p.z);
}
float CloudNoise3(float3 p)
{
    float3 c=floor(p), f=frac(p);
    f=f*f*(3-2*f);
    return lerp(lerp(lerp(CloudHash3(c),CloudHash3(c+float3(1,0,0)),f.x),
                     lerp(CloudHash3(c+float3(0,1,0)),CloudHash3(c+float3(1,1,0)),f.x),f.y),
                lerp(lerp(CloudHash3(c+float3(0,0,1)),CloudHash3(c+float3(1,0,1)),f.x),
                     lerp(CloudHash3(c+float3(0,1,1)),CloudHash3(c+1),f.x),f.y),f.z);
}
void SeaVolumeClouds(float3 direction, float sceneDistance, out float3 color, out float opacity)
{
    color=0; opacity=0;
    if (_SeaHazeStrength < .001) return;
    float3 origin=_WorldSpaceCameraPos;
    float baseY=_SeaIslandBounds.w+280;
    float topY=baseY+360;
    float start=350, finish=min(2200,sceneDistance);
    if (abs(direction.y) > .00001)
    {
        float a=(baseY-origin.y)/direction.y, b=(topY-origin.y)/direction.y;
        start=max(start,min(a,b)); finish=min(finish,max(a,b));
    }
    else if (origin.y<baseY || origin.y>topY) return;
    if (finish<=start) return;
    float stride=(finish-start)/20;
    float3 accumulated=0;
    [loop] for(int j=0;j<20;j++)
    {
        float3 p=origin+direction*(start+(j+.5)*stride);
        float offshore=smoothstep(_SeaIslandBounds.z, _SeaIslandBounds.z+240, distance(p.xz,_SeaIslandBounds.xy));
        if(offshore<.001) continue;
        float height=(p.y-baseY)/360;
        float3 q=p*float3(.009,.014,.009)+float3(_Time.y*.012,0,-_Time.y*.008);
        float body=CloudNoise3(q)*.78+CloudNoise3(q*2.07+13.4)*.22;
        float envelope=smoothstep(0,.2,height)*(1-smoothstep(.5,1,height));
        float density=smoothstep(.40,.68,body)*envelope*offshore*.008;
        float alpha=1-exp(-density*stride);
        float3 lit=_SeaHazeColor.rgb*lerp(.63,1.18,saturate(height*1.8+body*.25));
        float upper=CloudNoise3(q+float3(.3,.8,.2));
        lit*=lerp(.74,1.10,saturate((body-upper)*2+.5));
        accumulated+=(1-opacity)*alpha*lit;
        opacity+=(1-opacity)*alpha;
        if(opacity>.96) break;
    }
    color=accumulated/max(opacity,.00001);
}
#endif

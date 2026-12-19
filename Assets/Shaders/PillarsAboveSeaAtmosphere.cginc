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
// A stationary world-space density field; the camera only integrates rays through it.
float SeaCloudDensity(float3 p, out float body, out float towerY, out float3 q)
{
    float baseY=_SeaIslandBounds.w+2;
        float offshore=smoothstep(_SeaIslandBounds.z, _SeaIslandBounds.z+240, distance(p.xz,_SeaIslandBounds.xy));
        if(offshore<.001) {body=0;towerY=0;q=0;return 0;}
        float height=(p.y-baseY)/1150;
        q=p*float3(.009,.008,.009);
        float medium=CloudNoise3(q*2.07+13.4);
        float detail=CloudNoise3(q*4.17-float3(7.1,2.8,11.3));
        body=CloudNoise3(q)*.66+medium*.24+detail*.10;
        float2 cell=floor(p.xz/650.0);
        float seed=CloudHash3(float3(cell,17));
        float2 center=(float2(CloudHash3(float3(cell,3)),CloudHash3(float3(cell,9)))-.5)*.20;
        // Far banks gradually lower and flatten into the horizon haze.
        float bankDistance=distance((cell+.5)*650.0,_SeaIslandBounds.xy);
        float horizonScale=lerp(1,.24,smoothstep(1000,2600,bankDistance));
        float towerHeight=lerp(420,1150,seed)*horizonScale;
        towerY=(p.y-baseY)/towerHeight;
        float3 lobe=float3((frac(p.x/650.0)-.5-center.x)/.42,(towerY-.46)/.50,(frac(p.z/650.0)-.5-center.y)/.42);
        // Overlapping raised billows, with erosion on several spatial scales.
        // Keep density inside the bank: thresholding the whole noise field made
        // hollow, blurry blobs instead of a lit cumulus body.
        float shape=length(lobe);
        shape=min(shape,length((lobe-float3(-.42,.24,.18))/float3(.73,.80,.76)));
        shape=min(shape,length((lobe-float3(.40,.08,-.23))/float3(.76,.67,.73)));
        float erosion=(body-.46)*.42+(medium-.5)*.14+(detail-.5)*.09;
        float mass=1-smoothstep(.89,.98,shape+erosion);
        float envelope=smoothstep(0,.035,height)*(1-smoothstep(.75,1,towerY))*mass*smoothstep(.12,.30,seed);
        float density=lerp(.65,1,body)*envelope*offshore*.010;
    return density;
}
void SeaVolumeClouds(float3 direction, float sceneDistance, out float3 color, out float opacity)
{
    color=0; opacity=0;
    if (_SeaHazeStrength < .001) return;
    float3 origin=_WorldSpaceCameraPos;
    float baseY=_SeaIslandBounds.w+2;
    float topY=baseY+1150;
    float start=0, finish=min(4200,sceneDistance);
    if (abs(direction.y) > .00001)
    {
        float a=(baseY-origin.y)/direction.y, b=(topY-origin.y)/direction.y;
        start=max(start,min(a,b)); finish=min(finish,max(a,b));
    }
    else if (origin.y<baseY || origin.y>topY) return;
    if (finish<=start) return;
    float stride=(finish-start)/64;
    float3 accumulated=0;
    [loop] for(int j=0;j<64;j++)
    {
        float3 p=origin+direction*(start+(j+.5)*stride);
        float body,towerY; float3 q;
        float density=SeaCloudDensity(p,body,towerY,q);
        if(density<.000001)continue;
        float alpha=1-exp(-density*stride);
        float3 lit=_SeaHazeColor.rgb*lerp(.55,1.45,saturate(towerY*.9+body*.25));
        float upper=CloudNoise3(q+float3(.3,.8,.2))*.7+CloudNoise3(q+float3(.6,1.4,.4))*.3;
        lit*=lerp(.74,1.10,saturate((body-upper)*2+.5));
        lit=lerp(lit,SeaHazeRadiance(direction),smoothstep(1100,2200,start+(j+.5)*stride)*.35);
        accumulated+=(1-opacity)*alpha*lit;
        opacity+=(1-opacity)*alpha;
        if(opacity>.96) break;
    }
    color=accumulated/max(opacity,.00001);
}
#endif

#ifndef RF_WORLD_SKY_INCLUDED
#define RF_WORLD_SKY_INCLUDED
#include "UnityCG.cginc"
#include "UnityLightingCommon.cginc"
sampler2D _RFWorldSkyDepth;
float4 _RFWorldGrid;  // minimum projected X,Z; inverse square world extent; pixels per direction
float4 _RFWorldHeight; // bottom, height, reference Y, enabled
float4 _RFWorldDirs[9];
half4 _RFWorldTop, _RFWorldHorizon, _RFWorldBottom;
UNITY_DECLARE_TEX2D(_RFFixedSunDepth);
float4 _RFFixedSun;
UNITY_DECLARE_TEX3D_NOSAMPLER(_RFWindowSides);
UNITY_DECLARE_TEX3D_NOSAMPLER(_RFWindowPositive);
UNITY_DECLARE_TEX3D_NOSAMPLER(_RFWindowNegative);
float4 _RFWindowOrigin, _RFWindowGrid;
float RFWindowIrradiance(float3 p,float3 n){
    if(_RFWindowOrigin.w==0)return 0;
    float3 grid=(p-_RFWindowOrigin.xyz)*_RFWindowOrigin.w;
    float3 cell=floor(grid);
    if(any(cell<0) || any(cell>=_RFWindowGrid.xyz-1))return 0;
    float3 f=grid-cell;
    float sum=0,weight=0;
    [unroll] for(int k=0;k<8;k++){
        float3 offset=float3(k&1,(k>>1)&1,k>>2);
        float3 at=(cell+offset+.5)/_RFWindowGrid.xyz;
        float4 neg=UNITY_SAMPLE_TEX3D_SAMPLER_LOD(_RFWindowNegative,_RFFixedSunDepth,at,0);
        if(neg.w<.5)continue;
        float4 pos=UNITY_SAMPLE_TEX3D_SAMPLER_LOD(_RFWindowPositive,_RFFixedSunDepth,at,0);
        float3 delta=f-offset;
        float3 limit=lerp(neg.xyz,pos.xyz,step(0,delta));
        float crossing=dot(abs(delta),step(limit,.998)/max(3*limit,.01176));
        float3 tri=lerp(1-f,f,offset);
        float w=tri.x*tri.y*tri.z*saturate((1.04-crossing)*12)*saturate(1-4*dot(n,delta));
        float4 sides=UNITY_SAMPLE_TEX3D_SAMPLER_LOD(_RFWindowSides,_RFFixedSunDepth,at,0);
        sides*=sides;
        float3 sky=float3(n.x>=0?sides.x:sides.y,n.y>=0?pos.w*pos.w:0,n.z>=0?sides.z:sides.w);
        sum+=w*dot(n*n,sky);weight+=w;
    }
    return sum/max(.0001,weight);
}
half RFStaticSun(float3 p){
    if(_RFWorldHeight.w<.5 || _WorldSpaceLightPos0.w!=0 || dot(_WorldSpaceLightPos0.xyz,_RFFixedSun.xyz)<.999)return 1;
    float2 uv=(p.xz-(p.y-_RFWorldHeight.z)*_RFFixedSun.xz/_RFFixedSun.y-_RFWorldGrid.xy)*_RFWorldGrid.z;
    if(any(uv<0) || any(uv>1))return 1;
    // Only mask direct sun where all four neighbouring rays meet an occluder above the receiver.
    float2 t=1/_RFWorldGrid.w;
    float2 cell=(floor(uv*(_RFWorldGrid.w-1))+.5)*t;
    float4 hits=float4(UNITY_SAMPLE_TEX2D_LOD(_RFFixedSunDepth,cell,0).r,UNITY_SAMPLE_TEX2D_LOD(_RFFixedSunDepth,cell+float2(t.x,0),0).r,
                       UNITY_SAMPLE_TEX2D_LOD(_RFFixedSunDepth,cell+float2(0,t.y),0).r,UNITY_SAMPLE_TEX2D_LOD(_RFFixedSunDepth,cell+t,0).r);
    float h=min(min(hits.x,hits.y),min(hits.z,hits.w));
    // A cell straddling a roof edge or doorway cannot certify the blocker at this pixel.
    if((max(max(hits.x,hits.y),max(hits.z,hits.w))-h)*_RFWorldHeight.y>2.0) return 1;
    return smoothstep(-.25,-.10,p.y-(_RFWorldHeight.x+h*_RFWorldHeight.y));
}
float RFSkyRay(float3 p,half3 n,int i,float w){
    float3 d = _RFWorldDirs[i].xyz;
    float2 uv = (p.xz - (p.y-_RFWorldHeight.z)*d.xz/d.y - _RFWorldGrid.xy)*_RFWorldGrid.z;
    float2 tile = float2(i%3,i/3);
    float2 grid=saturate(uv)*(_RFWorldGrid.w-1);
    float2 cell=min(floor(grid),_RFWorldGrid.w-2);
    float2 address=(tile+(cell+.5)/_RFWorldGrid.w)/3;
    float4 h=tex2Dlod(_RFWorldSkyDepth,float4(address,0,0));
    float2 a=grid-cell;
    // Compare each sky ray at its intersection with the receiver plane.
    float2 slope=-n.xz*d.y/(max(.08,w)*_RFWorldGrid.z*(_RFWorldGrid.w-1));
    float4 reference=p.y+.09+clamp(float4(0,slope.x,slope.y,slope.x+slope.y)-dot(slope,a),-3,3);
    float4 open=step(_RFWorldHeight.x+h*_RFWorldHeight.y,reference);
    float fraction=lerp(lerp(open.x,open.y,a.x),lerp(open.z,open.w,a.x),a.y);
    return max(any(uv<0) || any(uv>1),fraction);
}
half3 RFWorldIrradiance(float3 p,half3 n)
{
    if (_RFWorldHeight.w < .5) return 0;
    n = normalize(n);
    p += n * .16;
    float total = 0, seen = 0;
    [unroll] for (int i=0;i<9;i++) {
        float3 d = _RFWorldDirs[i].xyz;
        float w = saturate(dot(n,d));
        if(w<=0)continue;
        seen += w*RFSkyRay(p,n,i,w);
        total += w;
    }
    half3 environment = lerp(_RFWorldHorizon.rgb,n.y>=0?_RFWorldTop.rgb:_RFWorldBottom.rgb,abs(n.y));
    float high=seen/max(.001,total);
    half3 light=environment*high;
    UNITY_BRANCH if (high<.999){
        float room=saturate((RFWindowIrradiance(p,n)-high)/(1-high));
        // Give verified, dim window daylight two stops of shadow latitude. Both
        // closed rooms and fully exposed surfaces retain their original endpoints.
        light+=_RFWorldHorizon.rgb*((1-high)*4*room/(1+3*room));
    }
    #if defined(UNITY_COLORSPACE_GAMMA)
        return LinearToGammaSpace(light);
    #else
        return light;
    #endif
}
#endif

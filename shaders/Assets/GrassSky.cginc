#include "WorldSky.cginc"
#include "Lighting.cginc"

half3 RFGrassSky(float3 p,half3 n){
    if(_RFWorldHeight.w<.5)return 0;
    // Detail batches span multiple terrain patches. Read the baked sky at the blade.
    p.y+=.16;
    half3 up=half3(0,1,0);
    float side=_RFWorldDirs[1].y;
    float open=RFSkyRay(p,up,0,1);
    [unroll] for(int i=1;i<9;i+=2)open+=side*RFSkyRay(p,up,i,side);
    half3 sky=lerp(_RFWorldHorizon.rgb,n.y>=0?_RFWorldTop.rgb:_RFWorldBottom.rgb,saturate(abs(n.y)));
    sky*=open/(1+4*side);
#if defined(UNITY_COLORSPACE_GAMMA)
    sky=LinearToGammaSpace(sky);
#endif
    return sky;
}
inline fixed4 LightingGrassSky(SurfaceOutput s,UnityGI gi){return LightingLambert(s,gi);}
inline void LightingGrassSky_GI(SurfaceOutput s,UnityGIInput d,inout UnityGI gi){
    LightingLambert_GI(s,d,gi);
    #if defined(UNITY_PASS_FORWARDBASE)
        if(_RFWorldHeight.w>.5)gi.indirect.diffuse=RFGrassSky(d.worldPos,s.Normal);
    #endif
}

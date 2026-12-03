#include "WorldSky.cginc"
#include "UnityPBSLighting.cginc"
inline half4 LightingWorldStandard(SurfaceOutputStandard s,float3 view, UnityGI gi){return LightingStandard(s,view,gi);}
inline void LightingWorldStandard_GI(SurfaceOutputStandard s,UnityGIInput d,inout UnityGI gi){
    #if defined(UNITY_PASS_FORWARDBASE)
        d.atten=min(d.atten,RFStaticSun(d.worldPos));
    #endif
    LightingStandard_GI(s,d,gi);
    #if defined(UNITY_PASS_FORWARDBASE)
        if (_RFWorldHeight.w > .5) gi.indirect.diffuse = RFWorldIrradiance(d.worldPos,s.Normal)*s.Occlusion;
    #endif
}
#include "Lighting.cginc"
inline fixed4 LightingWorldLambert(SurfaceOutput s,UnityGI gi){return LightingLambert(s,gi);}
inline void LightingWorldLambert_GI(SurfaceOutput s,UnityGIInput d,inout UnityGI gi){
    #if defined(UNITY_PASS_FORWARDBASE)
        d.atten=min(d.atten,RFStaticSun(d.worldPos));
    #endif
    LightingLambert_GI(s,d,gi);
    #if defined(UNITY_PASS_FORWARDBASE)
        if (_RFWorldHeight.w > .5) gi.indirect.diffuse = RFWorldIrradiance(d.worldPos,s.Normal);
    #endif
}

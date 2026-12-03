Shader "RFOpt/WorldMaskedOverlay" {
    Properties {
        _Albedo ("Albedo", 2D) = "white" {}
        _Normal ("Normal", 2D) = "white" {}
        _PBRMap ("PBR Map", 2D) = "white" {}
        _AlbedoOverlay ("Overlay albedo", 2D) = "white" {}
        _NormalOverlay ("Overlay normal", 2D) = "white" {}
        _PBRMapOverlay ("Overlay PBR map", 2D) = "white" {}
        _OverlayTiling ("Overlay tiling", Float) = 5
        _OverlayMask ("Overlay mask", 2D) = "white" {}
        _AlbedoDetail ("Detail albedo", 2D) = "gray" {}
        _NormalDetail ("Detail normal", 2D) = "white" {}
        _PBRMapDetail ("Detail PBR map", 2D) = "white" {}
        _DetailTiling ("Detail tiling", Float) = 5
        _RoughnessAmount ("Roughness amount", Range(0,1)) = 1
        _MetallicAmount ("Metallic amount", Range(0,1)) = 1
    }
    SubShader {
        Tags { "RenderType"="Opaque" }
        LOD 200
        CGPROGRAM
        #pragma target 3.5
        #pragma only_renderers d3d11
        #pragma skip_variants LIGHTMAP_ON DIRLIGHTMAP_COMBINED DYNAMICLIGHTMAP_ON LIGHTMAP_SHADOW_MIXING SHADOWS_SHADOWMASK
        #pragma surface surf WorldStandard fullforwardshadows exclude_path:deferred exclude_path:prepass
        #include "WorldSurface.cginc"
        sampler2D _OverlayMask, _Albedo, _AlbedoOverlay, _AlbedoDetail;
        sampler2D _Normal, _NormalOverlay, _NormalDetail;
        sampler2D _PBRMap, _PBRMapOverlay, _PBRMapDetail;
        float _OverlayTiling, _DetailTiling;
        half _RoughnessAmount, _MetallicAmount;
        struct Input { float2 uv_Albedo; float2 uv_OverlayMask; };

        half3 BlendLayers(half3 baseValue, half3 overlay, half3 detail, half2 mask) {
            return lerp(lerp(baseValue, overlay, mask.r), detail, mask.g);
        }
        void surf(Input i, inout SurfaceOutputStandard o) {
            float2 uv=i.uv_Albedo, overlay=uv*_OverlayTiling, detail=uv*_DetailTiling;
            half2 mask=tex2D(_OverlayMask,i.uv_OverlayMask).rg;
            o.Albedo=BlendLayers(tex2D(_Albedo,uv).rgb,tex2D(_AlbedoOverlay,overlay).rgb,tex2D(_AlbedoDetail,detail).rgb,mask);
            o.Normal=normalize(BlendLayers(UnpackNormal(tex2D(_Normal,uv)),UnpackNormal(tex2D(_NormalOverlay,overlay)),
                                           UnpackNormal(tex2D(_NormalDetail,detail)),mask));
            half3 pbr=BlendLayers(tex2D(_PBRMap,uv).rgb,tex2D(_PBRMapOverlay,overlay).rgb,tex2D(_PBRMapDetail,detail).rgb,mask);
            o.Smoothness=1-pbr.r*_RoughnessAmount;
            o.Metallic=pbr.g*_MetallicAmount;
            o.Occlusion=pbr.b;
            o.Alpha=1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}

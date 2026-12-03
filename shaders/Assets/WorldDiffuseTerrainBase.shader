// Unity built-in shader source. Copyright (c) 2016 Unity Technologies. MIT license (see license.txt)

Shader "Hidden/RFOpt/WorldDiffuseTerrainBase" {
Properties {
    _Color ("Main Color", Color) = (1,1,1,1)
    _MainTex ("Base (RGB)", 2D) = "white" {}
    [HideInInspector] _TerrainHolesTexture("Holes Map (RGB)", 2D) = "white" {}
}
SubShader {
    Tags { "RenderType"="Opaque" }
    LOD 200

CGPROGRAM
#pragma only_renderers d3d11
#pragma skip_variants LIGHTMAP_ON DIRLIGHTMAP_COMBINED DYNAMICLIGHTMAP_ON
#include "WorldSurface.cginc"
#pragma surface surf WorldLambert exclude_path:deferred exclude_path:prepass vertex:SplatmapVert addshadow fullforwardshadows
#pragma instancing_options assumeuniformscaling nomatrices nolightprobe nolightmap forwardadd

#pragma multi_compile_local_fragment __ _ALPHATEST_ON

#define TERRAIN_BASE_PASS
#include "TerrainSplatmapCommon.cginc"

sampler2D _MainTex;
fixed4 _Color;

void surf (Input IN, inout SurfaceOutput o) {
    #ifdef _ALPHATEST_ON
        ClipHoles(IN.tc.xy);
    #endif
    fixed4 c = tex2D(_MainTex, IN.tc.xy) * _Color;
    o.Albedo = c.rgb;
    o.Alpha = c.a;
}
ENDCG

UsePass "Hidden/Nature/Terrain/Utilities/PICKING"
UsePass "Hidden/Nature/Terrain/Utilities/SELECTION"
}

Fallback "Legacy Shaders/VertexLit"
}

Shader "RFOpt/RelightSky" {
 Properties { _SunDir("Sun direction",Vector)=(0,1,0,0) }
 SubShader {
  Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
  Cull Off ZWrite Off
  Pass {
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "UnityCG.cginc"
   float4 _SunDir;
   struct V { float4 vertex : POSITION; };
   struct F { float4 pos : SV_POSITION; float3 ray : TEXCOORD0; };
   F vert(V v) { F o; o.pos=UnityObjectToClipPos(v.vertex); o.ray=v.vertex.xyz; return o; }
   half4 frag(F i) : SV_Target {
    float3 d=normalize(i.ray);
    float h=saturate(d.y);
    float3 sky=lerp(float3(.64,.75,.84),float3(.25,.47,.72),pow(h,.55));
    sky=lerp(sky,float3(.30,.32,.31),saturate(-d.y*3));
    float sun=saturate(dot(d,normalize(_SunDir.xyz)));
    sky+=float3(.15,.105,.052)*pow(sun,65);
    sky=lerp(sky,float3(1.8,1.62,1.26),smoothstep(.999968,.999994,sun));
    #ifndef UNITY_COLORSPACE_GAMMA
    sky=GammaToLinearSpace(sky);
    #endif
    return half4(sky,1);
   }
   ENDCG
  }
 }
}

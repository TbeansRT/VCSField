Shader "Hidden/RFOpt/SRInputs" {
 SubShader { Cull Off ZWrite Off ZTest Always
 Pass { HLSLPROGRAM
 #pragma target 4.5
 #pragma vertex vert
 #pragma fragment frag
 Texture2D<float4> _RFOptBackdrop;
 float4 vert(uint id:SV_VertexID):SV_POSITION {
     return float4(float2((id<<1)&2,id&2)*2-1,0,1);
 }
 float4 frag(float4 pixel:SV_POSITION):SV_Target { return _RFOptBackdrop.Load(int3((int2)pixel.xy,0)); }
 ENDHLSL }
 }
}

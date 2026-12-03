Shader "RFOpt/PackedRoomDiffuse" {
Properties { _Color("Tint",Color)=(1,1,1,1) _MainTex("Albedo",2D)="white"{} }
SubShader {
Tags { "RenderType"="Opaque" }
CGPROGRAM
#pragma surface surf Lambert noforwardadd
sampler2D _MainTex; fixed4 _Color;
struct Input { float2 uv_MainTex; };
void surf(Input i,inout SurfaceOutput o){fixed4 a=tex2D(_MainTex,i.uv_MainTex)*_Color;o.Albedo=a.rgb;o.Alpha=a.a;}
ENDCG
Pass {
 Tags { "LightMode"="ForwardAdd" }
 Blend One One ZWrite Off Fog { Color (0,0,0,0) }
 CGPROGRAM
 #pragma target 3.0
 #pragma vertex vert
 #pragma fragment frag
 #pragma multi_compile_fwdadd
 #pragma multi_compile_fog
 #include "UnityCG.cginc"
 #include "Lighting.cginc"
 #include "AutoLight.cginc"
 sampler2D _MainTex;float4 _MainTex_ST,_Color;
 float4 _RFOwner,_RFLocalA,_RFLocalB,_RFColorA,_RFColorB;
 float4x4 _RFToOwnerA,_RFToOwnerB;
 struct v2f {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float3 world:TEXCOORD1;float3 norm:TEXCOORD2;UNITY_FOG_COORDS(3)};
 bool same(float3 a,float4 b){float3 d=a-b.xyz;return b.w>0 && dot(d,d)<.000001;}
 v2f vert(appdata_full v){
   v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
   o.norm=UnityObjectToWorldNormal(v.normal);o.uv=TRANSFORM_TEX(v.texcoord,_MainTex);
   #ifdef SPOT
   if(same(_WorldSpaceLightPos0.xyz,_RFLocalA)||same(_WorldSpaceLightPos0.xyz,_RFLocalB))o.pos=float4(0,0,0,1);
   #endif
   UNITY_TRANSFER_FOG(o,o.pos);return o;
 }
 #ifdef SPOT
 float3 localTerm(float3 p,float3 n,float4 source,float4 color,float4x4 toOwner){
   if(source.w<=0)return 0;
   float4 q=mul(unity_WorldToLight,mul(toOwner,float4(p,1)));
   float attenuation=UnitySpotAttenuate(q.xyz);
   q.xy*=color.w;
   return (q.z>0 && q.w>0)?color.rgb*saturate(dot(n,normalize(source.xyz-p)))*attenuation*UnitySpotCookie(q):0;
 }
 #endif
 half4 frag(v2f i):SV_Target{
   half3 n=normalize(i.norm); UNITY_LIGHT_ATTENUATION(atten,i,i.world);
   half3 rgb=_LightColor0.rgb*saturate(dot(n,normalize(UnityWorldSpaceLightDir(i.world))))*atten;
   #ifdef SPOT
   if(same(_WorldSpaceLightPos0.xyz,_RFOwner)){
     rgb+=localTerm(i.world,n,_RFLocalA,_RFColorA,_RFToOwnerA)+localTerm(i.world,n,_RFLocalB,_RFColorB,_RFToOwnerB);
   }
   #endif
   half4 c=half4(rgb*tex2D(_MainTex,i.uv).rgb*_Color.rgb,0);UNITY_APPLY_FOG_COLOR(i.fogCoord,c,half4(0,0,0,0));return c;
 }
 ENDCG
}
}
Fallback "Legacy Shaders/Diffuse"
}

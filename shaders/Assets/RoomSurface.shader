Shader "Hidden/RFOpt/RoomSurface" {
Properties {
    _MainTex("Albedo",2D)="white"{} _Color("Tint",Color)=(1,1,1,1)
    _EmissionMap("Emission",2D)="white"{} _EmissionColor("Emission tint",Color)=(0,0,0,0)
    _Cutoff("Cutoff",Float)=.5
}
SubShader { Pass { Cull Off ZTest LEqual ZWrite On
CGPROGRAM
#pragma target 4.0
#pragma only_renderers d3d11
#pragma vertex vert
#pragma fragment frag
#include "UnityCG.cginc"
sampler2D _MainTex, _EmissionMap;
float4 _MainTex_ST,_Color,_EmissionColor;
float3 _RoomEye, _RoomRight, _RoomUp, _RoomForward;
float _RoomFloor, _RoomDepth, _RoomExtent, _RoomFace, _RoomID, _RoomCutout, _Cutoff;
struct app { float4 vertex:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; };
struct v2f { float4 pos:SV_POSITION; float3 offset:TEXCOORD0; float3 normal:TEXCOORD1; float2 uv:TEXCOORD2; };
v2f vert(app v) {
    v2f o;
    o.offset=mul(unity_ObjectToWorld,v.vertex).xyz-_RoomEye;
    o.normal=UnityObjectToWorldNormal(v.normal);
    o.uv=v.uv;
    float z=dot(o.offset,_RoomForward);
    float2 xy=float2(dot(o.offset,_RoomRight),dot(o.offset,_RoomUp));
    float w=_RoomFloor?1:z;
    float depth=_RoomFloor?1-z/_RoomDepth:.08*(_RoomDepth-z)/(_RoomDepth-.08);
    #if !defined(UNITY_REVERSED_Z)
    depth=w-depth;
    #endif
    o.pos=float4(xy/_RoomExtent,depth,w);
    return o;
}
struct result {float4 signal:SV_Target0;float4 geometry:SV_Target1;};
result frag(v2f v) {
    float2 uv=v.uv*_MainTex_ST.xy+_MainTex_ST.zw;
    float4 base=tex2D(_MainTex,uv)*_Color;
    if(_RoomCutout)clip(base.a-_Cutoff);
    float3 rgb=max(0,_RoomFloor?base.rgb:_EmissionColor.rgb*tex2D(_EmissionMap,uv).rgb);
    #ifdef UNITY_COLORSPACE_GAMMA
    rgb=GammaToLinearSpace(rgb);
    #endif
    float3 n=normalize(v.normal);
    if(dot(n,_RoomFloor?float3(0,1,0):-v.offset)<0)n=-n;
    if(!_RoomFloor)clip(max(rgb.r,max(rgb.g,rgb.b))-.012);
    // Octahedral normal fits in one exact integer in the float geometry target.
    n/=max(.00001,abs(n.x)+abs(n.y)+abs(n.z));
    float2 oct=n.z>=0?n.xy:(1-abs(n.yx))*float2(n.x>=0?1:-1,n.y>=0?1:-1);
    float2 packed=floor((oct*.5+.5)*255+.5);
    result o;
    o.signal=float4(rgb,_RoomID);
    o.geometry=float4(v.offset,packed.x+256*packed.y+65536*_RoomFace);
    return o;
}
ENDCG
} } }

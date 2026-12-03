Shader "Hidden/RFOpt/MapSurface" {
Properties {
    _MainTex("Albedo",2D)="white"{} _Color("Tint",Color)=(1,1,1,1)
    _EmissionMap("Emission",2D)="white"{} _EmissionColor("Emission tint",Color)=(1,1,1,1) _Cutoff("Cutoff",Float)=.5
}
SubShader { Pass { Cull Off ZWrite On ZTest LEqual
CGPROGRAM
#pragma target 4.0
#pragma only_renderers d3d11
#pragma vertex vert
#pragma fragment frag
#include "UnityCG.cginc"
sampler2D _MainTex,_EmissionMap;
Texture2D<float4> _RFPeelGeometry;
float4 _MainTex_ST,_Color;
float3 _RFBakeEye,_RFBakeDir,_RFBakeRight,_RFBakeUp,_RFBakeExtent;
float _RFBakeFloor,_RFBakePeel,_RFBakePage,_RFBakeCutout,_Cutoff;
struct app {float4 vertex:POSITION;float3 normal:NORMAL;float2 uv:TEXCOORD0;};
struct v2f {float4 pos:SV_POSITION;float3 world:TEXCOORD0;float3 normal:TEXCOORD1;float2 uv:TEXCOORD2;};
v2f vert(app v){
    v2f o;o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
    float3 p=o.world-_RFBakeEye;
    float z=dot(p,_RFBakeDir)/_RFBakeExtent.z;
    #if defined(UNITY_REVERSED_Z)
    z=1-z;
    #endif
    o.pos=float4(dot(p,_RFBakeRight)/_RFBakeExtent.x,dot(p,_RFBakeUp)/_RFBakeExtent.y,z,1);
    o.normal=UnityObjectToWorldNormal(v.normal);o.uv=v.uv*_MainTex_ST.xy+_MainTex_ST.zw;return o;
}
struct Surface {float4 color:SV_Target0;float4 position:SV_Target1;};
Surface frag(v2f i){
    float3 n=normalize(i.normal);
    float4 base=tex2D(_MainTex,i.uv)*_Color;
    if(_RFBakeCutout)clip(base.a-_Cutoff);
    if(_RFBakePeel){
        float4 prior=_RFPeelGeometry.Load(int3((int2)i.pos.xy,0));
        if(prior.w==0 || dot(i.world-prior.xyz,_RFBakeDir)<.035)discard;
    }
    if(_RFBakeFloor){
        if(n.y<0)n=-n;
        clip(n.y-.65);
    }else{
        // Assign a surface to exactly one of the six projections, including ties.
        float3 a=abs(n);float3 axis=a.x>=a.y && a.x>=a.z?float3(sign(n.x),0,0):
            (a.y>=a.z?float3(0,sign(n.y),0):float3(0,0,sign(n.z)));
        if(dot(axis,-_RFBakeDir)<.5)discard;
    }
    float3 rgb=_RFBakeFloor?base.rgb:tex2D(_EmissionMap,i.uv).rgb;
    #ifdef UNITY_COLORSPACE_GAMMA
    rgb=GammaToLinearSpace(max(0,rgb));
    #endif
    if(!_RFBakeFloor)clip(max(rgb.r,max(rgb.g,rgb.b))-.001);
    n/=max(.00001,abs(n.x)+abs(n.y)+abs(n.z));
    float2 oct=n.z>=0?n.xy:(1-abs(n.yx))*float2(n.x>=0?1:-1,n.y>=0?1:-1);
    float2 packed=floor((oct*.5+.5)*255+.5);
    Surface o;o.color=float4(rgb,_RFBakePage);o.position=float4(i.world,1+packed.x+256*packed.y);return o;
}
ENDCG
}
Pass { Cull Off ZWrite Off ZTest Always
CGPROGRAM
#pragma target 4.0
#pragma only_renderers d3d11
#pragma vertex vert
#pragma fragment frag
float4 _EmissionColor;
float4 vert(uint i:SV_VertexID):SV_POSITION {return float4((i==1)?3:-1,(i==2)?3:-1,.5,1);}
float4 frag():SV_Target {return any(_EmissionColor!=0)?1:0;}
ENDCG
} } }

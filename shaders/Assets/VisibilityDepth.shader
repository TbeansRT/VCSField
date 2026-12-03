Shader "Hidden/RFOpt/VisibilityDepth" {
SubShader { Pass {
    Cull Off ZTest Always ZWrite Off Blend One One BlendOp Min
    CGPROGRAM
    #pragma target 5.0
    #pragma only_renderers d3d11
    #pragma vertex vert
    #pragma geometry geom
    #pragma fragment frag
    #include "UnityCG.cginc"
    float4x4 _RFProofVP,_RFProofView;
    float _RFProofNear,_RFProofSamples;
    float3 _RFProofEye;
    struct Vertex { float4 clip:SV_POSITION; float depth:TEXCOORD0; float3 world:TEXCOORD1; };
    struct Sample { float4 clip:SV_POSITION; noperspective float3 bary:TEXCOORD0; noperspective float iz:TEXCOORD1; };
    Vertex vert(float4 vertex:POSITION){
        Vertex o;float4 p=mul(unity_ObjectToWorld,vertex);
        o.world=p.xyz;o.clip=mul(_RFProofVP,p);o.depth=-mul(_RFProofView,p).z;
        o.clip.z=.5*o.clip.w;return o;
    }
    [maxvertexcount(3)]
    void geom(triangle Vertex v[3],inout TriangleStream<Sample> stream){
        if(dot(cross(v[1].world-v[0].world,v[2].world-v[0].world),_RFProofEye-v[0].world)<=0)return;
        if(min(v[0].depth,min(v[1].depth,v[2].depth))<=_RFProofNear)return;
        [unroll]for(int i=0;i<3;i++){ Sample o;o.clip=v[i].clip;
            o.bary=float3(i==0,i==1,i==2);o.iz=1/v[i].depth;stream.Append(o);}
    }
    float frag(Sample s):SV_Target {
        float3 margin=.501*(abs(ddx(s.bary))+abs(ddy(s.bary)));
        if(_RFProofSamples==0)clip(min(s.bary.x-margin.x,min(s.bary.y-margin.y,s.bary.z-margin.z))-.00001);
        return rcp(max(.0000001,s.iz-.502*(abs(ddx(s.iz))+abs(ddy(s.iz)))))+.075;
    }
    ENDCG
} } }

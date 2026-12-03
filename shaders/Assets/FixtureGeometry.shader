Shader "Hidden/RFOpt/FixtureGeometry" {
SubShader { Pass {
    Cull Off ZTest Always ZWrite Off
    CGPROGRAM
    #pragma target 5.0
    #pragma only_renderers d3d11
    #pragma vertex vert
    #pragma geometry geom
    #pragma fragment frag
    int _RFShapeStride;
    struct Vertex { float4 p:SV_POSITION; };
    struct Sample { float4 clip:SV_POSITION; float3 positionOS:TEXCOORD0; };
    Vertex vert(float4 p:POSITION){Vertex v;v.p=p;return v;}
    // Sample whole triangles from each submesh, including meshes with CPU read access disabled.
    [maxvertexcount(3)]
    void geom(triangle Vertex v[3],uint id:SV_PrimitiveID,inout PointStream<Sample> stream){
        if(id%_RFShapeStride)return;
        uint x=3*(id/_RFShapeStride);
        [unroll] for(int i=0;i<3;i++){
            Sample s;s.clip=float4((x+i+.5)/384*2-1,0,.5,1);s.positionOS=v[i].p.xyz;
            stream.Append(s);stream.RestartStrip();
        }
    }
    float4 frag(Sample s):SV_Target{return float4(s.positionOS,1);}
    ENDCG
} } }

#include <d3d11.h>
#include <wrl/client.h>
#include <atomic>
#include <cstring>
#include <vector>
using Microsoft::WRL::ComPtr;

namespace {
enum Phase { Idle, Queued, Submitted, Ready, Failed };
std::atomic<int> phase{Idle};
ComPtr<ID3D11Buffer> vertex, index, vertexStage, indexStage;
ComPtr<ID3D11DeviceContext> context;
ComPtr<ID3D11Query> fence;
std::vector<unsigned char> vertices, indices;
int vertexSize, indexSize;

void clearJob() {
    vertex.Reset(); index.Reset(); vertexStage.Reset(); indexStage.Reset();
    fence.Reset(); context.Reset();
    vertices.clear(); indices.clear();
    phase.store(Idle, std::memory_order_release);
}
bool matches(ID3D11Buffer* buffer, UINT bytes, UINT binding) {
    D3D11_BUFFER_DESC d{}; buffer->GetDesc(&d);
    return (d.BindFlags & binding) && d.ByteWidth >= bytes && d.ByteWidth - bytes <= 15;
}
HRESULT staging(ID3D11Device* device, ID3D11Buffer* source, ID3D11Buffer** result) {
    D3D11_BUFFER_DESC d{}; source->GetDesc(&d);
    d.BindFlags=0; d.MiscFlags=0; d.StructureByteStride=0;
    d.CPUAccessFlags=D3D11_CPU_ACCESS_READ; d.Usage=D3D11_USAGE_STAGING;
    return device->CreateBuffer(&d,nullptr,result);
}
HRESULT copyBytes(ID3D11Buffer* buffer, std::vector<unsigned char>& bytes) {
    D3D11_MAPPED_SUBRESOURCE map{};
    HRESULT hr=context->Map(buffer,0,D3D11_MAP_READ,D3D11_MAP_FLAG_DO_NOT_WAIT,&map);
    if (SUCCEEDED(hr)) {
        std::memcpy(bytes.data(),map.pData,bytes.size());
        context->Unmap(buffer,0);
    }
    return hr;
}
}
extern "C" __declspec(dllexport) int __stdcall BeginRead(ID3D11Buffer* vb, ID3D11Buffer* ib, int vbBytes, int ibBytes) {
    if (phase.load(std::memory_order_acquire)!=Idle || !vb || !ib || vbBytes<=0 || ibBytes<=0 ||
        vbBytes>8*1024*1024 || ibBytes>2*1024*1024 ||
        !matches(vb,vbBytes,D3D11_BIND_VERTEX_BUFFER) || !matches(ib,ibBytes,D3D11_BIND_INDEX_BUFFER)) return 0;
    vertex=vb; index=ib; vertexSize=vbBytes; indexSize=ibBytes;
    phase.store(Queued,std::memory_order_release);
    return 1;
}
// The immediate context is used exclusively from Unity's render-thread callback.
extern "C" __declspec(dllexport) void __stdcall RenderEvent(int action) {
    int state=phase.load(std::memory_order_acquire);
    if (action<0) { clearJob(); return; }
    try {
        if (state==Queued) {
            ComPtr<ID3D11Device> dev; vertex->GetDevice(&dev);
            ComPtr<ID3D11Device> idev; index->GetDevice(&idev);
            D3D11_QUERY_DESC query{D3D11_QUERY_EVENT,0};
            if (dev.Get()!=idev.Get() || FAILED(staging(dev.Get(),vertex.Get(),&vertexStage)) ||
                FAILED(staging(dev.Get(),index.Get(),&indexStage)) || FAILED(dev->CreateQuery(&query,&fence))) {
                phase.store(Failed,std::memory_order_release); return;
            }
            vertices.resize(vertexSize); indices.resize(indexSize);
            dev->GetImmediateContext(&context); context->CopyResource(vertexStage.Get(),vertex.Get());
            context->CopyResource(indexStage.Get(),index.Get()); context->End(fence.Get());
            phase.store(Submitted,std::memory_order_release); return;
        }
        if (state!=Submitted) return;
        BOOL done=FALSE;
        HRESULT hr=context->GetData(fence.Get(),&done,sizeof(done),D3D11_ASYNC_GETDATA_DONOTFLUSH);
        if (hr==S_FALSE || (hr==S_OK && !done)) return;
        if (hr==S_OK) hr=copyBytes(vertexStage.Get(),vertices);
        if (hr==S_OK) hr=copyBytes(indexStage.Get(),indices);
        if (hr==DXGI_ERROR_WAS_STILL_DRAWING) return;
        phase.store(hr==S_OK?Ready:Failed,std::memory_order_release);
    } catch (...) {phase.store(Failed,std::memory_order_release);}
}
extern "C" __declspec(dllexport) int __stdcall Status() {return phase.load(std::memory_order_acquire);}
extern "C" __declspec(dllexport) int __stdcall FinishRead(unsigned char* v,int vSize,unsigned char* i,int iSize) {
    int state=phase.load(std::memory_order_acquire);
    if (state!=Ready && state!=Failed) return 0;
    bool ok=state==Ready && v && i && vSize==vertexSize && iSize==indexSize;
    if (ok) { std::memcpy(v,vertices.data(),vSize);std::memcpy(i,indices.data(),iSize); }
    clearJob();return ok?1:0;
}

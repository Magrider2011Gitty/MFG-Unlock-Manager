// Platzhalter für das Modell, nur zum Prüfen: mischt jedes Bild zur Hälfte mit dem vorigen, das über die Bewegung nachgeführt wird.
// Stimmen Richtung, Maßstab, Tiefe oder Verlauf nicht, kommt ein messbar anderes Bild heraus.
#pragma once
#include "../src/mfg_nr_stage.hpp"
#include <d3dcompiler.h>
#include <cstring>
#include <initializer_list>

struct TestModel : mfg_nr::Model
{
	static constexpr UINT N = 4;
	ID3D12Device *dev = nullptr; ID3D12RootSignature *rs = nullptr; ID3D12PipelineState *pso = nullptr; ID3D12DescriptorHeap *heap = nullptr;
	ID3D12Resource *hist = nullptr; UINT step = 0, slot = 0; int prepared = 0, mode = 0;   // mode 1: lehnt ab, 2: stürzt ab
	bool last_reset = false; float last_sx = 0;
	~TestModel() { for (IUnknown *u : { (IUnknown *)rs, (IUnknown *)pso, (IUnknown *)heap, (IUnknown *)hist }) if (u) u->Release(); }
	const char *name() const override { return "test"; }

	bool prepare(ID3D12Device *d, ID3D12GraphicsCommandList *, mfg_nr::Size s, const mfg_nr::Settings &) override
	{
		++prepared; dev = d;
		if (rs == nullptr)
		{
			static const char src[] =
				"Texture2D<float4> C:register(t0); Texture2D<float> D:register(t1); Texture2D<float2> M:register(t2); Texture2D<float4> H:register(t3); RWTexture2D<float4> O:register(u0);"
				"cbuffer K:register(b0){ float2 scale; uint reset; uint rev; float amount; float3 pad; }"
				"[numthreads(8,8,1)] void main(uint3 i:SV_DispatchThreadID){ uint w,h,mw,mh,dw,dh; C.GetDimensions(w,h); M.GetDimensions(mw,mh); D.GetDimensions(dw,dh); if(i.x>=w||i.y>=h) return;"
				"float4 c=C[i.xy]; float2 mv=M[i.xy*uint2(mw,mh)/uint2(w,h)]*scale; float d=D[i.xy*uint2(dw,dh)/uint2(w,h)]; if(rev) d=1-d;"
				"int2 p=clamp(int2(round(float2(i.xy)+mv)),int2(0,0),int2(w-1,h-1)); float3 o=reset?c.rgb:0.5*c.rgb+0.5*H[p].rgb; O[i.xy]=float4(lerp(c.rgb,o,amount),d); }";
			ID3DBlob *b = nullptr, *e = nullptr;
			if (FAILED(D3DCompile(src, sizeof(src) - 1, nullptr, nullptr, nullptr, "main", "cs_5_0", 0, 0, &b, &e))) return false;
			D3D12_DESCRIPTOR_RANGE r[2] = { { D3D12_DESCRIPTOR_RANGE_TYPE_SRV, 4, 0, 0, 0 }, { D3D12_DESCRIPTOR_RANGE_TYPE_UAV, 1, 0, 0, 4 } };
			D3D12_ROOT_PARAMETER p[2] = {}; p[0].ParameterType = D3D12_ROOT_PARAMETER_TYPE_DESCRIPTOR_TABLE; p[0].DescriptorTable = { 2, r };
			p[1].ParameterType = D3D12_ROOT_PARAMETER_TYPE_32BIT_CONSTANTS; p[1].Constants = { 0, 0, 8 };
			D3D12_ROOT_SIGNATURE_DESC rd = { 2, p, 0, nullptr, D3D12_ROOT_SIGNATURE_FLAG_NONE }; ID3DBlob *sb = nullptr;
			if (FAILED(D3D12SerializeRootSignature(&rd, D3D_ROOT_SIGNATURE_VERSION_1, &sb, &e)) || FAILED(d->CreateRootSignature(0, sb->GetBufferPointer(), sb->GetBufferSize(), IID_PPV_ARGS(&rs)))) return false;
			D3D12_COMPUTE_PIPELINE_STATE_DESC pd = {}; pd.pRootSignature = rs; pd.CS = { b->GetBufferPointer(), b->GetBufferSize() };
			if (FAILED(d->CreateComputePipelineState(&pd, IID_PPV_ARGS(&pso)))) return false;
			D3D12_DESCRIPTOR_HEAP_DESC hd = { D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV, 5 * N, D3D12_DESCRIPTOR_HEAP_FLAG_SHADER_VISIBLE, 0 };
			if (FAILED(d->CreateDescriptorHeap(&hd, IID_PPV_ARGS(&heap)))) return false;
			step = d->GetDescriptorHandleIncrementSize(hd.Type); b->Release(); sb->Release();
		}
		if (hist) hist->Release();
		D3D12_HEAP_PROPERTIES hp = { D3D12_HEAP_TYPE_DEFAULT }; D3D12_RESOURCE_DESC rd = {}; rd.Dimension = D3D12_RESOURCE_DIMENSION_TEXTURE2D; rd.Width = s.w; rd.Height = s.h; rd.DepthOrArraySize = 1; rd.MipLevels = 1;
		rd.Format = DXGI_FORMAT_R8G8B8A8_UNORM; rd.SampleDesc.Count = 1;
		return SUCCEEDED(d->CreateCommittedResource(&hp, D3D12_HEAP_FLAG_NONE, &rd, D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE, nullptr, IID_PPV_ARGS(&hist)));
	}

	bool record(ID3D12GraphicsCommandList *l, const mfg_nr::Frame &f, const mfg_nr::Settings &s) override
	{
		if (mode == 1) return false;
		if (mode == 2) *reinterpret_cast<volatile int *>(0) = 1;
		last_reset = f.reset; last_sx = f.mv_scale_x; slot = (slot + 1) % N;
		D3D12_CPU_DESCRIPTOR_HANDLE c = heap->GetCPUDescriptorHandleForHeapStart(); c.ptr += SIZE_T(slot) * 5 * step;
		for (ID3D12Resource *r : { f.color, f.depth, f.motion, hist }) { dev->CreateShaderResourceView(r, nullptr, c); c.ptr += step; }
		dev->CreateUnorderedAccessView(f.output, nullptr, nullptr, c);
		D3D12_GPU_DESCRIPTOR_HANDLE g = heap->GetGPUDescriptorHandleForHeapStart(); g.ptr += UINT64(slot) * 5 * step;
		struct { float sx, sy; UINT reset, rev; float amount, pad[3]; } k = { f.mv_scale_x, f.mv_scale_y, f.reset, f.depth_reversed, s.intensity };
		l->SetDescriptorHeaps(1, &heap); l->SetComputeRootSignature(rs); l->SetPipelineState(pso); l->SetComputeRootDescriptorTable(0, g); l->SetComputeRoot32BitConstants(1, 8, &k, 0);
		const D3D12_RESOURCE_DESC d = f.color->GetDesc(); l->Dispatch((UINT(d.Width) + 7) / 8, (d.Height + 7) / 8, 1);
		D3D12_RESOURCE_BARRIER b[2] = {};
		b[0].Transition = { f.color, 0, D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE, D3D12_RESOURCE_STATE_COPY_SOURCE }; b[1].Transition = { hist, 0, D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE, D3D12_RESOURCE_STATE_COPY_DEST };
		l->ResourceBarrier(2, b); l->CopyResource(hist, f.color);
		for (auto &x : b) { auto t = x.Transition.StateBefore; x.Transition.StateBefore = x.Transition.StateAfter; x.Transition.StateAfter = t; }
		l->ResourceBarrier(2, b);
		return true;
	}
};

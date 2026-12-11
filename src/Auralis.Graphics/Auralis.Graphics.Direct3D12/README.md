# Auralis.Graphics.Direct3D12

The Direct3D 12 backend implements backend-neutral contracts in `Auralis.Graphics`. Native Windows/D3D12/DXGI types, Silk.NET references and unsafe code are confined to this project. Common graphics contracts do not expose native or binding-specific types.

## Native binding

The exclusive binding is **Silk.NET 2.23.0**: `Silk.NET.Direct3D12` and `Silk.NET.DXGI`. Both direct package references remain confined to `Auralis.Graphics.Direct3D12.csproj`. No TerraFX, Vortice, SharpDX or alternative native D3D12/DXGI binding is used by this implementation.

Generated API entry points used include:
- DXGI: `DXGI.CreateDXGIFactory1`, `IDXGIFactory1.EnumAdapters1`, `IDXGIFactory4.EnumWarpAdapter`, `IDXGIAdapter1.GetDesc1`.
- D3D12: `D3D12.CreateDevice`, `D3D12.GetDebugInterface`, `ID3D12Device.CheckFeatureSupport`, `ID3D12Device.GetDeviceRemovedReason`, `ID3D12Debug.EnableDebugLayer`, `ID3D12Debug1.SetEnableGPUBasedValidation`.

## Device creation and capability negotiation

The provider enumerates adapters and probes D3D12 support using the null-output `D3D12.CreateDevice` support-test form. Logical-device creation reacquires the selected adapter by LUID, rejects stale IDs, prefers local hardware over WARP, applies requested debug configuration before the first logical device, and creates a real `ID3D12Device`. Partial native state is released on every failure path.

Native queries cover feature levels 11.0–12.2, shader models 6.0/5.1, root signatures 1.2/1.0, Options2/3/5/6/7 tiers, resource binding, GPU virtual-address width, command queue priority/type support, format support and multisample quality levels. Capabilities are not inferred from the backend name. D3D12 API guarantees are mapped to common limits; the buffer-size limit is derived from the native GPU VA width.

Sample-count queries test 1, 2, 4, 8, 16, 32 and 64 independently. A sample count is advertised only when the native query succeeds and reports a non-zero quality-level count. `E_INVALIDARG`, `E_FAIL` and `DXGI_ERROR_UNSUPPORTED` are treated as unsupported pairs only for this optional query. Other failed HRESULTs preserve their operation and native code; `E_FAIL` is not globally swallowed.

Requested, supported and enabled feature bits are exposed separately on the concrete device. The native features currently modelled here do not require a separate per-device enable step after device creation, so the enabled set equals the positively queried supported set. Unsupported required features, queues or descriptor-indexing semantics fail with the corresponding common graphics exceptions before the device is returned. Descriptor indexing is conservative: tier 2+ provides variable descriptor count only; partially-bound and update-after-bind capabilities are not claimed.

## Debug facilities and device health

A process-wide lock serializes debug-layer setup and the first logical-device creation. Requested debug-layer and GPU-based validation initialization occurs before the first device. Requested facilities unavailable on the host cause clear operation-specific HRESULT diagnostics.

The concrete device owns the D3D12 native device and the Silk.NET API loader context. Device health polling calls `GetDeviceRemovedReason`, tracks operational/lost/disposed states, exposes the HRESULT failure reason and raises status-change notifications. Native calls are protected against concurrent disposal. Disposal clears the pointer, releases once, disposes the loader context and is idempotent.

## COM ownership

Silk.NET 2.23.0 `ComPtr<T>.Dispose()` releases but does not clear its stored handle, and shallow struct copies do not AddRef. Auralis uses explicit raw COM pointers with single-release ownership paths. Failed HRESULTs with non-null output references are cleaned up. Adapter leases retain the DXGI loader context; the device retains the D3D12 loader context. No finalizers or SafeHandle substitutes are used.

## Boundaries and testing

The backend accepts compiled DXIL and rejects incompatible shader formats; it does not compile shaders or integrate DXC. It does not depend on `Auralis.Rendering`, implement render graphs/materials/scheduling, or use reflection-based discovery.

Windows tests cover DXGI adapter enumeration, actual device creation, native capability reporting, device health/disposal, WARP software-device creation where available, and rejection of unsupported required capabilities. WARP does not validate advanced physical-GPU capabilities. Managed tests cover capability mapping, format mappings and sample-query HRESULT behavior.

D3D12-04 through D3D12-18 remain separate roadmap work: queues/command lists, synchronization, resources/memory, barriers, descriptors, pipelines, commands, presentation, expanded diagnostics, ray tracing resource creation, residency, VRS, multi-GPU and final integration.

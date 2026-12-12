# Auralis.Graphics.Direct3D12

## Purpose and boundaries

This project implements the low-level Direct3D 12 backend for Auralis's backend-independent graphics contracts. Native Windows, Direct3D 12, DXGI and Silk.NET types, along with unsafe interop, remain confined to this assembly. Common graphics contracts do not expose native or binding-specific types.

The backend implements GPU-facing functionality only and does not depend on `Auralis.Rendering`. Render graphs, materials, renderer scheduling, frame orchestration and scene rendering belong to that higher-level project. Backend registration remains explicit; reflection-based discovery, assembly scanning and runtime-reflection resource registries are not used.

## Exclusive native binding

The exclusive Direct3D 12 and DXGI binding is **Silk.NET 2.23.0**:

- `Silk.NET.Direct3D12` version `2.23.0`
- `Silk.NET.DXGI` version `2.23.0`

Both direct package references remain confined to `Auralis.Graphics.Direct3D12.csproj`. No second Direct3D 12 or DXGI binding is used. Do not mix bindings or introduce a second binding to fill perceived API gaps. If a required symbol is absent in the pinned package, inspect the generated source and package contents, document the exact missing declaration, and request an architectural decision.

The complete candidate analysis and the pinned Silk.NET API/COM ownership review are documented in [NATIVE-BINDING-COMPARISON.md](NATIVE-BINDING-COMPARISON.md).

## Generated Silk.NET API surface used by D3D12-02

**DXGI**
- `DXGI.CreateDXGIFactory1(Guid*, void**)`
- `IDXGIFactory1.QueryInterface(Guid*, void**)`
- `IDXGIFactory1.EnumAdapters1(uint, IDXGIAdapter1**)`
- `IDXGIFactory4.EnumWarpAdapter(Guid*, void**)`
- `IDXGIAdapter1.GetDesc1(AdapterDesc1*)`

**Direct3D 12**
- `D3D12.CreateDevice(IUnknown*, D3DFeatureLevel, Guid*, void**)` for the null-output support probe.

The generated `AdapterDesc1` supplies adapter description, vendor/device IDs, dedicated video memory, LUID and flags. The Auralis adapter ID is derived from both 32-bit halves of the complete DXGI LUID and does not depend on display name or enumeration order. A DXGI LUID is a system-context-local identifier; it is not a permanent physical-hardware identity guaranteed across Windows restarts, installations or system changes.

## Adapter discovery and provider

`D3D12GraphicsBackendProvider` implements `IGraphicsBackendProvider`. It reports whether the required Windows runtime libraries are loadable and enumerates DXGI adapters that pass a D3D12 feature-level 11.0 support probe.

The enumerator:
- Creates a DXGI factory through Silk.NET.
- Enumerates `IDXGIAdapter1` objects using `EnumAdapters1`.
- Queries `IDXGIFactory4` as an optional interface and enumerates WARP separately when the interface and runtime support it.
- Reacquires a selected adapter by its stable LUID for the dependent logical-device creation path.
- Maps vendor/device IDs, adapter name and dedicated memory.
- Uses `DXGI_ADAPTER_FLAG_SOFTWARE` to identify software adapters. `DXGI_ADAPTER_FLAG_REMOTE` is reserved and always zero in `DXGI_ADAPTER_DESC1`, so remote status is not inferred; non-software adapters remain `Unknown` rather than guessing integrated/discrete/remote status from memory or name.
- Checks cancellation during enumeration, WARP discovery and adapter reacquisition.

The adapter probe calls `D3D12.CreateDevice` with feature level 11.0 and a null output pointer. This is the native support-test form and does not create or retain a hidden logical device. Hardware adapters are preferred over WARP for default selection by the provider in D3D12-03.

Optional Factory4/WARP discovery has genuine fallback behavior: when Factory4 is unavailable, the base Factory1 hardware enumeration remains usable. The adapter support probe treats every non-negative HRESULT (including the documented `S_FALSE` null-output result) as success and only `DXGI_ERROR_UNSUPPORTED` as an unsupported-adapter result. `E_INVALIDARG`, `E_NOINTERFACE` and other negative results retain the native failure operation and HRESULT; they are not silently reclassified as adapter absence. This is distinct from the optional Factory1-to-Factory4 `QueryInterface` call, where `E_NOINTERFACE` genuinely means that the optional interface is unavailable. `DXGI_ERROR_NOT_FOUND` enumeration termination is treated as absence.

## COM ownership and loader lifetime

Silk.NET 2.23.0's generated `ComPtr<T>.Dispose()` calls `Release()` without clearing its stored handle. A shallow value-type copy does not call `AddRef()`. It is therefore not treated as an automatically safe owning wrapper.

D3D12-02 uses explicit raw COM pointers and single-owner release paths:
- Every acquired factory, adapter and optional Factory4 reference has one release responsibility.
- References acquired from failed HRESULT calls are released if the output pointer is non-null.
- Factory and per-adapter references are released in `finally` blocks.
- `D3D12AdapterLease` is a reference type that owns one adapter reference and retains the Silk.NET DXGI API loader context until that reference has been released.
- Lease disposal atomically clears the pointer, releases it exactly once, and disposes the retained loader context.
- No finalizers or `SafeHandle` shortcuts are introduced.

## Cancellation and errors

Cancellation is checked before native work, on each enumeration iteration, before WARP discovery and before returning the completed adapter list. All acquired native references are released when cancellation interrupts the operation.

HRESULT handling is local to the native operation. The enumerator filters only expected absence/unsupported conditions; unexpected failures pass through `D3D12HResult.ThrowIfFailed` with the operation name and original code. Do not replace native failure information with a generic exception.

## D3D12-03 dependency

This PR implements adapter discovery and the provider contract but does not yet create a logical device. The device-creation path is implemented in dependent [PR #35](https://github.com/AuralisEngine/Auralis/pull/35), which reacquires the LUID-selected adapter, creates a real `ID3D12Device`, queries capabilities and validates required features.

## Dependency and CI audit

Windows CI restores the solution and checks the backend's direct references, restored dependency graph and source/project files. It requires direct `Silk.NET.Direct3D12` and `Silk.NET.DXGI` references at 2.23.0 only in this project and rejects alternative native D3D12/DXGI binding packages/namespaces.

## Testing

The dedicated project is `Tests/Auralis.Graphics.Direct3D12.Tests`. Managed tests cover stable LUID identity, adapter classification, metadata, runtime status and cancellation. Windows integration tests invoke native DXGI enumeration and verify unique, non-default adapter IDs. The #34 Windows CI run passed the backend build and both graphics test-project builds with zero warnings, 32/32 D3D12 tests and 223/223 common graphics tests.

Adapter enumeration verifies only DXGI discovery and the D3D12 feature-level support probe. WARP is opportunistic and its presence does not establish support for advanced physical-GPU capabilities. Physical GPU validation must be reported separately.

## Remaining roadmap

D3D12-03 implements logical-device creation and capability negotiation in #35. D3D12-04 through D3D12-18 remain separate roadmap work: queues/command lists, fences and synchronization, resources and memory, barriers, descriptors, pipelines, commands, presentation, expanded diagnostics, ray-tracing resources, tiled-resource residency, variable-rate shading, device groups and final integration/hardware validation.

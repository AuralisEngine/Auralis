# Auralis.Graphics.Direct3D12

The Direct3D 12 backend implements the backend-neutral contracts in `Auralis.Graphics`. All native Windows/D3D12/DXGI types, Silk.NET references and unsafe code are confined to this project. Common graphics contracts do not expose native or binding-specific types.

The backend implements low-level GPU operations only. Render graphs, materials, renderer scheduling, scene rendering and other higher-level systems belong in `Auralis.Rendering`, which is not referenced by this project.

## Native binding

The exclusive Direct3D 12 and DXGI binding is **Silk.NET 2.23.0**:

- `Silk.NET.Direct3D12` version `2.23.0`
- `Silk.NET.DXGI` version `2.23.0`

Both packages are direct references only in `Auralis.Graphics.Direct3D12.csproj`. No TerraFX, Vortice, SharpDX or other Direct3D 12/DXGI binding is used by this implementation.

The backend calls Silk.NET's generated low-level interfaces and API entry points. It does not use a handwritten COM vtable or a second native binding to fill gaps. The D3D12-02 implementation uses these exact generated entry points:

- `Silk.NET.DXGI.DXGI.CreateDXGIFactory1(Guid*, void**)`
- `IDXGIFactory1.QueryInterface(Guid*, void**)`
- `IDXGIFactory1.EnumAdapters1(uint, IDXGIAdapter1**)`
- `IDXGIFactory4.EnumWarpAdapter(Guid*, void**)`
- `IDXGIAdapter1.GetDesc1(AdapterDesc1*)`
- `Silk.NET.Direct3D12.D3D12.CreateDevice(IUnknown*, D3DFeatureLevel, Guid*, void**)`

The generated `AdapterDesc1` contains a fixed `WCHAR[128]` description, vendor/device IDs, dedicated video memory, a `Luid` and DXGI flags. Adapter identifiers are derived from the complete LUID, not an enumeration index or display name.

## Adapter discovery

`D3D12GraphicsBackendProvider` implements `IGraphicsBackendProvider`. `IsAvailable` indicates only that the Windows system runtime libraries can be loaded; it does not promise that a capable adapter exists.

Adapter enumeration creates a DXGI factory, queries optional `IDXGIFactory4` support, enumerates `IDXGIAdapter1` objects and probes each candidate with `D3D12.CreateDevice` using feature level 11.0 and a null output pointer. This is the documented support-probe form; no logical device is created or retained. Hardware and WARP are deduplicated by LUID. If `IDXGIFactory4` or WARP is unavailable, enumeration continues with the adapters supplied by `IDXGIFactory1`.

DXGI software and remote flags are mapped to `Cpu` and `Virtual`. Ordinary hardware remains `Unknown`: `DXGI_ADAPTER_DESC1` does not distinguish integrated and discrete GPUs, and this backend does not guess from memory size.

Only baseline feature-level 11.0 semantics are exposed in adapter metadata. Fine-grained device features and format support are queried during logical device creation in D3D12-03. `CreateDeviceAsync` still reports an explicit D3D12-03 not-yet-implemented status; this PR does not return a partial device.

## COM ownership and lifetime

Silk.NET 2.23.0's generated `ComPtr<T>` is not used as an owning RAII wrapper. In the pinned source, `Dispose()` calls `Release()` but does not clear `Handle`; struct copies also copy the raw pointer without incrementing the COM reference count. Repeated disposal can therefore release the same reference more than once.

Auralis uses explicit raw interface pointers and one release path per acquired reference:

- Each successful factory, adapter and optional Factory4 query owns one COM reference.
- Factory and adapter references are released exactly once in `finally` blocks.
- Optional interface QI results are released if a failing HRESULT nevertheless supplies a non-null output.
- `D3D12AdapterLease` is a reference type that owns the selected adapter reference and its DXGI loader context. `Dispose` atomically clears the pointer, releases once, then disposes the loader context. The lease is never copied as a value.
- No finalizers or `SafeHandle` shortcuts are introduced.

The native API object that created a COM interface must remain alive while that interface is being used. The lease retains the DXGI context while the selected adapter is passed to D3D12 device creation; later device work retains the D3D12 context for the logical device's lifetime.

## Error handling and cancellation

HRESULTs are checked at the native call site. Only documented end-of-enumeration and expected optional-interface/unsupported-adapter results are treated as absence. Unexpected failures are passed to `D3D12HResult.ThrowIfFailed`, preserving the HRESULT and operation string.

Cancellation is checked before native work, on each adapter enumeration iteration, before WARP discovery and before returning the completed result. Any acquired native reference is released if cancellation interrupts discovery.

## Dependency and CI audit

The Windows validation workflow restores the solution and audits the restored dependency graph. It expects exactly the two Silk.NET 2.23.0 direct packages in this backend and rejects TerraFX, Vortice, SharpDX and alternative native D3D12/DXGI bindings. The common graphics assembly and higher-level rendering project must not reference Silk.NET packages.

## Testing

The dedicated test project is `Tests/Auralis.Graphics.Direct3D12.Tests`. Managed tests cover stable LUID IDs, adapter classification, metadata mapping, provider availability and cancellation. Windows integration tests invoke native DXGI enumeration and verify non-default, unique adapter identities. This enumeration test validates only the Windows DXGI/D3D12 support-probe path; WARP presence is opportunistic and no advanced hardware feature is inferred from WARP.

Run:

```powershell
dotnet restore Auralis.slnx
dotnet build src/Auralis.Graphics/Auralis.Graphics.Direct3D12/Auralis.Graphics.Direct3D12.csproj --configuration Release
dotnet build Tests/Auralis.Graphics.Direct3D12.Tests/Auralis.Graphics.Direct3D12.Tests.csproj --configuration Release
dotnet test Tests/Auralis.Graphics.Direct3D12.Tests/Auralis.Graphics.Direct3D12.Tests.csproj --configuration Release
```

D3D12-03 adds logical device creation, native capability negotiation, health monitoring and device-lifetime tests. No D3D12-04 through D3D12-18 functionality is implemented here.

# Auralis.Graphics.Direct3D12

## Purpose and boundaries

This project implements the low-level Direct3D 12 backend for the backend-independent contracts in `Auralis.Graphics`. Native Windows, Direct3D 12, DXGI and Silk.NET types, as well as unsafe code, remain confined to this assembly. Common graphics contracts do not expose native or binding-specific types.

The backend implements GPU-facing functionality only. It does not depend on `Auralis.Rendering`; render graphs, materials, renderer scheduling, frame orchestration and scene rendering belong to that higher-level project. Backend registration is explicit. Reflection-based discovery, assembly scanning and runtime-reflection resource registries are not used.

## Exclusive native binding

The exclusive Direct3D 12 and DXGI binding is **Silk.NET 2.23.0**:

- `Silk.NET.Direct3D12` version `2.23.0`
- `Silk.NET.DXGI` version `2.23.0`

Both direct package references are confined to `Auralis.Graphics.Direct3D12.csproj`. The current implementation does not use a second Direct3D 12 or DXGI binding. Do not mix bindings or introduce a second binding to fill perceived API gaps. When a required symbol is absent in the pinned package, inspect the generated source and package contents, document the exact missing declaration, and request an architectural decision.

The complete candidate analysis and the Silk.NET 2.23.0 source/API comparison are in [NATIVE-BINDING-COMPARISON.md](NATIVE-BINDING-COMPARISON.md).

## Generated Silk.NET API surface

The current adapter and logical-device implementation uses these generated entry points:

**DXGI**
- `DXGI.CreateDXGIFactory1(Guid*, void**)`
- `IDXGIFactory1.QueryInterface(Guid*, void**)`
- `IDXGIFactory1.EnumAdapters1(uint, IDXGIAdapter1**)`
- `IDXGIFactory4.EnumWarpAdapter(Guid*, void**)`
- `IDXGIAdapter1.GetDesc1(AdapterDesc1*)`

**Direct3D 12**
- `D3D12.CreateDevice(IUnknown*, D3DFeatureLevel, Guid*, void**)`
- `D3D12.GetDebugInterface(Guid*, void**)`
- `ID3D12Device.CheckFeatureSupport(Feature, void*, uint)`
- `ID3D12Device.GetDeviceRemovedReason()`
- `ID3D12Debug.EnableDebugLayer()`
- `ID3D12Debug1.SetEnableGPUBasedValidation(Bool32)`

The generated `AdapterDesc1` provides the description, vendor/device IDs, dedicated video memory, LUID and adapter flags. The stable Auralis adapter ID derives from both 32-bit halves of the full DXGI LUID rather than the display name or enumeration index. A DXGI LUID is a system-context-local identifier and is not guaranteed to remain a permanent physical-hardware identity across Windows restarts, installations or system changes.

## Adapter discovery

`D3D12GraphicsBackendProvider` implements `IGraphicsBackendProvider`. It creates a DXGI factory, enumerates `IDXGIAdapter1` objects, queries `IDXGIFactory4` when available and discovers WARP separately where supported. `DXGI_ADAPTER_FLAG_SOFTWARE` is the only reliable classification bit in `DXGI_ADAPTER_DESC1`. `DXGI_ADAPTER_FLAG_REMOTE` is reserved and always zero; this descriptor cannot reliably identify remote adapters. Non-software adapters remain `Unknown` rather than being guessed as integrated, discrete or virtual. The backend does not guess whether an ordinary hardware adapter is integrated or discrete because `DXGI_ADAPTER_DESC1` does not provide that classification.

Each candidate is checked for D3D12 feature-level 11.0 support using the native `D3D12.CreateDevice` support-test form with a null output pointer. Adapter enumeration therefore does not create or retain hidden logical devices. Optional Factory4/WARP support has a genuine fallback to ordinary Factory1 enumeration. The null-output `D3D12.CreateDevice` support probe treats all non-negative HRESULTs including `S_FALSE` as success, and only `DXGI_ERROR_UNSUPPORTED` as an unsupported adapter. `E_INVALIDARG`, `E_NOINTERFACE` and other negative results preserve the native operation/HRESULT rather than being confused with adapter absence. This is distinct from `QueryInterface(IDXGIFactory4)`, where `E_NOINTERFACE` is the documented absence of an optional interface. Unexpected HRESULTs retain the failing operation and native code.

The provider validates explicitly requested adapter IDs by reacquiring the exact LUID. WARP identity is obtained only through the dedicated `IDXGIFactory4::EnumWarpAdapter` path; public metadata still classifies WARP as software/CPU, and ordinary software adapters are not assumed to be WARP. Default selection prefers non-software adapters. Cancellation is checked during discovery and reacquisition; each acquired COM reference has a fresh local owner and is released exactly once unless transferred to a lease.

## Logical-device creation

Device creation reacquires the selected adapter, configures requested debug facilities before the first logical device, and creates a real `ID3D12Device`. The provider retains ownership of the device and API loader context until all capability checks complete. If device creation, capability negotiation, required-feature validation or managed wrapper construction fails, partial native state is released and loader contexts are disposed. Ownership transfers to `D3D12GraphicsDevice` only after successful initialization.

## Native capability negotiation

Capabilities are obtained from native queries rather than being inferred from the backend identity. The current query path covers:

- D3D12 feature levels 11.0 through 12.2.
- Shader models are queried from 6.9 down through 6.0 and 5.1. The runtime returns the highest supported version not above the requested candidate; only `E_INVALIDARG` advances to the next candidate, while unexpected HRESULTs remain fatal and diagnostic.
- Root-signature versions are queried in the complete descending sequence 1.2, 1.1, then 1.0.
- D3D12 Options2/3/5/6/7, including resource-binding, tiled-resource, conservative-rasterization, ray-tracing, VRS and mesh-shader tiers.
- Both `MaxGPUVirtualAddressBitsPerResource` and `MaxGPUVirtualAddressBitsPerProcess`. The former applies to reserved resources and the latter to committed resources. The common `MaxBufferSizeInBytes` property cannot represent both cases and does not report an exact D3D12 maximum buffer-resource byte size. D3D12 buffer storage dynamic-offset alignment is conservatively reported as 16 bytes. Raw buffer SRV/UAV views require offsets aligned to `D3D12_RAW_UAV_SRV_BYTE_ALIGNMENT` (16). Structured/typed views can have more permissive format/stride-specific alignment; advertising 16 is a backend-selected conservative common limit, not a claim that every native buffer view inherently requires 16 bytes. The future resource implementation may use typed/structured views only when it can validate their individual alignment constraints. The backend preserves both native GPUVA widths internally and reports zero (unknown/unreported) for the common buffer-size limit. It does not derive `1 << addressBits` as an exact resource-size guarantee.
- Direct, compute and copy queue creation availability, verified by creating and immediately releasing a temporary native queue.
- Per-format usage support and multisample quality levels.

Queue feature bits are emitted only after `ID3D12Device::CreateCommandQueue` successfully creates the respective logical queue type. This does not claim a dedicated physical engine or concurrent execution. The direct-queue bit is the coarse device-level present candidate; actual surface compatibility remains a presentation-surface query. The backend does not infer queue creation from `COMMAND_QUEUE_PRIORITY`, which only reports whether a priority is supported. D3D12 does not expose separate format-support bits for CopySource and CopyDestination. The backend derives these common flags from the format's successful resource-dimension support bits (`BUFFER`, `TEXTURE1D`, `TEXTURE2D`, `TEXTURE3D`); these copy flags are derived compatibility claims, not independent native queries. They do not imply that every resource pair or copy layout is mutually compatible—actual copy commands must still validate native resource descriptions and format-family rules. Descriptor-indexing mapping is conservative: tier 2+ enables variable descriptor-count/unbounded descriptor ranges; tier 3 additionally enables partially-bound behavior because it removes the requirement to populate every descriptor covered by a table. Update-after-bind and update-unused-while-pending are not claimed by this tier mapping.

Multisample queries test only the valid power-of-two sample counts **1, 2, 4, 8, 16 and 32**. The D3D12 API constant `D3D12_MAX_MULTISAMPLE_SAMPLE_COUNT` is 32; greater counts are invalid and are never passed to `CheckFeatureSupport`. A sample count is advertised only when its native query succeeds and reports a non-zero quality-level count. A format's independently verified non-MSAA usage support is retained even when its multisample query returns no quality levels. A successful response with zero quality levels means that particular format/sample-count pair is unsupported. Because production supplies a valid mapped format, one of the six valid sample counts, a zero flags value and the exact pinned structure size, every failed HRESULT (including `E_INVALIDARG` and `DXGI_ERROR_UNSUPPORTED`) is treated as a native query failure and preserves its operation/HRESULT diagnostic.

The concrete device exposes caller-requested, queried-supported and enabled feature bits separately. The common API distinguishes the requested feature mask from the feature-set snapshot and the enabled feature set. For the D3D12 features currently represented, there is no per-device feature-enable call after native device creation; therefore `EnabledFeatures` equals the positively queried `SupportedFeatures` snapshot. This does not claim that later roadmap resource/command/pipeline operations are already implemented; those operations must still validate that their specific semantics are implemented and supported before native object creation. Required features, queue capabilities and descriptor-indexing subfeatures are validated immediately after base feature/queue discovery and before optional per-format or multisample queries. Unsupported requirements raise their corresponding common graphics exceptions, so optional format-query failures cannot mask mandatory-capability failures. API-guaranteed limits are mapped from the D3D12 contract; the GPU-VA-dependent limit uses the native queried width.

## Debug facilities

The host/application must request debug configuration before **any** D3D12 device is created in the process, including devices created by other libraries. Auralis cannot reliably detect device creation performed by unrelated components. Its process-wide lock serializes only Auralis's own debug configuration and first Auralis logical-device creation, and its `_deviceCreated` state records only devices created through this backend. The lock is not a process-wide COM/device registry.

Repeated compatible requests are idempotent. A request to newly enable the debug layer or GPU-based validation after an Auralis device has been created fails clearly; already enabled facilities are not reconfigured or disabled. Conflicting late requests fail instead of being reported as successful.

A process-wide lock serializes debug configuration and creation of the first logical device. The debug layer and GPU-based validation are initialized before device creation when requested. A missing `ID3D12Debug`/`ID3D12Debug1` interface or failed initialization HRESULT is surfaced; a partial successful debug-layer enable is retained, and later compatible requests may proceed before device creation. Debug interface references are released exactly once. If a requested debug facility is unavailable, creation fails with operation-specific HRESULT diagnostics rather than silently ignoring the request. Debug configuration cannot be changed after the first logical device has been created.

### Device-limit provenance

| Common limit | Value | Provenance |
|---|---:|---|
| `MaxBufferSizeInBytes` | 0 (unreported) | Neither per-resource nor per-process GPUVA width is an exact common maximum buffer size; no exact limit is published. |
| 1D / 2D texture dimension | 16,384 | D3D12 feature-level 11.0 guaranteed dimension. |
| 3D texture dimension | 2,048 | D3D12 feature-level 11.0 volume extent. |
| Texture array layers | 2,048 | D3D12 1D/2D array-axis guarantee. |
| Cube texture dimension | 16,384 | D3D12 feature-level 11.0 cube dimension. |
| Vertex input attributes | 32 | D3D12 input-assembler structure-element limit. |
| Vertex input bindings | 32 | D3D12 input-assembler resource-slot limit. |
| Bound descriptor sets | 64 | Derived conservative upper bound: a root descriptor table costs one DWORD and a root signature is limited to 64 DWORDs. This is not a promise that 64 tables can be combined with arbitrary other root parameters. |
| Compute workgroup invocations | 1,024 | D3D12 compute shader maximum threads per group. |
| Compute workgroup dimensions X/Y/Z | 1,024 / 1,024 / 64 | D3D12 compute shader per-axis constants. |
| Compute dispatch counts X/Y/Z | 65,535 each | D3D12 dispatch maximum groups per dimension. |
| Sampler anisotropy | 16 | D3D12 required maximum anisotropy. |
| Tessellation patch size | 32 | D3D12 input-assembler patch-control-point maximum. |
| Uniform buffer offset alignment | 256 bytes | D3D12 constant-buffer data placement alignment. |
| Storage buffer offset alignment | 16 bytes | Conservative raw SRV/UAV alignment chosen by this backend; structured/typed views may permit more permissive alignment, but their view-specific constraints must be checked separately. |
| Color attachments | 8 | D3D12 simultaneous render-target count. |
| Multi-viewport | 16 | D3D12 viewport/scissor object count; reported as a supported feature, not a per-device enable operation. |

The hardcoded entries are API/feature-level guarantees or explicitly marked derived upper bounds. Values that cannot be represented faithfully are zero (unreported), rather than guessed. D3D12 shader-model, root-signature, resource-binding, tiled-resource, ray-tracing, VRS, mesh-shader and other optional feature data are queried natively; format usage and multisample quality are queried per DXGI format.

## Device health

`D3D12GraphicsDevice` implements `IGraphicsDeviceHealth` with operational, lost and disposed states. Health polling calls `ID3D12Device.GetDeviceRemovedReason()`, records the HRESULT, and raises status-change notifications outside the lifecycle lock. The lifecycle lock protects native calls from concurrent disposal. Disposal clears the stored pointer, releases the native device exactly once, disposes its Silk.NET API loader context and is idempotent. Detection is polling-based; automatic device recovery is not implemented.

## COM ownership and lifetime

Silk.NET 2.23.0's `ComPtr<T>.Dispose()` calls `Release()` but does not clear its stored handle. Shallow value-type assignment also does not perform `AddRef()`. It is therefore not treated as an automatically safe owning wrapper.

Auralis uses explicit raw COM pointers and controlled ownership:
- Every acquired factory, adapter, debug interface and logical-device reference has one defined release path.
- Failed native calls that leave a non-null output pointer still release that pointer.
- The adapter lease is a reference type that owns one adapter reference and retains the DXGI loader context until release. Its device-creation operation holds the lease gate for the native call; disposal clears ownership only after that call exits, so no raw adapter pointer escapes the lease.
- The provider owns partial device initialization and transfers the device pointer and D3D12 loader context only after successful construction.
- Health queries and disposal synchronize so a native call cannot race pointer release.
- No finalizers or `SafeHandle` shortcuts are introduced.

Native objects referenced by submitted GPU work must ultimately be retained until the relevant queue completion point. Queue submission, deferred destruction and the associated lifetime guarantees are part of the later synchronization/resource roadmap.

The common polygon-mode contract distinguishes `Fill`, `Line`, and `Point`, while `GraphicsFeature.FillModeNonSolid` is a single capability bit. D3D12 exposes solid and wireframe modes but no point-polygon fill mode. Because the common bit does not distinguish line-only support from full non-solid support, this backend does not advertise `FillModeNonSolid`; a future backend pipeline implementation must validate the exact polygon mode and reject unsupported point mode rather than overstate capability.

DXR triangle acceleration-structure vertex support follows `D3D12_RAYTRACING_GEOMETRY_TRIANGLES_DESC`. Tier 1.0 supports R32G32_FLOAT, R32G32B32_FLOAT, R16G16_FLOAT, R16G16B16A16_FLOAT, R16G16_SNORM and R16G16B16A16_SNORM. Tier 1.1 adds R16G16B16A16_UNORM, R16G16_UNORM, R10G10B10A2_UNORM, R8G8B8A8_UNORM, R8G8_UNORM, R8G8B8A8_SNORM and R8G8_SNORM. This allow-list is independent of the input-assembler vertex-buffer capability bit; DXR support is not additionally gated on `FormatSupport1.IAVertexBuffer`. An allowed DXR format remains reportable even if the generic format-support query returns E_INVALIDARG or reports no other use bits. The common format-support result reports DXR geometry support separately from ordinary IA vertex-buffer use.


### GPU virtual-address contract proposal

The native values have different scopes and must not be collapsed into one common limit:

- `MaxGPUVirtualAddressBitsPerResource` describes the address-width limit for an individual resource. It is the relevant native value for reserved resources.
- `MaxGPUVirtualAddressBitsPerProcess` describes the process-wide GPU virtual-address space. It is the relevant native value for committed resources and aggregate address-space use.

The current common `MaxBufferSizeInBytes` cannot express both constraints or the exact resource-size rules. The backend preserves both native values internally and always reports zero (unknown/unreported) for the common buffer-size field until an exact common guarantee can be established. It never derives `1 << addressBits` as a maximum resource size. This avoids conflating the address space with maximum resource byte size and avoids overstating committed or reserved resource limits.

A separate additive common-contract improvement should be considered in a dedicated API proposal, for example:

- `MaxGpuVirtualAddressBitsPerResource`
- `MaxGpuVirtualAddressBitsPerProcess`

The values should be documented as address-width constraints, not as guaranteed allocatable byte counts. A bit width of `n` describes an addressable range of `2^n` bytes before other resource, heap, alignment, residency, and allocation constraints are applied. Reserved-resource sizing must respect the per-resource width; committed-resource and aggregate address-space planning must also respect the per-process width. This proposal is documentation only: neither the common contract nor its implementation is changed in these PRs.

## Shader and rendering boundaries

The backend accepts compiled DXIL artifacts and rejects incompatible shader formats. It does not integrate a shader compiler or DXC. It does not implement render graphs, materials, renderer scheduling, scene rendering or reflection-based discovery.

## Dependency and CI audit

The Windows workflow restores the solution and checks the backend's direct references, all restored dependency graphs, and source/project files. It requires the two direct Silk.NET 2.23.0 packages only in the Direct3D 12 backend project and rejects other native D3D12/DXGI binding dependencies. The build/test gates cover the backend project, dedicated backend test project and common graphics test project. A full-solution Release build/test diagnostic also runs separately so unrelated repository-wide blockers remain visible.

## Testing

The dedicated test project is `Tests/Auralis.Graphics.Direct3D12.Tests`. Managed tests cover stable LUID IDs, adapter classification, capability mapping, format mapping, query HRESULT policy and runtime status. Windows integration tests exercise adapter enumeration, actual logical-device creation, capability negotiation, health and deterministic disposal, and required-unsupported-feature handling. The test project uses xUnit v3 so native prerequisites can be skipped during test execution rather than performing native work during discovery. Attribute constructors perform only an operating-system check. Managed tests cover stable LUID IDs, adapter classification, capability mapping, format mapping, query HRESULT policy and runtime status. Windows integration tests evaluate runtime/adapter prerequisites at execution time; unexpected native failures fail the test. WARP coverage obtains the adapter directly from `EnumWarpAdapter`, while non-software adapter device creation requires a non-software adapter. DXGI classification remains Unknown unless the documented software flag is set, so this test does not claim physical-GPU validation. Skips are reported separately from executed native coverage.

## Remaining roadmap

D3D12-04 through D3D12-18 remain separate tasks. They include queues/command lists, fences and synchronization, core resources and GPU memory, resource barriers/state tracking, descriptors and binding, pipelines/commands, presentation, expanded diagnostics, ray-tracing resources, tiled-resource residency, variable-rate shading, device groups and final integration/hardware validation. No such later roadmap implementation is included in these PRs.

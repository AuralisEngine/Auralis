using System.Runtime.Versioning;
using Auralis.Graphics.Abstractions;
using Auralis.Graphics.Devices;
using Auralis.Graphics.Direct3D12.Interop;
using Silk.NET.Core.Native;
using Silk.NET.Direct3D12;
using Silk.NET.DXGI;
using D3D12Api = Silk.NET.Direct3D12.D3D12;
using DXGIApi = Silk.NET.DXGI.DXGI;

namespace Auralis.Graphics.Direct3D12.Devices;

/// <summary>DXGI adapter enumeration and selected-adapter reacquisition for the D3D12 provider.</summary>
[SupportedOSPlatform("windows10.0.10240")]
internal static unsafe class D3D12AdapterEnumerator
{
    private const int DxgiErrorNotFound = unchecked((int)0x887A0002);
    private const int DxgiErrorUnsupported = unchecked((int)0x887A0004);
    private const int ENoInterface = unchecked((int)0x80004002);
    private const int EInvalidArg = unchecked((int)0x80070057);

    /// <summary>
    /// Enumerates adapters that pass a D3D12 feature-level 11.0 support probe.
    /// The null device output is intentional: it probes support without creating a logical device.
    /// </summary>
    public static ReadOnlyMemory<GraphicsAdapterInfo> Enumerate(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Silk.NET 2.23.0 exposes the windowless Win32 DXGI loader through this obsolete overload.
        // Auralis has no presentation window at adapter-enumeration time, so use the explicit Win32 provider.
#pragma warning disable CS0618
        using DXGIApi dxgi = DXGIApi.GetApi(DXSwapchainProvider.Win32);
#pragma warning restore CS0618
        using D3D12Api d3d12 = D3D12Api.GetApi();

        IDXGIFactory1* factory = null;
        IDXGIFactory4* factory4 = null;

        try
        {
            factory = CreateFactory(dxgi);
            factory4 = TryGetFactory4(factory);

            List<GraphicsAdapterInfo> adapters = new(capacity: 4);
            uint adapterIndex = 0;

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                IDXGIAdapter1* adapter = null;
                int result = factory->EnumAdapters1(adapterIndex, &adapter);
                if (result == DxgiErrorNotFound)
                {
                    Release(adapter);
                    break;
                }

                if (result < 0)
                {
                    Release(adapter);
                    D3D12HResult.ThrowIfFailed(result, $"IDXGIFactory1::EnumAdapters1({adapterIndex})");
                }

                if (adapter == null)
                    throw new GraphicsException(
                        $"IDXGIFactory1::EnumAdapters1({adapterIndex}) succeeded without an adapter.");

                try
                {
                    if (TryCreateAdapterInfo(d3d12, adapter, $"DXGI adapter {adapterIndex}", out GraphicsAdapterInfo info))
                        AddUnique(adapters, info);
                }
                finally
                {
                    Release(adapter);
                }

                if (adapterIndex == uint.MaxValue)
                    throw new GraphicsException("DXGI adapter enumeration exceeded the supported adapter-index range.");

                adapterIndex++;
            }

            // WARP is queried separately because it is not guaranteed to appear in EnumAdapters1.
            // IDXGIFactory4 is optional; lack of that interface must not prevent hardware enumeration.
            if (factory4 != null)
            {
                cancellationToken.ThrowIfCancellationRequested();

                Guid adapterIid = IDXGIAdapter1.Guid;
                void* warpOutput = null;
                int warpResult = factory4->EnumWarpAdapter(&adapterIid, &warpOutput);

                if (warpResult >= 0)
                {
                    IDXGIAdapter1* warpAdapter = (IDXGIAdapter1*)warpOutput;
                    if (warpAdapter == null)
                        throw new GraphicsException(
                            "IDXGIFactory4::EnumWarpAdapter succeeded without returning IDXGIAdapter1.");

                    try
                    {
                        if (TryCreateAdapterInfo(d3d12, warpAdapter, "DXGI WARP adapter", out GraphicsAdapterInfo warpInfo))
                            AddUnique(adapters, warpInfo);
                    }
                    finally
                    {
                        Release(warpAdapter);
                    }
                }
                else
                {
                    Release((IDXGIAdapter1*)warpOutput);
                    if (!IsOptionalInterfaceUnavailable(warpResult))
                        D3D12HResult.ThrowIfFailed(warpResult, "IDXGIFactory4::EnumWarpAdapter");
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            return adapters.Count == 0 ? ReadOnlyMemory<GraphicsAdapterInfo>.Empty : adapters.ToArray();
        }
        finally
        {
            Release(factory4);
            Release(factory);
        }
    }

    /// <summary>Queries the adapter returned specifically by IDXGIFactory4::EnumWarpAdapter.</summary>
    internal static bool TryEnumerateWarpAdapter(out GraphicsAdapterInfo adapter, CancellationToken cancellationToken)
    {
        adapter = default;
        cancellationToken.ThrowIfCancellationRequested();
#pragma warning disable CS0618
        DXGIApi? dxgi = DXGIApi.GetApi(DXSwapchainProvider.Win32);
#pragma warning restore CS0618
        D3D12Api? d3d12 = null;
        IDXGIFactory1* factory = null;
        IDXGIFactory4* factory4 = null;
        IDXGIAdapter1* warpAdapter = null;
        try
        {
            d3d12 = D3D12Api.GetApi();
            factory = CreateFactory(dxgi);
            factory4 = TryGetFactory4(factory);
            if (factory4 == null)
                return false;
            Guid iid = IDXGIAdapter1.Guid;
            void* output = null;
            int result = factory4->EnumWarpAdapter(&iid, &output);
            warpAdapter = (IDXGIAdapter1*)output;
            if (result < 0)
            {
                if (IsOptionalInterfaceUnavailable(result))
                    return false;
                D3D12HResult.ThrowIfFailed(result, "IDXGIFactory4::EnumWarpAdapter");
            }
            if (warpAdapter == null)
                throw new GraphicsException("IDXGIFactory4::EnumWarpAdapter succeeded without returning IDXGIAdapter1.");
            if (!TryCreateAdapterInfo(d3d12, warpAdapter, "DXGI WARP adapter", out adapter))
                return false;
            cancellationToken.ThrowIfCancellationRequested();
            return true;
        }
        finally
        {
            Release(warpAdapter);
            Release(factory4);
            Release(factory);
            d3d12?.Dispose();
            dxgi?.Dispose();
        }
    }

    /// <summary>Reacquires a previously enumerated adapter by its stable DXGI LUID.</summary>
    public static D3D12AdapterLease AcquireAdapter(
        GraphicsAdapterId adapterId,
        D3D12Api d3d12,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(d3d12);
        cancellationToken.ThrowIfCancellationRequested();
#pragma warning disable CS0618
        DXGIApi? dxgi = DXGIApi.GetApi(DXSwapchainProvider.Win32);
#pragma warning restore CS0618
        IDXGIFactory1* factory = null;
        IDXGIFactory4* factory4 = null;
        try
        {
            factory = CreateFactory(dxgi);
            factory4 = TryGetFactory4(factory);
            uint adapterIndex = 0;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                IDXGIAdapter1* candidate = null;
                int result = factory->EnumAdapters1(adapterIndex, &candidate);
                using D3D12ComReference candidateReference = new((nint)candidate);
                if (result == DxgiErrorNotFound)
                    break;
                if (result < 0)
                    D3D12HResult.ThrowIfFailed(result, $"IDXGIFactory1::EnumAdapters1({adapterIndex})");
                if (candidateReference.Pointer == 0)
                    throw new GraphicsException($"IDXGIFactory1::EnumAdapters1({adapterIndex}) succeeded without an adapter.");

                IDXGIAdapter1* acquiredAdapter = (IDXGIAdapter1*)candidateReference.Pointer;
                if (MatchesAdapter(acquiredAdapter, adapterId))
                {
                    EnsureD3D12Support(d3d12, acquiredAdapter, $"DXGI adapter {adapterIndex}");
                    D3D12AdapterLease lease = new(dxgi, (IDXGIAdapter1*)candidateReference.Detach());
                    dxgi = null;
                    return lease;
                }
                if (adapterIndex == uint.MaxValue)
                    throw new GraphicsException("DXGI adapter enumeration exceeded the supported adapter-index range.");
                adapterIndex++;
            }
            if (factory4 != null)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Guid iid = IDXGIAdapter1.Guid;
                void* warpOutput = null;
                int result = factory4->EnumWarpAdapter(&iid, &warpOutput);
                using D3D12ComReference warpReference = new((nint)warpOutput);
                if (result < 0)
                {
                    if (!IsOptionalInterfaceUnavailable(result))
                        D3D12HResult.ThrowIfFailed(result, "IDXGIFactory4::EnumWarpAdapter");
                }
                else
                {
                    if (warpReference.Pointer == 0)
                        throw new GraphicsException("IDXGIFactory4::EnumWarpAdapter succeeded without returning IDXGIAdapter1.");
                    IDXGIAdapter1* warpAdapter = (IDXGIAdapter1*)warpReference.Pointer;
                    if (MatchesAdapter(warpAdapter, adapterId))
                    {
                        EnsureD3D12Support(d3d12, warpAdapter, "DXGI WARP adapter");
                        D3D12AdapterLease lease = new(dxgi, (IDXGIAdapter1*)warpReference.Detach());
                        dxgi = null;
                        return lease;
                    }
                }
            }
            throw new GraphicsBackendUnavailableException(
                GraphicsBackend.Direct3D12,
                $"The requested adapter ID 0x{adapterId.Low:X16} is no longer present in the current DXGI enumeration.");
        }
        finally
        {
            Release(factory4);
            Release(factory);
            dxgi?.Dispose();
        }
    }

    private static IDXGIFactory1* CreateFactory(DXGIApi dxgi)
    {
        Guid iid = IDXGIFactory1.Guid;
        IDXGIFactory1* factory = null;
        int result = dxgi.CreateDXGIFactory1(&iid, (void**)&factory);
        if (result < 0)
        {
            Release(factory);
            D3D12HResult.ThrowIfFailed(result, "CreateDXGIFactory1");
        }

        if (factory == null)
            throw new GraphicsException("CreateDXGIFactory1 succeeded without returning IDXGIFactory1.");

        return factory;
    }

    private static IDXGIFactory4* TryGetFactory4(IDXGIFactory1* factory)
    {
        Guid iid = IDXGIFactory4.Guid;
        void* output = null;
        int result = factory->QueryInterface(&iid, &output);

        if (result == ENoInterface)
        {
            Release((IDXGIFactory4*)output);
            return null;
        }

        if (result < 0)
        {
            Release((IDXGIFactory4*)output);
            D3D12HResult.ThrowIfFailed(result, "IDXGIFactory1::QueryInterface(IDXGIFactory4)");
        }

        IDXGIFactory4* factory4 = (IDXGIFactory4*)output;
        if (factory4 == null)
            throw new GraphicsException(
                "IDXGIFactory1::QueryInterface(IDXGIFactory4) succeeded without returning IDXGIFactory4.");

        return factory4;
    }

    private static bool TryCreateAdapterInfo(
        D3D12Api d3d12,
        IDXGIAdapter1* adapter,
        string operation,
        out GraphicsAdapterInfo info)
    {
        info = default;
        if (!IsD3D12Supported(d3d12, adapter, operation))
            return false;

        AdapterDesc1 description = default;
        int result = adapter->GetDesc1(&description);
        D3D12HResult.ThrowIfFailed(result, $"IDXGIAdapter1::GetDesc1 for {operation}");

        D3D12AdapterDescriptor descriptor = D3D12AdapterInfoMapper.FromNative(description);
        info = D3D12AdapterInfoMapper.Create(descriptor);
        return true;
    }

    private static bool MatchesAdapter(IDXGIAdapter1* adapter, GraphicsAdapterId expectedId)
    {
        AdapterDesc1 description = default;
        int result = adapter->GetDesc1(&description);
        D3D12HResult.ThrowIfFailed(result, "IDXGIAdapter1::GetDesc1 while reacquiring selected adapter");
        D3D12AdapterDescriptor descriptor = D3D12AdapterInfoMapper.FromNative(description);
        return D3D12AdapterInfoMapper.CreateAdapterId(
            descriptor.LuidLowPart,
            descriptor.LuidHighPart) == expectedId;
    }

    private static void EnsureD3D12Support(D3D12Api d3d12, IDXGIAdapter1* adapter, string operation)
    {
        if (!IsD3D12Supported(d3d12, adapter, operation))
        {
            throw new GraphicsBackendUnavailableException(
                GraphicsBackend.Direct3D12,
                $"{operation} no longer supports Direct3D 12 feature level 11.0.");
        }
    }

    private static bool IsD3D12Supported(D3D12Api d3d12, IDXGIAdapter1* adapter, string operation)
    {
        // A null output pointer is the documented support-probe form. It does not create a device.
        Guid deviceIid = ID3D12Device.Guid;
        int result = d3d12.CreateDevice(
            (IUnknown*)adapter,
            D3DFeatureLevel.Level110,
            &deviceIid,
            null);

        if (result >= 0)
            return true;

        // Only expected unsupported-adapter/feature results are filtered here. Unexpected runtime
        // or driver failures retain their HRESULT and operation context.
        if (result == EInvalidArg || result == DxgiErrorUnsupported || result == ENoInterface)
            return false;

        D3D12HResult.ThrowIfFailed(result, $"D3D12CreateDevice support probe for {operation}");
        return false;
    }

    private static bool IsOptionalInterfaceUnavailable(int result) =>
        result == DxgiErrorUnsupported ||
        result == DxgiErrorNotFound ||
        result == ENoInterface;

    private static void AddUnique(List<GraphicsAdapterInfo> adapters, in GraphicsAdapterInfo candidate)
    {
        for (int i = 0; i < adapters.Count; i++)
        {
            if (adapters[i].Id == candidate.Id)
                return;
        }

        adapters.Add(candidate);
    }

    private static void Release<T>(T* value) where T : unmanaged
    {
        if (value != null)
            ((IUnknown*)(void*)value)->Release();
    }
}

/// <summary>
/// Owns one acquired IDXGIAdapter1 reference and the DXGI loader context that keeps its vtable valid.
/// This is intentionally a reference type: copying an owning COM pointer value would duplicate ownership.
/// </summary>
internal sealed unsafe class D3D12AdapterLease : IDisposable
{
    private readonly object _gate = new();
    private readonly Action<nint>? _releaseAdapterOverride;
    private readonly Action? _disposeDxgiOverride;
    private DXGIApi? _dxgi;
    private IDXGIAdapter1* _adapter;

    [SupportedOSPlatform("windows10.0.10240")]
    internal D3D12AdapterLease(DXGIApi dxgi, IDXGIAdapter1* adapter)
    {
        ArgumentNullException.ThrowIfNull(dxgi);
        if (adapter == null)
            throw new ArgumentNullException(nameof(adapter));
        _dxgi = dxgi;
        _adapter = adapter;
    }

    /// <summary>Test seam for deterministic adapter-reference and loader lifetime assertions.</summary>
    internal D3D12AdapterLease(nint adapter, Action<nint> releaseAdapter, Action disposeDxgi)
    {
        if (adapter == 0)
            throw new ArgumentOutOfRangeException(nameof(adapter));
        ArgumentNullException.ThrowIfNull(releaseAdapter);
        ArgumentNullException.ThrowIfNull(disposeDxgi);
        _adapter = (IDXGIAdapter1*)adapter;
        _releaseAdapterOverride = releaseAdapter;
        _disposeDxgiOverride = disposeDxgi;
    }

    /// <summary>
    /// Performs device creation while holding the lease gate, so disposal cannot release the adapter
    /// between checking the pointer and the native call that consumes it.
    /// </summary>
    [SupportedOSPlatform("windows10.0.10240")]
    internal ID3D12Device* CreateDevice(D3D12Api d3d12, GraphicsDebugOptions options)
    {
        ArgumentNullException.ThrowIfNull(d3d12);
        lock (_gate)
        {
            if (_adapter == null)
                throw new ObjectDisposedException(nameof(D3D12AdapterLease));

            return D3D12DebugLayer.CreateDevice(d3d12, (IUnknown*)_adapter, options);
        }
    }

    public void Dispose()
    {
        IDXGIAdapter1* adapter;
        DXGIApi? dxgi;
        lock (_gate)
        {
            adapter = _adapter;
            _adapter = null;
            dxgi = _dxgi;
            _dxgi = null;
        }

        if (adapter == null && dxgi == null)
            return;

        try
        {
            if (adapter != null)
            {
                if (_releaseAdapterOverride is not null)
                    _releaseAdapterOverride((nint)adapter);
                else
                    ((IUnknown*)adapter)->Release();
            }
        }
        finally
        {
            if (dxgi is not null)
                dxgi.Dispose();
            else
                _disposeDxgiOverride?.Invoke();
        }
    }
}

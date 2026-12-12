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

    public static ReadOnlyMemory<GraphicsAdapterInfo> Enumerate(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using D3D12AdapterEnumerationOperations operations = CreateOperations();
        return D3D12AdapterEnumerationFlow.Enumerate(operations, cancellationToken);
    }

    internal static bool TryEnumerateWarpAdapter(out GraphicsAdapterInfo adapter, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using D3D12AdapterEnumerationOperations operations = CreateOperations();
        return D3D12AdapterEnumerationFlow.TryEnumerateWarpAdapter(operations, out adapter, cancellationToken);
    }

    public static D3D12AdapterLease AcquireAdapter(
        GraphicsAdapterId adapterId,
        D3D12Api d3d12,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(d3d12);
        cancellationToken.ThrowIfCancellationRequested();
        using D3D12AdapterEnumerationOperations operations = CreateOperations(d3d12);
        return D3D12AdapterEnumerationFlow.AcquireAdapter(operations, adapterId, cancellationToken);
    }

    private static D3D12AdapterEnumerationOperations CreateOperations(D3D12Api? existingD3D12 = null)
    {
#pragma warning disable CS0618
        DXGIApi? dxgi = DXGIApi.GetApi(DXSwapchainProvider.Win32);
#pragma warning restore CS0618
        D3D12Api? ownedD3D12 = null;
        D3D12Api? d3d12 = existingD3D12;
        IDXGIFactory1* factory = null;
        IDXGIFactory4* factory4 = null;

        try
        {
            if (d3d12 is null)
            {
                ownedD3D12 = D3D12Api.GetApi();
                d3d12 = ownedD3D12;
            }

            factory = CreateFactory(dxgi);
            factory4 = TryGetFactory4(factory);

            nint factoryHandle = (nint)factory;
            nint factory4Handle = (nint)factory4;
            Func<uint, (int Result, nint Adapter)> enumerateHardware = index =>
            {
                IDXGIAdapter1* output = null;
                int result = ((IDXGIFactory1*)factoryHandle)->EnumAdapters1(index, &output);
                return (result, (nint)output);
            };

            Func<(int Result, nint Adapter)> enumerateWarp = () =>
            {
                if (factory4Handle == 0)
                    return (DxgiErrorNotFound, 0);
                Guid iid = IDXGIAdapter1.Guid;
                void* output = null;
                int result = ((IDXGIFactory4*)factory4Handle)->EnumWarpAdapter(&iid, &output);
                return (result, (nint)output);
            };

            bool IsSupported(nint adapter, string operation) =>
                IsD3D12Supported(d3d12!, (IDXGIAdapter1*)adapter, operation);

            D3D12AdapterDescriptor GetDescription(nint adapter, string operation)
            {
                AdapterDesc1 description = default;
                int result = ((IDXGIAdapter1*)adapter)->GetDesc1(&description);
                D3D12HResult.ThrowIfFailed(result, $"IDXGIAdapter1::GetDesc1 for {operation}");
                return D3D12AdapterInfoMapper.FromNative(description);
            }

            D3D12AdapterLease TransferToLease(nint adapter)
            {
                DXGIApi loader = dxgi ?? throw new ObjectDisposedException(nameof(D3D12AdapterEnumerator));
                D3D12AdapterLease lease = new(loader, (IDXGIAdapter1*)adapter);
                dxgi = null;
                return lease;
            }

            void DisposeNativeState()
            {
                Release((IDXGIFactory4*)factory4Handle);
                factory4Handle = 0;
                Release((IDXGIFactory1*)factoryHandle);
                factoryHandle = 0;
                ownedD3D12?.Dispose();
                dxgi?.Dispose();
                dxgi = null;
            }

            D3D12AdapterEnumerationOperations operations = new(
                factory4 is not null,
                enumerateHardware,
                enumerateWarp,
                IsSupported,
                GetDescription,
                TransferToLease,
                static pointer =>
                {
                    if (pointer != 0)
                        ((IUnknown*)pointer)->Release();
                },
                DisposeNativeState);
            factory = null;
            factory4 = null;
            return operations;
        }
        catch
        {
            Release(factory4);
            Release(factory);
            ownedD3D12?.Dispose();
            dxgi?.Dispose();
            throw;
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
            throw new GraphicsException("IDXGIFactory1::QueryInterface(IDXGIFactory4) succeeded without returning IDXGIFactory4.");
        return factory4;
    }

    private static bool IsD3D12Supported(D3D12Api d3d12, IDXGIAdapter1* adapter, string operation)
    {
        Guid deviceIid = ID3D12Device.Guid;
        int result = d3d12.CreateDevice((IUnknown*)adapter, D3DFeatureLevel.Level110, &deviceIid, null);
        if (result >= 0)
            return true;
        if (result == EInvalidArg || result == DxgiErrorUnsupported || result == ENoInterface)
            return false;
        D3D12HResult.ThrowIfFailed(result, $"D3D12CreateDevice support probe for {operation}");
        return false;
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
        nint device = ExecuteWithAdapter(
            adapter => (nint)D3D12DebugLayer.CreateDevice(d3d12, (IUnknown*)adapter, options));
        return (ID3D12Device*)device;
    }

    /// <summary>
    /// Runs an adapter-pointer operation while holding the same gate used by Dispose. This seam
    /// allows concurrency tests to exercise the exact lease synchronization used by native creation.
    /// </summary>
    internal T ExecuteWithAdapter<T>(Func<nint, T> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        lock (_gate)
        {
            if (_adapter == null)
                throw new ObjectDisposedException(nameof(D3D12AdapterLease));

            return operation((nint)_adapter);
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

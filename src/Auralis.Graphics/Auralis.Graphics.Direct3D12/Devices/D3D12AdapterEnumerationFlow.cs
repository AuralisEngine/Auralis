using Auralis.Graphics.Direct3D12.Interop;
using Auralis.Graphics.Abstractions;

namespace Auralis.Graphics.Direct3D12.Devices;

/// <summary>
/// Shared adapter enumeration and reacquisition control flow. Production DXGI calls and deterministic
/// fake calls both execute these exact ownership and HRESULT decisions.
/// </summary>
internal static class D3D12AdapterEnumerationFlow
{
    private const int DxgiErrorNotFound = unchecked((int)0x887A0002);
    private const int DxgiErrorUnsupported = unchecked((int)0x887A0004);

    internal static ReadOnlyMemory<GraphicsAdapterInfo> Enumerate(
        D3D12AdapterEnumerationOperations operations,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operations);
        List<GraphicsAdapterInfo> adapters = new(capacity: 4);
        uint index = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (int result, nint pointer) = operations.EnumerateHardware(index);
            using D3D12ComReference output = new(pointer, operations.ReleaseReference);
            cancellationToken.ThrowIfCancellationRequested();

            if (result == DxgiErrorNotFound)
                break;
            if (result < 0)
                D3D12HResult.ThrowIfFailed(result, $"IDXGIFactory1::EnumAdapters1({index})");
            if (output.Pointer == 0)
                throw new GraphicsException(
                    $"IDXGIFactory1::EnumAdapters1({index}) succeeded without an adapter.");

            string operation = $"DXGI adapter {index}";
            if (operations.IsD3D12Supported(output.Pointer, operation))
            {
                D3D12AdapterDescriptor descriptor = operations.GetDescription(output.Pointer, operation);
                AddUnique(adapters, D3D12AdapterInfoMapper.Create(descriptor));
            }

            if (index == uint.MaxValue)
                throw new GraphicsException("DXGI adapter enumeration exceeded the supported adapter-index range.");
            index++;
        }

        if (operations.HasWarpAdapter)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (int result, nint pointer) = operations.EnumerateWarp();
            using D3D12ComReference output = new(pointer, operations.ReleaseReference);
            cancellationToken.ThrowIfCancellationRequested();

            if (result < 0)
            {
                if (!IsOptionalWarpAdapterUnavailable(result))
                    D3D12HResult.ThrowIfFailed(result, "IDXGIFactory4::EnumWarpAdapter");
            }
            else
            {
                if (output.Pointer == 0)
                    throw new GraphicsException(
                        "IDXGIFactory4::EnumWarpAdapter succeeded without returning IDXGIAdapter1.");

                const string operation = "DXGI WARP adapter";
                if (operations.IsD3D12Supported(output.Pointer, operation))
                {
                    D3D12AdapterDescriptor descriptor = operations.GetDescription(output.Pointer, operation);
                    AddUnique(adapters, D3D12AdapterInfoMapper.Create(descriptor));
                }
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return adapters.Count == 0 ? ReadOnlyMemory<GraphicsAdapterInfo>.Empty : adapters.ToArray();
    }

    internal static bool TryEnumerateWarpAdapter(
        D3D12AdapterEnumerationOperations operations,
        out GraphicsAdapterInfo adapter,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operations);
        adapter = default;
        cancellationToken.ThrowIfCancellationRequested();
        if (!operations.HasWarpAdapter)
            return false;

        (int result, nint pointer) = operations.EnumerateWarp();
        using D3D12ComReference output = new(pointer, operations.ReleaseReference);
        cancellationToken.ThrowIfCancellationRequested();

        if (result < 0)
        {
            if (IsOptionalWarpAdapterUnavailable(result))
                return false;
            D3D12HResult.ThrowIfFailed(result, "IDXGIFactory4::EnumWarpAdapter");
        }
        if (output.Pointer == 0)
            throw new GraphicsException(
                "IDXGIFactory4::EnumWarpAdapter succeeded without returning IDXGIAdapter1.");
        if (!operations.IsD3D12Supported(output.Pointer, "DXGI WARP adapter"))
            return false;

        D3D12AdapterDescriptor descriptor = operations.GetDescription(output.Pointer, "DXGI WARP adapter");
        adapter = D3D12AdapterInfoMapper.Create(descriptor);
        cancellationToken.ThrowIfCancellationRequested();
        return true;
    }

    internal static D3D12AdapterLease AcquireAdapter(
        D3D12AdapterEnumerationOperations operations,
        GraphicsAdapterId adapterId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operations);
        cancellationToken.ThrowIfCancellationRequested();
        uint index = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (int result, nint pointer) = operations.EnumerateHardware(index);
            using D3D12ComReference candidate = new(pointer, operations.ReleaseReference);
            cancellationToken.ThrowIfCancellationRequested();

            if (result == DxgiErrorNotFound)
                break;
            if (result < 0)
                D3D12HResult.ThrowIfFailed(result, $"IDXGIFactory1::EnumAdapters1({index})");
            if (candidate.Pointer == 0)
                throw new GraphicsException(
                    $"IDXGIFactory1::EnumAdapters1({index}) succeeded without an adapter.");

            string operation = $"DXGI adapter {index}";
            D3D12AdapterDescriptor descriptor = operations.GetDescription(candidate.Pointer, operation);
            if (D3D12AdapterInfoMapper.CreateAdapterId(
                    descriptor.LuidLowPart, descriptor.LuidHighPart) == adapterId)
            {
                EnsureSupported(operations, candidate.Pointer, operation);
                D3D12AdapterLease lease = operations.CreateLease(candidate.Pointer);
                candidate.Detach();
                return lease;
            }

            if (index == uint.MaxValue)
                throw new GraphicsException("DXGI adapter enumeration exceeded the supported adapter-index range.");
            index++;
        }

        if (operations.HasWarpAdapter)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (int result, nint pointer) = operations.EnumerateWarp();
            using D3D12ComReference candidate = new(pointer, operations.ReleaseReference);
            cancellationToken.ThrowIfCancellationRequested();

            if (result < 0)
            {
                if (!IsOptionalWarpAdapterUnavailable(result))
                    D3D12HResult.ThrowIfFailed(result, "IDXGIFactory4::EnumWarpAdapter");
            }
            else
            {
                if (candidate.Pointer == 0)
                    throw new GraphicsException(
                        "IDXGIFactory4::EnumWarpAdapter succeeded without returning IDXGIAdapter1.");

                const string operation = "DXGI WARP adapter";
                D3D12AdapterDescriptor descriptor = operations.GetDescription(candidate.Pointer, operation);
                if (D3D12AdapterInfoMapper.CreateAdapterId(
                        descriptor.LuidLowPart, descriptor.LuidHighPart) == adapterId)
                {
                    EnsureSupported(operations, candidate.Pointer, operation);
                    D3D12AdapterLease lease = operations.CreateLease(candidate.Pointer);
                    candidate.Detach();
                    return lease;
                }
            }
        }

        throw new GraphicsBackendUnavailableException(
            GraphicsBackend.Direct3D12,
            $"The requested adapter ID 0x{adapterId.Low:X16} is no longer present in the current DXGI enumeration.");
    }

    private static void EnsureSupported(
        D3D12AdapterEnumerationOperations operations,
        nint adapter,
        string operation)
    {
        if (!operations.IsD3D12Supported(adapter, operation))
            throw new GraphicsBackendUnavailableException(
                GraphicsBackend.Direct3D12,
                $"{operation} no longer supports Direct3D 12 feature level 11.0.");
    }

    // EnumWarpAdapter is already being called on an acquired IDXGIFactory4. E_NOINTERFACE
    // is meaningful for QueryInterface, not for this method with the valid IDXGIAdapter1 IID.
    private static bool IsOptionalWarpAdapterUnavailable(int result) =>
        result == DxgiErrorUnsupported || result == DxgiErrorNotFound;

    private static void AddUnique(List<GraphicsAdapterInfo> adapters, in GraphicsAdapterInfo candidate)
    {
        for (int i = 0; i < adapters.Count; i++)
            if (adapters[i].Id == candidate.Id)
                return;
        adapters.Add(candidate);
    }
}

using Auralis.Graphics.Abstractions;

namespace Auralis.Graphics.Direct3D12.Devices;

/// <summary>
/// Injectable boundary for adapter-enumeration native calls. The control-flow implementation owns
/// every non-null output immediately and uses ReleaseReference for every rejection/failure path.
/// </summary>
internal sealed class D3D12AdapterEnumerationOperations : IDisposable
{
    private Action? _dispose;

    internal D3D12AdapterEnumerationOperations(
        bool hasWarpAdapter,
        Func<uint, (int Result, nint Adapter)> enumerateHardware,
        Func<(int Result, nint Adapter)> enumerateWarp,
        Func<nint, string, bool> isD3D12Supported,
        Func<nint, string, D3D12AdapterDescriptor> getDescription,
        Func<nint, D3D12AdapterLease> createLease,
        Action<nint> releaseReference,
        Action dispose)
    {
        HasWarpAdapter = hasWarpAdapter;
        EnumerateHardware = enumerateHardware ?? throw new ArgumentNullException(nameof(enumerateHardware));
        EnumerateWarp = enumerateWarp ?? throw new ArgumentNullException(nameof(enumerateWarp));
        IsD3D12Supported = isD3D12Supported ?? throw new ArgumentNullException(nameof(isD3D12Supported));
        GetDescription = getDescription ?? throw new ArgumentNullException(nameof(getDescription));
        CreateLease = createLease ?? throw new ArgumentNullException(nameof(createLease));
        ReleaseReference = releaseReference ?? throw new ArgumentNullException(nameof(releaseReference));
        _dispose = dispose ?? throw new ArgumentNullException(nameof(dispose));
    }

    internal bool HasWarpAdapter { get; }
    internal Func<uint, (int Result, nint Adapter)> EnumerateHardware { get; }
    internal Func<(int Result, nint Adapter)> EnumerateWarp { get; }
    internal Func<nint, string, bool> IsD3D12Supported { get; }
    internal Func<nint, string, D3D12AdapterDescriptor> GetDescription { get; }
    internal Func<nint, D3D12AdapterLease> CreateLease { get; }
    internal Action<nint> ReleaseReference { get; }

    public void Dispose() => Interlocked.Exchange(ref _dispose, null)?.Invoke();
}

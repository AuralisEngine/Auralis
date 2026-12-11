using Auralis.Graphics.Abstractions;
using Auralis.Graphics.Direct3D12.Runtime;
using Auralis.Graphics.Devices;

namespace Auralis.Graphics.Direct3D12.Devices;

/// <summary>
/// Direct3D 12 backend provider. It reports Windows runtime availability and enumerates D3D12-capable
/// DXGI adapters, including WARP when available; logical-device construction is supplied by D3D12-03.
/// </summary>
public sealed class D3D12GraphicsBackendProvider : IGraphicsBackendProvider
{
    private readonly D3D12RuntimeStatus _runtimeStatus;

    public D3D12GraphicsBackendProvider()
        : this(D3D12RuntimeAvailability.Probe())
    {
    }

    internal D3D12GraphicsBackendProvider(D3D12RuntimeStatus runtimeStatus)
    {
        _runtimeStatus = runtimeStatus;
    }

    public GraphicsBackend Backend => GraphicsBackend.Direct3D12;
    public bool IsAvailable => _runtimeStatus.IsAvailable;
    public string? UnavailableReason => _runtimeStatus.UnavailableReason;

    public ValueTask<ReadOnlyMemory<GraphicsAdapterInfo>> EnumerateAdaptersAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!IsAvailable)
            throw new GraphicsBackendUnavailableException(Backend, UnavailableReason);

        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 10240))
        {
            throw new GraphicsBackendUnavailableException(
                Backend,
                "The Direct3D 12 backend requires Windows 10 version 1507 (build 10240) or later.");
        }

        return ValueTask.FromResult(D3D12AdapterEnumerator.Enumerate(cancellationToken));
    }

    public ValueTask<IGraphicsDevice> CreateDeviceAsync(
        GraphicsDeviceOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        cancellationToken.ThrowIfCancellationRequested();

        if (!IsAvailable)
            throw new GraphicsBackendUnavailableException(Backend, UnavailableReason);

        // Logical-device creation is implemented in the dependent D3D12-03 task.
        throw new GraphicsBackendUnavailableException(
            Backend,
            "DXGI adapter discovery is available, but logical Direct3D 12 device creation is not implemented until D3D12-03.");
    }
}

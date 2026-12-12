using System.Runtime.Versioning;
using Auralis.Graphics.Abstractions;
using Auralis.Graphics.Devices;
using Auralis.Graphics.Direct3D12.Runtime;
using Silk.NET.Core.Native;
using Silk.NET.Direct3D12;
using D3D12Api = Silk.NET.Direct3D12.D3D12;

namespace Auralis.Graphics.Direct3D12.Devices;

public sealed unsafe class D3D12GraphicsBackendProvider : IGraphicsBackendProvider
{
    private readonly D3D12RuntimeStatus _runtimeStatus;
    public D3D12GraphicsBackendProvider() : this(D3D12RuntimeAvailability.Probe()) { }
    internal D3D12GraphicsBackendProvider(D3D12RuntimeStatus runtimeStatus) => _runtimeStatus = runtimeStatus;

    public GraphicsBackend Backend => GraphicsBackend.Direct3D12;
    public bool IsAvailable => _runtimeStatus.IsAvailable;
    public string? UnavailableReason => _runtimeStatus.UnavailableReason;

    public ValueTask<ReadOnlyMemory<GraphicsAdapterInfo>> EnumerateAdaptersAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsAvailable)
            throw new GraphicsBackendUnavailableException(Backend, UnavailableReason);
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 10240))
            throw new GraphicsBackendUnavailableException(Backend,
                "The Direct3D 12 backend requires Windows 10 version 1507 (build 10240) or later.");
        return ValueTask.FromResult(D3D12AdapterEnumerator.Enumerate(cancellationToken));
    }

    public ValueTask<IGraphicsDevice> CreateDeviceAsync(GraphicsDeviceOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsAvailable)
            throw new GraphicsBackendUnavailableException(Backend, UnavailableReason);
        if (options.Backend is { } backend && backend != Backend)
            throw new ArgumentException($"The {Backend} provider cannot create a device for {backend}.", nameof(options));
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 10240))
            throw new GraphicsBackendUnavailableException(Backend,
                "The Direct3D 12 backend requires Windows 10 version 1507 (build 10240) or later.");

        D3D12Api? api = D3D12Api.GetApi();
        D3D12AdapterLease? lease = null;
        ID3D12Device* device = null;
        try
        {
            ReadOnlyMemory<GraphicsAdapterInfo> adapterMemory = D3D12AdapterEnumerator.Enumerate(cancellationToken);
            GraphicsAdapterInfo selected = SelectAdapter(adapterMemory.Span, options.Adapter);
            lease = D3D12AdapterEnumerator.AcquireAdapter(selected.Id, api, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            device = lease.CreateDevice(api, options.DebugOptions);
            cancellationToken.ThrowIfCancellationRequested();
            D3D12FeatureSnapshot features = D3D12CapabilityInitialization.Initialize(
                options,
                requested =>
                {
                    if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 10240))
                        throw new PlatformNotSupportedException("Direct3D 12 capability discovery requires Windows 10 version 1507 or later.");
                    return D3D12DeviceCapabilityQuery.QueryRequiredFeatures(device, requested);
                },
                (requested, required) => ValidateRequiredCapabilities(requested, required.Features),
                required =>
                {
                    if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 10240))
                        throw new PlatformNotSupportedException("Direct3D 12 capability discovery requires Windows 10 version 1507 or later.");
                    return D3D12DeviceCapabilityQuery.QueryOptionalFeatures(device, required);
                });
            GraphicsDeviceCapabilities capabilities = D3D12DeviceCapabilityQuery.QueryCapabilities(device, features);

            GraphicsAdapterInfo logicalAdapter = selected with
            {
                SupportedFeatures = features.SupportedFeatures,
                SupportedDescriptorIndexing = features.SupportedDescriptorIndexing
            };
            GraphicsDeviceInfo info = new(
                Name: selected.Name,
                DriverName: "Unknown",
                DriverVersion: "Unknown",
                ApiVersion: $"Direct3D 12 (feature level {D3D12FeatureSnapshot.FormatFeatureLevel(features.HighestFeatureLevel)})",
                VendorId: selected.VendorId,
                DeviceId: selected.DeviceId,
                IsSoftware: selected.Type == GraphicsAdapterType.Cpu);

            cancellationToken.ThrowIfCancellationRequested();
            D3D12GraphicsDevice graphicsDevice = new(
                api, device, logicalAdapter, info, capabilities, options.RequiredFeatures);
            api = null;
            device = null;
            return ValueTask.FromResult<IGraphicsDevice>(graphicsDevice);
        }
        finally
        {
            D3D12InitializationCleanup.Dispose(
                (nint)device,
                ReleaseDeviceReference,
                lease,
                api);
        }
    }

    internal static void ValidateRequiredCapabilities(GraphicsDeviceOptions options, in D3D12FeatureSnapshot features)
    {
        ArgumentNullException.ThrowIfNull(options);
        GraphicsFeature missingFeatures = options.RequiredFeatures & ~features.SupportedFeatures.Enabled;
        if (missingFeatures != GraphicsFeature.None)
            throw new GraphicsFeatureNotSupportedException(options.RequiredFeatures, missingFeatures);
        GraphicsQueueCapabilities missingQueues = options.RequiredQueues & ~features.QueueCapabilities;
        if (missingQueues != GraphicsQueueCapabilities.None)
            throw new GraphicsQueueCapabilitiesNotSupportedException(options.RequiredQueues, missingQueues);
        GraphicsDescriptorIndexingCapabilities missingIndexing =
            features.SupportedDescriptorIndexing.MissingFrom(options.RequiredDescriptorIndexing);
        if (missingIndexing.HasAny)
            throw new GraphicsDescriptorIndexingNotSupportedException(options.RequiredDescriptorIndexing, missingIndexing);
    }

    private static GraphicsAdapterInfo SelectAdapter(ReadOnlySpan<GraphicsAdapterInfo> adapters, GraphicsAdapterId? requested)
    {
        if (requested is { } id)
        {
            for (int i = 0; i < adapters.Length; i++)
                if (adapters[i].Id == id)
                    return adapters[i];
            throw new GraphicsBackendUnavailableException(BackendForError,
                $"The requested adapter ID 0x{id.Low:X16} is not present in the current DXGI enumeration.");
        }

        for (int i = 0; i < adapters.Length; i++)
            if (adapters[i].Type != GraphicsAdapterType.Cpu && adapters[i].Type != GraphicsAdapterType.Virtual)
                return adapters[i];
        for (int i = 0; i < adapters.Length; i++)
            if (adapters[i].Type != GraphicsAdapterType.Virtual)
                return adapters[i];
        if (!adapters.IsEmpty)
            return adapters[0];
        throw new GraphicsBackendUnavailableException(BackendForError,
            "DXGI did not report an adapter capable of creating a D3D12 feature-level 11.0 device.");
    }

    private static GraphicsBackend BackendForError => GraphicsBackend.Direct3D12;

    private static void ReleaseDeviceReference(nint device)
    {
        if (device != 0)
            ((IUnknown*)device)->Release();
    }
}

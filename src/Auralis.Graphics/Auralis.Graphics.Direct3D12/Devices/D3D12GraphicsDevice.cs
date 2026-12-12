using System.Diagnostics;
using System.Runtime.Versioning;
using Auralis.Graphics.Abstractions;
using Auralis.Graphics.Commands;
using Auralis.Graphics.Devices;
using Auralis.Graphics.Pipelines;
using Auralis.Graphics.Presentation;
using Auralis.Graphics.Resources;
using Auralis.Graphics.Synchronization;
using Silk.NET.Core.Native;
using Silk.NET.Direct3D12;
using D3D12Api = Silk.NET.Direct3D12.D3D12;

namespace Auralis.Graphics.Direct3D12.Devices;

[SupportedOSPlatform("windows10.0.10240")]
public sealed unsafe class D3D12GraphicsDevice : IGraphicsDevice, IGraphicsDeviceHealth
{
    private readonly object _healthLock = new();
    private readonly Queue<StatusNotification> _pendingNotifications = new();
    private readonly ID3D12DeviceHealthApi _nativeApi;
    private readonly Action<Exception>? _subscriberExceptionSink;
    private IDisposable? _api;
    private nint _nativeDevice;
    private int _status;
    private string? _failureReason;
    private Action<GraphicsDeviceStatus>? _statusChanged;
    private bool _isDispatchingNotifications;

    private readonly record struct StatusNotification(
        Action<GraphicsDeviceStatus> Handler,
        GraphicsDeviceStatus Status);

    internal D3D12GraphicsDevice(
        D3D12Api api, ID3D12Device* nativeDevice, GraphicsAdapterInfo adapter,
        GraphicsDeviceInfo info, GraphicsDeviceCapabilities capabilities, GraphicsFeature requestedFeatures)
        : this(api, new D3D12DeviceHealthNativeApi(), (nint)nativeDevice, adapter, info, capabilities, requestedFeatures)
    {
        ArgumentNullException.ThrowIfNull(api);
        if (nativeDevice == null)
            throw new ArgumentNullException(nameof(nativeDevice));
    }

    /// <summary>
    /// Hardware-independent lifecycle test seam. The opaque device handle is passed only to the
    /// injected API and is never dereferenced by this managed state machine.
    /// </summary>
    internal D3D12GraphicsDevice(
        IDisposable api,
        ID3D12DeviceHealthApi nativeApi,
        nint nativeDevice,
        GraphicsAdapterInfo adapter,
        GraphicsDeviceInfo info,
        GraphicsDeviceCapabilities capabilities,
        GraphicsFeature requestedFeatures,
        Action<Exception>? subscriberExceptionSink = null)
    {
        ArgumentNullException.ThrowIfNull(api);
        ArgumentNullException.ThrowIfNull(nativeApi);
        if (nativeDevice == 0)
            throw new ArgumentOutOfRangeException(nameof(nativeDevice));
        ArgumentNullException.ThrowIfNull(capabilities);

        _api = api;
        _nativeApi = nativeApi;
        _nativeDevice = nativeDevice;
        _subscriberExceptionSink = subscriberExceptionSink;
        Adapter = adapter;
        Info = info;
        Capabilities = capabilities;
        RequestedFeatures = requestedFeatures;
        SupportedFeatures = capabilities.Features.Enabled;
        // The features modelled here need no separate per-device enable step after D3D12 creation.
        EnabledFeatures = SupportedFeatures;
        _status = (int)GraphicsDeviceStatus.Operational;
    }

    public GraphicsBackend Backend => GraphicsBackend.Direct3D12;
    public GraphicsAdapterInfo Adapter { get; }
    public GraphicsDeviceInfo Info { get; }
    public GraphicsDeviceCapabilities Capabilities { get; }
    public GraphicsFeature RequestedFeatures { get; }
    public GraphicsFeature SupportedFeatures { get; }
    public GraphicsFeature EnabledFeatures { get; }
    public bool IsDisposed => (GraphicsDeviceStatus)Volatile.Read(ref _status) == GraphicsDeviceStatus.Disposed;

    public GraphicsDeviceStatus Status
    {
        get { PollDeviceHealth(); return (GraphicsDeviceStatus)Volatile.Read(ref _status); }
    }

    public string? FailureReason
    {
        get { PollDeviceHealth(); return Volatile.Read(ref _failureReason); }
    }

    public event Action<GraphicsDeviceStatus>? StatusChanged
    {
        add { lock (_healthLock) _statusChanged += value; }
        remove { lock (_healthLock) _statusChanged -= value; }
    }

    public IGraphicsCommandQueue GetQueue(GraphicsQueueType queueType, uint index = 0)
    {
        ThrowIfUnavailable();
        throw NotImplemented("D3D12-04", "command queues and command lists");
    }
    public IGraphicsQueue GetPresentationQueue(uint index = 0)
    {
        ThrowIfUnavailable();
        throw NotImplemented("D3D12-04", "command queues");
    }
    public IGraphicsBuffer CreateBuffer(in GraphicsBufferDescription description)
    {
        ThrowIfUnavailable();
        throw NotImplemented("D3D12-06", "GPU buffers");
    }
    public IGraphicsTexture CreateTexture(in GraphicsTextureDescription description)
    {
        ThrowIfUnavailable();
        throw NotImplemented("D3D12-06", "GPU textures");
    }
    public IGraphicsSampler CreateSampler(in GraphicsSamplerDescription description)
    {
        ThrowIfUnavailable();
        throw NotImplemented("D3D12-06", "samplers");
    }
    public IGraphicsShader CreateShader(in GraphicsShaderDescription description)
    {
        ThrowIfUnavailable();
        throw NotImplemented("D3D12-06", "shader objects");
    }
    public IGraphicsBindingLayout CreateBindingLayout(GraphicsBindingLayoutDescription description)
    {
        ThrowIfUnavailable();
        throw NotImplemented("D3D12-09", "descriptor binding layouts");
    }
    public IGraphicsPipelineLayout CreatePipelineLayout(ReadOnlySpan<IGraphicsBindingLayout> bindingLayouts)
    {
        ThrowIfUnavailable();
        throw NotImplemented("D3D12-09", "pipeline layouts");
    }
    public IGraphicsBindingSet CreateBindingSet(IGraphicsBindingLayout bindingLayout)
    {
        ThrowIfUnavailable();
        throw NotImplemented("D3D12-09", "descriptor binding sets");
    }
    public IGraphicsRenderPipeline CreateRenderPipeline(GraphicsRenderPipelineDescription description)
    {
        ThrowIfUnavailable();
        throw NotImplemented("D3D12-10", "graphics pipeline state objects");
    }
    public IGraphicsComputePipeline CreateComputePipeline(GraphicsComputePipelineDescription description)
    {
        ThrowIfUnavailable();
        throw NotImplemented("D3D12-10", "compute pipeline state objects");
    }
    public IGraphicsFence CreateFence(ulong initialValue = 0)
    {
        ThrowIfUnavailable();
        throw NotImplemented("D3D12-05", "fences");
    }
    public IGraphicsPresentationSurface CreatePresentationSurface(IGraphicsPresentationTarget target)
    {
        ThrowIfUnavailable();
        throw NotImplemented("D3D12-12", "Windows presentation surfaces");
    }

    public void ThrowIfUnavailable()
    {
        PollDeviceHealth();
        GraphicsDeviceStatus status = (GraphicsDeviceStatus)Volatile.Read(ref _status);
        if (status == GraphicsDeviceStatus.Lost)
            throw new GraphicsDeviceLostException(Volatile.Read(ref _failureReason) ?? "The Direct3D 12 device was removed.");
        if (status == GraphicsDeviceStatus.Disposed)
            throw new ObjectDisposedException(nameof(D3D12GraphicsDevice));
    }

    public void Dispose()
    {
        nint nativeDevice;
        IDisposable? api;
        bool dispatchNotifications;
        lock (_healthLock)
        {
            if ((GraphicsDeviceStatus)_status == GraphicsDeviceStatus.Disposed)
                return;

            _status = (int)GraphicsDeviceStatus.Disposed;
            nativeDevice = _nativeDevice;
            _nativeDevice = 0;
            api = _api;
            _api = null;
            dispatchNotifications = QueueStatusNotificationLocked(GraphicsDeviceStatus.Disposed);
        }

        try
        {
            if (nativeDevice != 0)
                _nativeApi.ReleaseDevice(nativeDevice);
        }
        finally
        {
            try
            {
                api?.Dispose();
            }
            finally
            {
                if (dispatchNotifications)
                    DrainStatusNotifications();
            }
        }
    }

    private void PollDeviceHealth()
    {
        bool dispatchNotifications;
        lock (_healthLock)
        {
            if ((GraphicsDeviceStatus)_status != GraphicsDeviceStatus.Operational || _nativeDevice == 0)
                return;

            int result = _nativeApi.GetDeviceRemovedReason(_nativeDevice);
            if (result >= 0)
                return;

            _failureReason = $"ID3D12Device::GetDeviceRemovedReason returned HRESULT 0x{unchecked((uint)result):X8}.";
            _status = (int)GraphicsDeviceStatus.Lost;
            dispatchNotifications = QueueStatusNotificationLocked(GraphicsDeviceStatus.Lost);
        }

        if (dispatchNotifications)
            DrainStatusNotifications();
    }

    private bool QueueStatusNotificationLocked(GraphicsDeviceStatus status)
    {
        Action<GraphicsDeviceStatus>? handler = _statusChanged;
        if (handler is null)
            return false;

        _pendingNotifications.Enqueue(new StatusNotification(handler, status));
        if (_isDispatchingNotifications)
            return false;

        _isDispatchingNotifications = true;
        return true;
    }

    /// <summary>
    /// Serializes lifecycle notifications while invoking application callbacks outside the state lock.
    /// Reentrant transitions (for example, Dispose from a Lost handler) are queued and delivered in order.
    /// Each subscriber is isolated: one throwing callback cannot prevent the others or interrupt native cleanup.
    /// </summary>
    private void DrainStatusNotifications()
    {
        while (true)
        {
            StatusNotification notification;
            lock (_healthLock)
            {
                if (_pendingNotifications.Count == 0)
                {
                    _isDispatchingNotifications = false;
                    return;
                }

                notification = _pendingNotifications.Dequeue();
            }

            Delegate[] subscribers = notification.Handler.GetInvocationList();
            for (int i = 0; i < subscribers.Length; i++)
            {
                try
                {
                    ((Action<GraphicsDeviceStatus>)subscribers[i])(notification.Status);
                }
                catch (Exception exception)
                {
                    ReportSubscriberException(exception);
                }
            }
        }
    }

    private void ReportSubscriberException(Exception exception)
    {
        try
        {
            if (_subscriberExceptionSink is not null)
                _subscriberExceptionSink(exception);
            else
                Trace.TraceError("D3D12 StatusChanged subscriber threw: {0}", exception);
        }
        catch (Exception diagnosticException)
        {
            // Diagnostics must not reintroduce a callback failure into the native lifecycle path.
            try
            {
                Trace.TraceError(
                    "D3D12 StatusChanged diagnostic sink threw: {0}; subscriber exception: {1}",
                    diagnosticException,
                    exception);
            }
            catch
            {
                // A throwing trace listener cannot compromise device release or notification delivery.
            }
        }
    }

    private static NotSupportedException NotImplemented(string task, string operation) =>
        new($"Direct3D 12 {operation} are not implemented yet; see {task} in the Auralis Direct3D 12 implementation plan.");
}

/// <summary>Injected native ownership boundary for deterministic device-health lifecycle tests.</summary>
internal interface ID3D12DeviceHealthApi
{
    int GetDeviceRemovedReason(nint device);
    void ReleaseDevice(nint device);
}

internal sealed unsafe class D3D12DeviceHealthNativeApi : ID3D12DeviceHealthApi
{
    public int GetDeviceRemovedReason(nint device) =>
        ((ID3D12Device*)device)->GetDeviceRemovedReason();

    public void ReleaseDevice(nint device)
    {
        if (device != 0)
            ((IUnknown*)device)->Release();
    }
}

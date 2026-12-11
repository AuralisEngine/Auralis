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
    private D3D12Api? _api;
    private ID3D12Device* _nativeDevice;
    private int _status;
    private string? _failureReason;
    private Action<GraphicsDeviceStatus>? _statusChanged;

    internal D3D12GraphicsDevice(
        D3D12Api api, ID3D12Device* nativeDevice, GraphicsAdapterInfo adapter,
        GraphicsDeviceInfo info, GraphicsDeviceCapabilities capabilities, GraphicsFeature requestedFeatures)
    {
        ArgumentNullException.ThrowIfNull(api);
        if (nativeDevice == null)
            throw new ArgumentNullException(nameof(nativeDevice));
        _api = api;
        _nativeDevice = nativeDevice;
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
        ID3D12Device* nativeDevice;
        D3D12Api? api;
        Action<GraphicsDeviceStatus>? handler;
        lock (_healthLock)
        {
            if ((GraphicsDeviceStatus)_status == GraphicsDeviceStatus.Disposed)
                return;
            _status = (int)GraphicsDeviceStatus.Disposed;
            handler = _statusChanged;
            nativeDevice = _nativeDevice;
            _nativeDevice = null;
            api = _api;
            _api = null;
        }
        try { Release(nativeDevice); }
        finally { api?.Dispose(); }
        handler?.Invoke(GraphicsDeviceStatus.Disposed);
    }

    private void PollDeviceHealth()
    {
        Action<GraphicsDeviceStatus>? handler = null;
        lock (_healthLock)
        {
            if ((GraphicsDeviceStatus)_status != GraphicsDeviceStatus.Operational || _nativeDevice == null)
                return;
            int result = _nativeDevice->GetDeviceRemovedReason();
            if (result >= 0)
                return;
            _failureReason = $"ID3D12Device::GetDeviceRemovedReason returned HRESULT 0x{unchecked((uint)result):X8}.";
            _status = (int)GraphicsDeviceStatus.Lost;
            handler = _statusChanged;
        }
        handler?.Invoke(GraphicsDeviceStatus.Lost);
    }

    private static void Release(ID3D12Device* device)
    {
        if (device != null)
            ((IUnknown*)device)->Release();
    }

    private static NotSupportedException NotImplemented(string task, string operation) =>
        new($"Direct3D 12 {operation} are not implemented yet; see {task} in the Auralis Direct3D 12 implementation plan.");
}

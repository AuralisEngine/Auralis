using System.Runtime.Versioning;
using Auralis.Graphics.Abstractions;
using Auralis.Graphics.Devices;
using Auralis.Graphics.Direct3D12.Interop;
using Silk.NET.Core.Native;
using Silk.NET.Direct3D12;
using D3D12Api = Silk.NET.Direct3D12.D3D12;

namespace Auralis.Graphics.Direct3D12.Devices;

[SupportedOSPlatform("windows10.0.10240")]
internal static unsafe class D3D12DebugLayer
{
    private static readonly D3D12DebugLayerState State = new();

    public static ID3D12Device* CreateDevice(D3D12Api api, IUnknown* adapter, GraphicsDebugOptions options)
    {
        ArgumentNullException.ThrowIfNull(api);
        if (adapter == null)
            throw new ArgumentNullException(nameof(adapter));

        ID3D12DebugLayerApi debugApi = new D3D12DebugLayerNativeApi(api);
        nint device = State.CreateDevice(debugApi, options, () =>
        {
            Guid iid = ID3D12Device.Guid;
            ID3D12Device* nativeDevice = null;
            int result = api.CreateDevice(adapter, D3DFeatureLevel.Level110, &iid, (void**)&nativeDevice);
            if (result < 0)
            {
                Release(nativeDevice);
                D3D12HResult.ThrowIfFailed(result, "D3D12.CreateDevice");
            }

            if (nativeDevice == null)
                throw new GraphicsException("D3D12.CreateDevice succeeded without returning ID3D12Device.");

            return (nint)nativeDevice;
        });

        return (ID3D12Device*)device;
    }

    private static void Release(ID3D12Device* device)
    {
        if (device != null)
            ((IUnknown*)device)->Release();
    }

    private sealed class D3D12DebugLayerNativeApi(D3D12Api api) : ID3D12DebugLayerApi
    {
        public int GetDebugInterface(Guid iid, out nint pointer)
        {
            void* output = null;
            int result = api.GetDebugInterface(&iid, &output);
            pointer = (nint)output;
            return result;
        }

        public void EnableDebugLayer(nint pointer) =>
            ((ID3D12Debug*)pointer)->EnableDebugLayer();

        public void EnableGpuBasedValidation(nint pointer) =>
            ((ID3D12Debug1*)pointer)->SetEnableGPUBasedValidation(true);

        public void Release(nint pointer)
        {
            if (pointer != 0)
                ((IUnknown*)pointer)->Release();
        }
    }
}

/// <summary>Injectable native boundary for deterministic debug-layer state-machine tests.</summary>
internal interface ID3D12DebugLayerApi
{
    int GetDebugInterface(Guid iid, out nint pointer);
    void EnableDebugLayer(nint pointer);
    void EnableGpuBasedValidation(nint pointer);
    void Release(nint pointer);
}

/// <summary>
/// Process-scoped debug configuration state. Production uses one static instance; tests use isolated
/// instances with a controlled native boundary. Configuration and first-device creation are atomic.
/// </summary>
internal sealed class D3D12DebugLayerState
{
    private readonly object _gate = new();
    private bool _deviceCreated;
    private bool _debugLayerEnabled;
    private bool _gpuBasedValidationEnabled;

    internal void Configure(ID3D12DebugLayerApi api, GraphicsDebugOptions options)
    {
        ArgumentNullException.ThrowIfNull(api);
        lock (_gate)
            ConfigureLocked(api, options);
    }

    internal nint CreateDevice(
        ID3D12DebugLayerApi api,
        GraphicsDebugOptions options,
        Func<nint> createDevice)
    {
        ArgumentNullException.ThrowIfNull(api);
        ArgumentNullException.ThrowIfNull(createDevice);

        lock (_gate)
        {
            ConfigureLocked(api, options);
            nint device = createDevice();
            if (device == 0)
                throw new GraphicsException("The D3D12 device-creation callback returned a null device pointer.");

            _deviceCreated = true;
            return device;
        }
    }

    private void ConfigureLocked(ID3D12DebugLayerApi api, GraphicsDebugOptions options)
    {
        bool requested =
            (options & (GraphicsDebugOptions.EnableValidation |
                        GraphicsDebugOptions.EnableDebugLayer |
                        GraphicsDebugOptions.EnableGpuBasedValidation)) != 0;
        bool gpuValidation = (options & GraphicsDebugOptions.EnableGpuBasedValidation) != 0;
        if (!requested)
            return;

        if (!_debugLayerEnabled)
        {
            ThrowIfDebugConfigurationIsLate("The D3D12 debug layer");
            Guid iid = ID3D12Debug.Guid;
            int result = api.GetDebugInterface(iid, out nint pointer);
            if (result < 0)
            {
                if (pointer != 0)
                    api.Release(pointer);
                throw D3D12NativeException.Create(
                    "D3D12.GetDebugInterface(ID3D12Debug); install the Windows Graphics Tools optional feature to enable the debug layer",
                    result);
            }

            if (pointer == 0)
                throw new GraphicsException("D3D12.GetDebugInterface succeeded without returning ID3D12Debug.");

            try
            {
                api.EnableDebugLayer(pointer);
                _debugLayerEnabled = true;
            }
            finally
            {
                api.Release(pointer);
            }
        }

        if (gpuValidation && !_gpuBasedValidationEnabled)
        {
            ThrowIfDebugConfigurationIsLate("GPU-based validation");
            Guid iid = ID3D12Debug1.Guid;
            int result = api.GetDebugInterface(iid, out nint pointer);
            if (result < 0)
            {
                if (pointer != 0)
                    api.Release(pointer);
                throw D3D12NativeException.Create(
                    "D3D12.GetDebugInterface(ID3D12Debug1); GPU-based validation is unavailable on this system",
                    result);
            }

            if (pointer == 0)
                throw new GraphicsException("D3D12.GetDebugInterface succeeded without returning ID3D12Debug1.");

            try
            {
                api.EnableGpuBasedValidation(pointer);
                _gpuBasedValidationEnabled = true;
            }
            finally
            {
                api.Release(pointer);
            }
        }
    }

    private void ThrowIfDebugConfigurationIsLate(string facility)
    {
        if (_deviceCreated)
            throw new GraphicsException(
                $"{facility} was requested after a Direct3D 12 logical device had already been created. " +
                "Enable it in GraphicsDeviceOptions before creating the first D3D12 device.");
    }
}

using System.Runtime.Versioning;
using Auralis.Graphics.Abstractions;
using Auralis.Graphics.Direct3D12.Interop;
using Auralis.Graphics.Devices;
using Silk.NET.Core.Native;
using Silk.NET.Direct3D12;
using D3D12Api = Silk.NET.Direct3D12.D3D12;

namespace Auralis.Graphics.Direct3D12.Devices;

[SupportedOSPlatform("windows10.0.10240")]
internal static unsafe class D3D12DebugLayer
{
    private static readonly object Gate = new();
    private static bool _deviceCreated;
    private static bool _debugLayerEnabled;
    private static bool _gpuBasedValidationEnabled;

    public static ID3D12Device* CreateDevice(D3D12Api api, IUnknown* adapter, GraphicsDebugOptions options)
    {
        ArgumentNullException.ThrowIfNull(api);
        if (adapter == null)
            throw new ArgumentNullException(nameof(adapter));

        lock (Gate)
        {
            ConfigureLocked(api, options);
            Guid iid = ID3D12Device.Guid;
            ID3D12Device* device = null;
            int result = api.CreateDevice(adapter, D3DFeatureLevel.Level110, &iid, (void**)&device);
            if (result < 0)
            {
                Release(device);
                D3D12HResult.ThrowIfFailed(result, "D3D12.CreateDevice");
            }
            if (device == null)
                throw new GraphicsException("D3D12.CreateDevice succeeded without returning ID3D12Device.");

            _deviceCreated = true;
            return device;
        }
    }

    private static void ConfigureLocked(D3D12Api api, GraphicsDebugOptions options)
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
            void* pointer = null;
            int result = api.GetDebugInterface(&iid, &pointer);
            if (result < 0)
            {
                Release(pointer);
                throw D3D12NativeException.Create(
                    "D3D12.GetDebugInterface(ID3D12Debug); install the Windows Graphics Tools optional feature to enable the debug layer",
                    result);
            }
            if (pointer == null)
                throw new GraphicsException("D3D12.GetDebugInterface succeeded without returning ID3D12Debug.");
            try
            {
                ((ID3D12Debug*)pointer)->EnableDebugLayer();
                _debugLayerEnabled = true;
            }
            finally { Release(pointer); }
        }

        if (gpuValidation && !_gpuBasedValidationEnabled)
        {
            ThrowIfDebugConfigurationIsLate("GPU-based validation");
            Guid iid = ID3D12Debug1.Guid;
            void* pointer = null;
            int result = api.GetDebugInterface(&iid, &pointer);
            if (result < 0)
            {
                Release(pointer);
                throw D3D12NativeException.Create(
                    "D3D12.GetDebugInterface(ID3D12Debug1); GPU-based validation is unavailable on this system",
                    result);
            }
            if (pointer == null)
                throw new GraphicsException("D3D12.GetDebugInterface succeeded without returning ID3D12Debug1.");
            try
            {
                ((ID3D12Debug1*)pointer)->SetEnableGPUBasedValidation(true);
                _gpuBasedValidationEnabled = true;
            }
            finally { Release(pointer); }
        }
    }

    private static void ThrowIfDebugConfigurationIsLate(string facility)
    {
        if (_deviceCreated)
            throw new GraphicsException(
                $"{facility} was requested after a Direct3D 12 logical device had already been created. " +
                "Enable it in GraphicsDeviceOptions before creating the first D3D12 device.");
    }

    private static void Release(void* pointer)
    {
        if (pointer != null)
            ((IUnknown*)pointer)->Release();
    }
}

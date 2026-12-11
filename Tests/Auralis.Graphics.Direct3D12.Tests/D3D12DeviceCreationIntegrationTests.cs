using System.Runtime.Versioning;
using Auralis.Graphics.Abstractions;
using Auralis.Graphics.Devices;
using Auralis.Graphics.Direct3D12.Devices;
using Auralis.Graphics.Direct3D12.Runtime;
using Xunit;

namespace Auralis.Graphics.Direct3D12.Tests;

[SupportedOSPlatform("windows10.0.10240")]
public sealed class D3D12DeviceCreationIntegrationTests
{
    [Fact]
    public async Task WindowsProviderCreatesAndDisposesARealD3D12Device()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 10240))
            return;

        D3D12RuntimeStatus runtime = D3D12RuntimeAvailability.Probe();
        if (!runtime.IsAvailable)
            return;

        D3D12GraphicsBackendProvider provider = new();
        ReadOnlyMemory<GraphicsAdapterInfo> adapters = await provider.EnumerateAdaptersAsync();
        Assert.NotEmpty(adapters.ToArray());

        GraphicsAdapterInfo selectedAdapter = adapters.Span[0];
        for (int i = 0; i < adapters.Length; i++)
            if (adapters.Span[i].Type != GraphicsAdapterType.Cpu &&
                adapters.Span[i].Type != GraphicsAdapterType.Virtual)
            {
                selectedAdapter = adapters.Span[i];
                break;
            }
        IGraphicsDevice device = await provider.CreateDeviceAsync(
            new GraphicsDeviceOptions
            {
                Backend = GraphicsBackend.Direct3D12,
                Adapter = selectedAdapter.Id,
                RequiredQueues = GraphicsQueueCapabilities.Graphics
            });

        Assert.IsType<D3D12GraphicsDevice>(device);
        Assert.Equal(GraphicsBackend.Direct3D12, device.Backend);
        Assert.Equal(selectedAdapter.Id, device.Adapter.Id);
        D3D12GraphicsDevice concrete = Assert.IsType<D3D12GraphicsDevice>(device);
        Assert.Equal(GraphicsFeature.None, concrete.RequestedFeatures);
        Assert.Equal(concrete.Capabilities.Features.Enabled, concrete.SupportedFeatures);
        Assert.Equal(concrete.SupportedFeatures, concrete.EnabledFeatures);
        Assert.Equal(
            GraphicsDeviceStatus.Operational,
            Assert.IsAssignableFrom<IGraphicsDeviceHealth>(device).Status);
        Assert.False(device.IsDisposed);

        IGraphicsDeviceHealth health = Assert.IsAssignableFrom<IGraphicsDeviceHealth>(device);
        int disposedTransitions = 0;
        health.StatusChanged += status =>
        {
            if (status == GraphicsDeviceStatus.Disposed)
                disposedTransitions++;
        };

        device.Dispose();

        Assert.True(device.IsDisposed);
        Assert.Equal(GraphicsDeviceStatus.Disposed, health.Status);
        Assert.Equal(1, disposedTransitions);
        Assert.Throws<ObjectDisposedException>(
            () => ((D3D12GraphicsDevice)device).ThrowIfUnavailable());

        device.Dispose();
        Assert.Equal(1, disposedTransitions);
    }

    [Fact]
    public async Task WarpDeviceCanBeCreatedWhenDxgiExposesIt()
    {
        D3D12RuntimeStatus runtime = D3D12RuntimeAvailability.Probe();
        if (!runtime.IsAvailable)
            return;
        D3D12GraphicsBackendProvider provider = new();
        ReadOnlyMemory<GraphicsAdapterInfo> adapters = await provider.EnumerateAdaptersAsync();
        GraphicsAdapterInfo warp = default;
        bool found = false;
        for (int i = 0; i < adapters.Length; i++)
            if (adapters.Span[i].Type == GraphicsAdapterType.Cpu &&
                adapters.Span[i].Name.Contains("Microsoft Basic Render Driver", StringComparison.OrdinalIgnoreCase))
            {
                warp = adapters.Span[i];
                found = true;
                break;
            }
        if (!found)
            return;
        using IGraphicsDevice device = await provider.CreateDeviceAsync(new GraphicsDeviceOptions
        {
            Backend = GraphicsBackend.Direct3D12,
            Adapter = warp.Id,
            RequiredQueues = GraphicsQueueCapabilities.Graphics
        });
        Assert.Equal(warp.Id, device.Adapter.Id);
        Assert.Equal(GraphicsDeviceStatus.Operational,
            Assert.IsAssignableFrom<IGraphicsDeviceHealth>(device).Status);
        // WARP validates software-device execution, not advanced physical GPU features.
    }

    [Fact]
    public async Task RequiredUnsupportedFeatureIsRejectedDuringCreation()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 10240))
            return;

        D3D12RuntimeStatus runtime = D3D12RuntimeAvailability.Probe();
        if (!runtime.IsAvailable)
            return;

        D3D12GraphicsBackendProvider provider = new();
        ReadOnlyMemory<GraphicsAdapterInfo> adapters = await provider.EnumerateAdaptersAsync();
        Assert.NotEmpty(adapters.ToArray());
        GraphicsAdapterId adapterId = adapters.Span[0].Id;

        GraphicsFeatureNotSupportedException exception =
            await Assert.ThrowsAsync<GraphicsFeatureNotSupportedException>(async () =>
                await provider.CreateDeviceAsync(
                    new GraphicsDeviceOptions
                    {
                        Backend = GraphicsBackend.Direct3D12,
                        Adapter = adapterId,
                        RequiredFeatures = GraphicsFeature.DeviceGroups
                    }));

        Assert.Contains("DeviceGroups", exception.Message);
    }
}

using System.Runtime.Versioning;
using Auralis.Graphics.Abstractions;
using Auralis.Graphics.Devices;
using Auralis.Graphics.Direct3D12.Devices;
using Xunit;

namespace Auralis.Graphics.Direct3D12.Tests;

[SupportedOSPlatform("windows10.0.10240")]
public sealed class D3D12DeviceCreationIntegrationTests
{
    [D3D12NativeFact]
    public async Task WindowsProviderCreatesAndDisposesADeviceOnANonSoftwareAdapter()
    {
        GraphicsAdapterInfo selectedAdapter = D3D12NativeTestPrerequisites.RequireNonSoftwareAdapter();
        D3D12GraphicsBackendProvider provider = new();
        using IGraphicsDevice device = await provider.CreateDeviceAsync(
            new GraphicsDeviceOptions
            {
                Backend = GraphicsBackend.Direct3D12,
                Adapter = selectedAdapter.Id,
                RequiredQueues = GraphicsQueueCapabilities.Graphics
            }, TestContext.Current.CancellationToken);

        Assert.IsType<D3D12GraphicsDevice>(device);
        Assert.Equal(GraphicsBackend.Direct3D12, device.Backend);
        Assert.Equal(selectedAdapter.Id, device.Adapter.Id);
        D3D12GraphicsDevice concrete = Assert.IsType<D3D12GraphicsDevice>(device);
        Assert.Equal(GraphicsFeature.None, concrete.RequestedFeatures);
        Assert.Equal(concrete.Capabilities.Features.Enabled, concrete.SupportedFeatures);
        Assert.Equal(concrete.SupportedFeatures, concrete.EnabledFeatures);
        Assert.Equal(GraphicsDeviceStatus.Operational,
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
        Assert.Throws<ObjectDisposedException>(() => ((D3D12GraphicsDevice)device).ThrowIfUnavailable());

        device.Dispose();
        Assert.Equal(1, disposedTransitions);
    }

    [D3D12WarpFact]
    public async Task WarpDeviceCanBeCreatedWhenDxgiExposesIt()
    {
        GraphicsAdapterInfo warp = D3D12NativeTestPrerequisites.RequireWarpAdapter();
        D3D12GraphicsBackendProvider provider = new();
        using IGraphicsDevice device = await provider.CreateDeviceAsync(new GraphicsDeviceOptions
        {
            Backend = GraphicsBackend.Direct3D12,
            Adapter = warp.Id,
            RequiredQueues = GraphicsQueueCapabilities.Graphics
        }, TestContext.Current.CancellationToken);

        Assert.Equal(warp.Id, device.Adapter.Id);
        Assert.Equal(GraphicsDeviceStatus.Operational,
            Assert.IsAssignableFrom<IGraphicsDeviceHealth>(device).Status);
        // WARP validates software-device execution, not advanced physical GPU features.
    }

    [D3D12NativeFact]
    public async Task RequiredUnsupportedFeatureIsRejectedDuringCreation()
    {
        GraphicsAdapterInfo selectedAdapter = D3D12NativeTestPrerequisites.RequireAnyAdapter();
        D3D12GraphicsBackendProvider provider = new();

        GraphicsFeatureNotSupportedException exception =
            await Assert.ThrowsAsync<GraphicsFeatureNotSupportedException>(async () =>
                await provider.CreateDeviceAsync(new GraphicsDeviceOptions
                {
                    Backend = GraphicsBackend.Direct3D12,
                    Adapter = selectedAdapter.Id,
                    RequiredFeatures = GraphicsFeature.DeviceGroups
                }, TestContext.Current.CancellationToken));

        Assert.Contains("DeviceGroups", exception.Message);
    }
}

using Auralis.Graphics.Abstractions;
using Auralis.Graphics.Direct3D12.Devices;
using Auralis.Graphics.Direct3D12.Runtime;
using Auralis.Graphics.Devices;
using Xunit;

namespace Auralis.Graphics.Direct3D12.Tests;

public sealed class D3D12GraphicsBackendProviderTests
{
    [Fact]
    public void MissingRequiredFeatureIsRejectedBeforeOptionalCapabilityQueries()
    {
        GraphicsDeviceOptions options = new() { Backend = GraphicsBackend.Direct3D12, RequiredFeatures = GraphicsFeature.DeviceGroups };
        GraphicsFeatureNotSupportedException exception = Assert.Throws<GraphicsFeatureNotSupportedException>(
            () => D3D12GraphicsBackendProvider.ValidateRequiredCapabilities(options, CreateFeatureSnapshot()));
        Assert.Equal(GraphicsFeature.DeviceGroups, exception.MissingFeatures);
    }

    [Fact]
    public void MissingRequiredQueueIsRejectedBeforeOptionalCapabilityQueries()
    {
        GraphicsDeviceOptions options = new() { Backend = GraphicsBackend.Direct3D12, RequiredQueues = GraphicsQueueCapabilities.Compute };
        GraphicsQueueCapabilitiesNotSupportedException exception = Assert.Throws<GraphicsQueueCapabilitiesNotSupportedException>(
            () => D3D12GraphicsBackendProvider.ValidateRequiredCapabilities(options, CreateFeatureSnapshot()));
        Assert.Equal(GraphicsQueueCapabilities.Compute, exception.Missing);
    }

    [Fact]
    public void MissingRequiredDescriptorIndexingSubfeatureIsRejected()
    {
        GraphicsDescriptorIndexingCapabilities required = new(
            PartiallyBound: true, UpdateUnusedWhilePending: false, VariableDescriptorCount: false,
            UniformBufferUpdateAfterBind: false, SampledImageUpdateAfterBind: false,
            StorageImageUpdateAfterBind: false, StorageBufferUpdateAfterBind: false, ZeroVariableDescriptorCount: false);
        GraphicsDeviceOptions options = new()
        {
            Backend = GraphicsBackend.Direct3D12,
            RequiredFeatures = GraphicsFeature.DescriptorIndexing,
            RequiredDescriptorIndexing = required
        };
        GraphicsDescriptorIndexingNotSupportedException exception = Assert.Throws<GraphicsDescriptorIndexingNotSupportedException>(
            () => D3D12GraphicsBackendProvider.ValidateRequiredCapabilities(options, CreateFeatureSnapshot(resourceBindingTier: 2)));
        Assert.True(exception.Missing.PartiallyBound);
    }

    private static D3D12FeatureSnapshot CreateFeatureSnapshot(uint resourceBindingTier = 0) => new(
        0xB000, resourceBindingTier, 0, 0, 0, 0, 0, false, false, false, 48, 48, 0x60, 0x1,
        GraphicsQueueCapabilities.Graphics | GraphicsQueueCapabilities.Present);

    [Fact]
    public void ProviderIdentifiesTheDirect3D12Backend()
    {
        D3D12GraphicsBackendProvider provider = new(D3D12RuntimeAvailability.Evaluate(true, true, true));
        Assert.Equal(GraphicsBackend.Direct3D12, provider.Backend);
    }

    [Fact]
    public void ProviderAvailabilityReflectsBothNativeRuntimeLibraries()
    {
        D3D12GraphicsBackendProvider provider = new(D3D12RuntimeAvailability.Evaluate(true, true, false));
        Assert.False(provider.IsAvailable);
        Assert.Contains("d3d12.dll", provider.UnavailableReason!);
    }

    [Fact]
    public async Task AdapterEnumerationRejectsPreCancelledRequests()
    {
        D3D12GraphicsBackendProvider provider = new(D3D12RuntimeAvailability.Evaluate(true, true, true));
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await provider.EnumerateAdaptersAsync(cancellation.Token));
    }

    [Fact]
    public async Task AdapterEnumerationReportsUnavailableRuntime()
    {
        D3D12GraphicsBackendProvider provider = new(D3D12RuntimeAvailability.Evaluate(false, false, false));
        GraphicsBackendUnavailableException exception =
            await Assert.ThrowsAsync<GraphicsBackendUnavailableException>(async () =>
                await provider.EnumerateAdaptersAsync(TestContext.Current.CancellationToken));
        Assert.Equal(GraphicsBackend.Direct3D12, exception.Backend);
        Assert.Contains("only on Windows", exception.Message);
    }

    [Fact]
    public async Task DeviceCreationRejectsOtherBackendBeforeNativeCalls()
    {
        D3D12GraphicsBackendProvider provider = new(D3D12RuntimeAvailability.Evaluate(true, true, true));
        await Assert.ThrowsAsync<ArgumentException>(async () =>
            await provider.CreateDeviceAsync(new GraphicsDeviceOptions { Backend = GraphicsBackend.Vulkan }, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DeviceCreationHonorsPreCancelledRequestsBeforeNativeCalls()
    {
        D3D12GraphicsBackendProvider provider = new(D3D12RuntimeAvailability.Evaluate(true, true, true));
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await provider.CreateDeviceAsync(new GraphicsDeviceOptions { Backend = GraphicsBackend.Direct3D12 }, cancellation.Token));
    }
}

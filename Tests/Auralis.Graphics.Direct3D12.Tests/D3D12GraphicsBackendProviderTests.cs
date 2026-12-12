using Auralis.Graphics.Abstractions;
using Auralis.Graphics.Direct3D12.Devices;
using Auralis.Graphics.Direct3D12.Runtime;
using Auralis.Graphics.Direct3D12.Interop;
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


    [Fact]
    public void MissingMandatoryFeatureStopsOptionalQueriesInTheActualInitializationSequence()
    {
        GraphicsDeviceOptions options = new()
        {
            Backend = GraphicsBackend.Direct3D12,
            RequiredFeatures = GraphicsFeature.DeviceGroups
        };
        List<string> stages = [];
        Assert.Throws<GraphicsFeatureNotSupportedException>(() =>
            D3D12CapabilityInitialization.Initialize(
                options,
                requested =>
                {
                    stages.Add("required-query");
                    return CreateRequiredSnapshot();
                },
                (requested, required) =>
                {
                    stages.Add("mandatory-validation");
                    D3D12GraphicsBackendProvider.ValidateRequiredCapabilities(requested, required.Features);
                },
                _ =>
                {
                    stages.Add("optional-query");
                    throw new InvalidOperationException("Optional discovery must not run.");
                }));

        Assert.Equal(new[] { "required-query", "mandatory-validation" }, stages);
    }

    [Fact]
    public void MissingMandatoryQueueStopsOptionalQueriesInTheActualInitializationSequence()
    {
        GraphicsDeviceOptions options = new()
        {
            Backend = GraphicsBackend.Direct3D12,
            RequiredQueues = GraphicsQueueCapabilities.Compute
        };
        List<string> stages = [];
        Assert.Throws<GraphicsQueueCapabilitiesNotSupportedException>(() =>
            D3D12CapabilityInitialization.Initialize(
                options,
                _ =>
                {
                    stages.Add("required-query");
                    return CreateRequiredSnapshot();
                },
                (requested, required) =>
                {
                    stages.Add("mandatory-validation");
                    D3D12GraphicsBackendProvider.ValidateRequiredCapabilities(requested, required.Features);
                },
                _ =>
                {
                    stages.Add("optional-query");
                    throw new InvalidOperationException("Optional discovery must not run.");
                }));

        Assert.Equal(new[] { "required-query", "mandatory-validation" }, stages);
    }

    [Fact]
    public void MissingDescriptorIndexingRequirementStopsOptionalQueriesInTheActualInitializationSequence()
    {
        GraphicsDescriptorIndexingCapabilities requiredIndexing = new(
            PartiallyBound: true, UpdateUnusedWhilePending: false, VariableDescriptorCount: false,
            UniformBufferUpdateAfterBind: false, SampledImageUpdateAfterBind: false,
            StorageImageUpdateAfterBind: false, StorageBufferUpdateAfterBind: false, ZeroVariableDescriptorCount: false);
        GraphicsDeviceOptions options = new()
        {
            Backend = GraphicsBackend.Direct3D12,
            RequiredFeatures = GraphicsFeature.DescriptorIndexing,
            RequiredDescriptorIndexing = requiredIndexing
        };
        List<string> stages = [];
        Assert.Throws<GraphicsDescriptorIndexingNotSupportedException>(() =>
            D3D12CapabilityInitialization.Initialize(
                options,
                _ =>
                {
                    stages.Add("required-query");
                    return CreateRequiredSnapshot(resourceBindingTier: 2);
                },
                (requested, required) =>
                {
                    stages.Add("mandatory-validation");
                    D3D12GraphicsBackendProvider.ValidateRequiredCapabilities(requested, required.Features);
                },
                _ =>
                {
                    stages.Add("optional-query");
                    throw new InvalidOperationException("Optional discovery must not run.");
                }));

        Assert.Equal(new[] { "required-query", "mandatory-validation" }, stages);
    }

    [Fact]
    public void SeparateComputeQueueFeatureUsesTheMandatoryQueueStageBeforeOptionalQueries()
    {
        GraphicsDeviceOptions options = new()
        {
            Backend = GraphicsBackend.Direct3D12,
            RequiredFeatures = GraphicsFeature.SeparateComputeQueue
        };
        List<string> stages = [];
        D3D12FeatureSnapshot optional = CreateFeatureSnapshot();
        D3D12FeatureSnapshot actual = D3D12CapabilityInitialization.Initialize(
            options,
            _ =>
            {
                stages.Add("required-query");
                D3D12FeatureSnapshot requiredFeatures = CreateFeatureSnapshot() with
                {
                    QueueCapabilities = GraphicsQueueCapabilities.Graphics |
                        GraphicsQueueCapabilities.Present |
                        GraphicsQueueCapabilities.Compute
                };
                return new D3D12RequiredFeatureSnapshot(
                    requiredFeatures,
                    D3D12FeatureQueryMask.None,
                    GraphicsQueueCapabilities.Compute);
            },
            (requested, required) =>
            {
                stages.Add("mandatory-validation");
                D3D12GraphicsBackendProvider.ValidateRequiredCapabilities(requested, required.Features);
            },
            _ =>
            {
                stages.Add("optional-query");
                return optional;
            });

        Assert.Equal(new[] { "required-query", "mandatory-validation", "optional-query" }, stages);
        Assert.Equal(optional, actual);
    }

    [Fact]
    public void OptionalQueriesRunOnlyAfterMandatoryValidationSucceeds()
    {
        GraphicsDeviceOptions options = new()
        {
            Backend = GraphicsBackend.Direct3D12,
            RequiredQueues = GraphicsQueueCapabilities.Graphics | GraphicsQueueCapabilities.Present
        };
        List<string> stages = [];
        D3D12FeatureSnapshot completed = CreateFeatureSnapshot();
        D3D12FeatureSnapshot actual = D3D12CapabilityInitialization.Initialize(
            options,
            _ =>
            {
                stages.Add("required-query");
                return CreateRequiredSnapshot();
            },
            (requested, required) =>
            {
                stages.Add("mandatory-validation");
                D3D12GraphicsBackendProvider.ValidateRequiredCapabilities(requested, required.Features);
            },
            _ =>
            {
                stages.Add("optional-query");
                return completed;
            });

        Assert.Equal(new[] { "required-query", "mandatory-validation", "optional-query" }, stages);
        Assert.Equal(completed, actual);
    }

    [Fact]
    public void UnexpectedOptionalQueryHResultIsPreservedAfterMandatoryValidationSucceeds()
    {
        int hresult = unchecked((int)0x80004005);
        D3D12NativeException nativeFailure = D3D12NativeException.Create(
            "ID3D12Device::CheckFeatureSupport(GPU_VIRTUAL_ADDRESS_SUPPORT)", hresult);
        GraphicsDeviceOptions options = new() { Backend = GraphicsBackend.Direct3D12 };
        List<string> stages = [];

        D3D12NativeException actual = Assert.Throws<D3D12NativeException>(() =>
            D3D12CapabilityInitialization.Initialize(
                options,
                _ =>
                {
                    stages.Add("required-query");
                    return CreateRequiredSnapshot();
                },
                (requested, required) =>
                {
                    stages.Add("mandatory-validation");
                    D3D12GraphicsBackendProvider.ValidateRequiredCapabilities(requested, required.Features);
                },
                _ =>
                {
                    stages.Add("optional-query");
                    throw nativeFailure;
                }));

        Assert.Same(nativeFailure, actual);
        Assert.Equal("ID3D12Device::CheckFeatureSupport(GPU_VIRTUAL_ADDRESS_SUPPORT)", actual.Operation);
        Assert.Equal(hresult, actual.HResultCode);
        Assert.Equal(new[] { "required-query", "mandatory-validation", "optional-query" }, stages);
    }

    [Fact]
    public void FailedCapabilityInitializationReleasesDeviceLeaseAndLoader()
    {
        int deviceReleases = 0;
        int leaseDisposals = 0;
        int loaderDisposals = 0;
        Assert.Throws<GraphicsFeatureNotSupportedException>(() =>
        {
            try
            {
                D3D12CapabilityInitialization.Initialize(
                    new GraphicsDeviceOptions { Backend = GraphicsBackend.Direct3D12, RequiredFeatures = GraphicsFeature.DeviceGroups },
                    _ => CreateRequiredSnapshot(),
                    (requested, required) => D3D12GraphicsBackendProvider.ValidateRequiredCapabilities(requested, required.Features),
                    _ => throw new InvalidOperationException("Unexpected optional query."));
            }
            finally
            {
                D3D12InitializationCleanup.Dispose(
                    (nint)0x1234,
                    _ => deviceReleases++,
                    new CallbackDisposable(() => leaseDisposals++),
                    new CallbackDisposable(() => loaderDisposals++));
            }
        });

        Assert.Equal(1, deviceReleases);
        Assert.Equal(1, leaseDisposals);
        Assert.Equal(1, loaderDisposals);
    }

    private static D3D12RequiredFeatureSnapshot CreateRequiredSnapshot(uint resourceBindingTier = 0) =>
        new(CreateFeatureSnapshot(resourceBindingTier), D3D12FeatureQueryMask.None, GraphicsQueueCapabilities.None);

    private sealed class CallbackDisposable(Action callback) : IDisposable
    {
        public void Dispose() => callback();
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

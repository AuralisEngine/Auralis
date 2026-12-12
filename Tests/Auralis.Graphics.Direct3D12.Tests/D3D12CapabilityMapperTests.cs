using Auralis.Graphics.Abstractions;
using Auralis.Graphics.Direct3D12.Devices;
using Auralis.Graphics.Devices;
using Auralis.Graphics.Resources;
using Xunit;

namespace Auralis.Graphics.Direct3D12.Tests;

public sealed class D3D12CapabilityMapperTests
{
    [Fact]
    public void BaselineCapabilitiesContainOnlyGuaranteedD3D12Features()
    {
        D3D12FeatureSnapshot snapshot = CreateSnapshot();
        GraphicsFeature enabled = snapshot.SupportedFeatures.Enabled;

        Assert.Equal(
            D3D12CapabilityMapper.RequiredBaselineFeatures,
            enabled & D3D12CapabilityMapper.RequiredBaselineFeatures);

        Assert.True(enabled.HasFlag(GraphicsFeature.MultiDrawIndirect));
        Assert.True(enabled.HasFlag(GraphicsFeature.TimestampQueries));
        Assert.True(enabled.HasFlag(GraphicsFeature.SamplerAnisotropy));
        Assert.True(enabled.HasFlag(GraphicsFeature.MultiViewport));
        Assert.False(enabled.HasFlag(GraphicsFeature.FillModeNonSolid));

        Assert.False(enabled.HasFlag(GraphicsFeature.SeparateComputeQueue));
        Assert.False(enabled.HasFlag(GraphicsFeature.SeparateTransferQueue));
        Assert.False(enabled.HasFlag(GraphicsFeature.DeviceGroups));
        Assert.False(enabled.HasFlag(GraphicsFeature.Multiview));
        Assert.False(enabled.HasFlag(GraphicsFeature.DepthClamp));
        Assert.False(enabled.HasFlag(GraphicsFeature.WideLines));
    }

    [Fact]
    public void SeparateQueueFeaturesAreAdvertisedOnlyForNativeQueueSupport()
    {
        GraphicsFeature graphicsOnly = CreateSnapshot(
            queueCapabilities: GraphicsQueueCapabilities.Graphics | GraphicsQueueCapabilities.Present)
            .SupportedFeatures.Enabled;
        GraphicsFeature withComputeCopy = CreateSnapshot(
            queueCapabilities: GraphicsQueueCapabilities.Graphics |
                GraphicsQueueCapabilities.Compute |
                GraphicsQueueCapabilities.Copy |
                GraphicsQueueCapabilities.Present)
            .SupportedFeatures.Enabled;

        Assert.False(graphicsOnly.HasFlag(GraphicsFeature.SeparateComputeQueue));
        Assert.False(graphicsOnly.HasFlag(GraphicsFeature.SeparateTransferQueue));
        Assert.True(withComputeCopy.HasFlag(GraphicsFeature.SeparateComputeQueue));
        Assert.True(withComputeCopy.HasFlag(GraphicsFeature.SeparateTransferQueue));
    }

    [Fact]
    public void OptionalFeaturesAreAdvertisedOnlyForNonZeroNativeTiersOrBooleanSupport()
    {
        D3D12FeatureSnapshot snapshot = CreateSnapshot(
            resourceBindingTier: 2,
            tiledResourcesTier: 1,
            conservativeRasterizationTier: 1,
            rayTracingTier: 1,
            variableShadingRateTier: 2,
            meshShaderTier: 1,
            logicOperations: true,
            depthBoundsTest: true);

        GraphicsFeature enabled = snapshot.SupportedFeatures.Enabled;

        Assert.True(enabled.HasFlag(GraphicsFeature.DescriptorIndexing));
        Assert.True(enabled.HasFlag(GraphicsFeature.SparseResources));
        Assert.True(enabled.HasFlag(GraphicsFeature.ConservativeRasterization));
        Assert.True(enabled.HasFlag(GraphicsFeature.RayTracing));
        Assert.True(enabled.HasFlag(GraphicsFeature.VariableRateShading));
        Assert.True(enabled.HasFlag(GraphicsFeature.MeshShaders));
        Assert.True(enabled.HasFlag(GraphicsFeature.TaskShaders));
        Assert.True(enabled.HasFlag(GraphicsFeature.LogicOperations));
        Assert.True(enabled.HasFlag(GraphicsFeature.DepthBoundsTest));
    }

    [Fact]
    public void MissingOptionalQueriesDoNotAdvertiseOptionalFeatures()
    {
        GraphicsFeature enabled = CreateSnapshot().SupportedFeatures.Enabled;

        Assert.False(enabled.HasFlag(GraphicsFeature.DescriptorIndexing));
        Assert.False(enabled.HasFlag(GraphicsFeature.SparseResources));
        Assert.False(enabled.HasFlag(GraphicsFeature.ConservativeRasterization));
        Assert.False(enabled.HasFlag(GraphicsFeature.RayTracing));
        Assert.False(enabled.HasFlag(GraphicsFeature.VariableRateShading));
        Assert.False(enabled.HasFlag(GraphicsFeature.MeshShaders));
        Assert.False(enabled.HasFlag(GraphicsFeature.TaskShaders));
        Assert.False(enabled.HasFlag(GraphicsFeature.LogicOperations));
        Assert.False(enabled.HasFlag(GraphicsFeature.DepthBoundsTest));
    }

    [Fact]
    [Fact]
    public void DescriptorIndexingTierThreeAddsPartiallyBoundButNotUpdateAfterBind()
    {
        D3D12FeatureSnapshot snapshot = CreateSnapshot(resourceBindingTier: 3);
        GraphicsDescriptorIndexingCapabilities indexing = snapshot.SupportedDescriptorIndexing;

        Assert.True(indexing.PartiallyBound);
        Assert.True(indexing.VariableDescriptorCount);
        Assert.False(indexing.UpdateUnusedWhilePending);
        Assert.False(indexing.UniformBufferUpdateAfterBind);
        Assert.False(indexing.SampledImageUpdateAfterBind);
        Assert.False(indexing.StorageImageUpdateAfterBind);
        Assert.False(indexing.StorageBufferUpdateAfterBind);
        Assert.False(indexing.ZeroVariableDescriptorCount);
    }

    public void ResourceBindingTierTwoOnlyEnablesVariableDescriptorCountSemantics()
    {
        GraphicsDescriptorIndexingCapabilities tierOne =
            CreateSnapshot(resourceBindingTier: 1).SupportedDescriptorIndexing;
        GraphicsDescriptorIndexingCapabilities tierTwo =
            CreateSnapshot(resourceBindingTier: 2).SupportedDescriptorIndexing;

        Assert.False(tierOne.HasAny);
        Assert.True(tierTwo.VariableDescriptorCount);
        Assert.False(tierTwo.PartiallyBound);
        Assert.False(tierTwo.UpdateUnusedWhilePending);
        Assert.False(tierTwo.UniformBufferUpdateAfterBind);
        Assert.False(tierTwo.SampledImageUpdateAfterBind);
        Assert.False(tierTwo.StorageImageUpdateAfterBind);
        Assert.False(tierTwo.StorageBufferUpdateAfterBind);
        Assert.False(tierTwo.ZeroVariableDescriptorCount);
    }

    [Theory]
    [InlineData(48u, 48u)]
    [InlineData(48u, 40u)]
    [InlineData(40u, 48u)]
    [InlineData(63u, 63u)]
    public void GpuVirtualAddressWidthsArePreservedButDoNotInventACommonBufferMaximum(
        uint perResourceBits,
        uint perProcessBits)
    {
        D3D12FeatureSnapshot snapshot = CreateSnapshot(
            maxGpuVirtualAddressBits: perResourceBits,
            maxGpuVirtualAddressBitsPerProcess: perProcessBits);

        Assert.Equal(perResourceBits, snapshot.MaxGpuVirtualAddressBitsPerResource);
        Assert.Equal(perProcessBits, snapshot.MaxGpuVirtualAddressBitsPerProcess);
        Assert.Equal(0UL, D3D12CapabilityMapper.CreateLimits(snapshot).MaxBufferSizeInBytes);
    }

    [Theory]
    [InlineData(0u, 48u)]
    [InlineData(48u, 0u)]
    [InlineData(64u, 48u)]
    [InlineData(48u, 64u)]
    [InlineData(255u, 48u)]
    [InlineData(48u, 255u)]
    public void MissingOrInvalidGpuVirtualAddressWidthsDoNotProduceACommonBufferLimit(
        uint perResourceBits,
        uint perProcessBits)
    {
        D3D12FeatureSnapshot snapshot = CreateSnapshot(
            maxGpuVirtualAddressBits: perResourceBits,
            maxGpuVirtualAddressBitsPerProcess: perProcessBits);

        Assert.Equal(perResourceBits, snapshot.MaxGpuVirtualAddressBitsPerResource);
        Assert.Equal(perProcessBits, snapshot.MaxGpuVirtualAddressBitsPerProcess);
        Assert.Equal(0UL, D3D12CapabilityMapper.CreateLimits(snapshot).MaxBufferSizeInBytes);
    }

    [Fact]
    public void UnreportedCommonBufferLimitDoesNotRejectAResourceBasedOnGpuVirtualAddressWidth()
    {
        GraphicsDeviceCapabilities capabilities = new(
            new GraphicsFeatureSet(GraphicsFeature.None),
            GraphicsQueueCapabilities.Graphics,
            D3D12CapabilityMapper.CreateLimits(CreateSnapshot(maxGpuVirtualAddressBits: 48, maxGpuVirtualAddressBitsPerProcess: 40)),
            ReadOnlySpan<GraphicsFormatCapabilities>.Empty);

        GraphicsBufferDescription legalBuffer = new(1024, GraphicsBufferUsage.Storage);
        capabilities.ValidateBufferDescription(legalBuffer);
        Assert.Equal(0UL, capabilities.Limits.MaxBufferSizeInBytes);
    }

    [Fact]
    public void D3D12StorageDynamicOffsetAlignmentUsesConservativeRawBufferAlignment()
    {
        GraphicsDeviceLimits limits = D3D12CapabilityMapper.CreateLimits(CreateSnapshot());
        Assert.Equal(256UL, limits.MinUniformBufferOffsetAlignment);
        Assert.Equal(16UL, limits.MinStorageBufferOffsetAlignment);
    }

    private static D3D12FeatureSnapshot CreateSnapshot(
        uint resourceBindingTier = 0,
        uint tiledResourcesTier = 0,
        uint conservativeRasterizationTier = 0,
        uint rayTracingTier = 0,
        uint variableShadingRateTier = 0,
        uint meshShaderTier = 0,
        bool logicOperations = false,
        bool depthBoundsTest = false,
        uint maxGpuVirtualAddressBits = 48,
        uint maxGpuVirtualAddressBitsPerProcess = 48,
        GraphicsQueueCapabilities queueCapabilities =
            GraphicsQueueCapabilities.Graphics | GraphicsQueueCapabilities.Present) =>
        new(
            HighestFeatureLevel: 0xC100,
            ResourceBindingTier: resourceBindingTier,
            TiledResourcesTier: tiledResourcesTier,
            ConservativeRasterizationTier: conservativeRasterizationTier,
            RayTracingTier: rayTracingTier,
            VariableShadingRateTier: variableShadingRateTier,
            MeshShaderTier: meshShaderTier,
            LogicOperations: logicOperations,
            DepthBoundsTest: depthBoundsTest,
            CopyQueueTimestampQueries: true,
            MaxGpuVirtualAddressBitsPerResource: maxGpuVirtualAddressBits,
            MaxGpuVirtualAddressBitsPerProcess: maxGpuVirtualAddressBitsPerProcess,
            MaxShaderModel: 0x60,
            RootSignatureVersion: 0x1,
            QueueCapabilities: queueCapabilities);
}

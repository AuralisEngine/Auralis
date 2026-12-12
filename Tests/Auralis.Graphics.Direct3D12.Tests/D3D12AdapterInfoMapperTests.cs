using Auralis.Graphics.Abstractions;
using Auralis.Graphics.Direct3D12.Devices;
using Xunit;

namespace Auralis.Graphics.Direct3D12.Tests;

public sealed class D3D12AdapterInfoMapperTests
{
    [Fact]
    public void AdapterIdentifierIsStableForSameLuid()
    {
        GraphicsAdapterId first = D3D12AdapterInfoMapper.CreateAdapterId(0x89ABCDEF, unchecked((int)0x81234567));
        GraphicsAdapterId second = D3D12AdapterInfoMapper.CreateAdapterId(0x89ABCDEF, unchecked((int)0x81234567));
        Assert.Equal(first, second);
        Assert.False(first.IsDefault);
        Assert.Equal(0x4433443132414450UL, first.High);
        Assert.Equal(0x8123456789ABCDEFUL, first.Low);
    }

    [Fact]
    public void DifferentLuidsProduceDifferentAdapterIdentifiers() =>
        Assert.NotEqual(D3D12AdapterInfoMapper.CreateAdapterId(1, 0), D3D12AdapterInfoMapper.CreateAdapterId(2, 0));

    [Fact]
    public void ZeroLuidIsRejected() =>
        Assert.Throws<ArgumentException>(() => D3D12AdapterInfoMapper.CreateAdapterId(0, 0));

    [Theory]
    [InlineData(0u, GraphicsAdapterType.Unknown)]
    [InlineData(1u, GraphicsAdapterType.Unknown)]
    [InlineData(2u, GraphicsAdapterType.Cpu)]
    [InlineData(3u, GraphicsAdapterType.Cpu)]
    [InlineData(4u, GraphicsAdapterType.Unknown)]
    [InlineData(5u, GraphicsAdapterType.Unknown)]
    public void AdapterClassificationUsesOnlyTheDocumentedSoftwareFlag(uint flags, GraphicsAdapterType expected)
    {
        Assert.Equal(expected, D3D12AdapterInfoMapper.ClassifyAdapterType(flags));
        Assert.Equal(expected, Create(flags).Type);
    }

    [Fact]
    public void AdapterMetadataAndLuidArePreserved()
    {
        GraphicsAdapterInfo adapter = D3D12AdapterInfoMapper.Create(new D3D12AdapterDescriptor(
            "Auralis Test Adapter", 0x10DE, 0x2684, 12UL * 1024 * 1024 * 1024,
            0x12345678, 0x10203040, 0));
        Assert.Equal("Auralis Test Adapter", adapter.Name);
        Assert.Equal(0x10DEu, adapter.VendorId);
        Assert.Equal(0x2684u, adapter.DeviceId);
        Assert.Equal(12UL * 1024 * 1024 * 1024, adapter.DedicatedMemoryBytes);
        Assert.Equal(D3D12AdapterInfoMapper.CreateAdapterId(0x12345678, 0x10203040), adapter.Id);
        Assert.Equal(D3D12AdapterInfoMapper.CoreSupportedFeatures, adapter.SupportedFeatures.Enabled);
        Assert.False(adapter.SupportedDescriptorIndexing.HasAny);
    }

    [Fact]
    public void EmptyNameUsesExplicitFallback() => Assert.Equal("Unknown Direct3D 12 adapter", Create(name: " ").Name);

    [Fact]
    public void AdapterBaselineContainsOnlyFeatureLevel11GuaranteedCapabilities()
    {
        const GraphicsFeature expected = GraphicsFeature.ComputeShaders | GraphicsFeature.IndirectDrawing |
            GraphicsFeature.TessellationShaders | GraphicsFeature.GeometryShaders | GraphicsFeature.TimelineSynchronization;
        Assert.Equal(expected, D3D12AdapterInfoMapper.CoreSupportedFeatures);
    }

    private static GraphicsAdapterInfo Create(uint flags = 0, string? name = "Test Adapter") =>
        D3D12AdapterInfoMapper.Create(new D3D12AdapterDescriptor(name, 1, 2, 1024, 1, 0, flags));

    [Fact]
    public void BothLuidHalvesArePreservedInAdapterIdentity()
    {
        GraphicsAdapterId id = D3D12AdapterInfoMapper.CreateAdapterId(0x89ABCDEF, unchecked((int)0xFEDCBA98));
        Assert.Equal(0x4433443132414450UL, id.High);
        Assert.Equal(0xFEDCBA9889ABCDEFUL, id.Low);
    }

    [Fact]
    public void AdapterIdentityDoesNotDependOnEnumerationOrder()
    {
        D3D12AdapterDescriptor first = new("First", 1, 2, 1024, 0x11223344, unchecked((int)0x55667788), 0);
        D3D12AdapterDescriptor second = new("Second", 3, 4, 2048, 0xAABBCCDD, unchecked((int)0x10203040), 0);

        GraphicsAdapterId firstForward = D3D12AdapterInfoMapper.Create(first).Id;
        GraphicsAdapterId secondForward = D3D12AdapterInfoMapper.Create(second).Id;
        GraphicsAdapterId secondReverse = D3D12AdapterInfoMapper.Create(second).Id;
        GraphicsAdapterId firstReverse = D3D12AdapterInfoMapper.Create(first).Id;

        Assert.Equal(firstForward, firstReverse);
        Assert.Equal(secondForward, secondReverse);
        Assert.NotEqual(firstForward, secondForward);
    }
}

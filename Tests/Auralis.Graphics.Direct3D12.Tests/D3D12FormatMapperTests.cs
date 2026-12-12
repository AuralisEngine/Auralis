using System.Runtime.Versioning;
using Auralis.Graphics.Resources;
using Auralis.Graphics.Direct3D12.Devices;
using Silk.NET.Direct3D12;
using Silk.NET.DXGI;
using Xunit;

namespace Auralis.Graphics.Direct3D12.Tests;

[SupportedOSPlatform("windows10.0.10240")]
public sealed class D3D12FormatMapperTests
{
    [Theory]
    [InlineData(GraphicsFormat.R8UNorm, Format.FormatR8Unorm)]
    [InlineData(GraphicsFormat.RGBA8UNormSrgb, Format.FormatR8G8B8A8UnormSrgb)]
    [InlineData(GraphicsFormat.BGRA8UNorm, Format.FormatB8G8R8A8Unorm)]
    [InlineData(GraphicsFormat.RGBA16Float, Format.FormatR16G16B16A16Float)]
    [InlineData(GraphicsFormat.RGB32Float, Format.FormatR32G32B32Float)]
    [InlineData(GraphicsFormat.D32FloatS8UInt, Format.FormatD32FloatS8X24Uint)]
    [InlineData(GraphicsFormat.BC7UNormSrgb, Format.FormatBC7UnormSrgb)]
    public void SupportedCommonFormatsMapToExactDxgiFormats(
        GraphicsFormat format,
        Format expected)
    {
        Assert.True(D3D12FormatMapper.TryGetDxgiFormat(format, out Format actual));
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(GraphicsFormat.Unknown)]
    [InlineData(GraphicsFormat.RGB16Float)]
    [InlineData(GraphicsFormat.RGB16UNorm)]
    [InlineData(GraphicsFormat.S8UInt)]
    public void UnsupportedCommonFormatsAreRejectedInsteadOfAliased(
        GraphicsFormat format)
    {
        Assert.False(D3D12FormatMapper.TryGetDxgiFormat(format, out Format dxgi));
        Assert.Equal(Format.FormatUnknown, dxgi);
    }

    [Fact]
    public void SupportMappingRequiresBothTypedUavLoadAndStore()
    {
        GraphicsFormatSupport loadOnly = D3D12FormatMapper.MapSupport(
            GraphicsFormat.R32Float,
            FormatSupport1.TypedUnorderedAccessView,
            FormatSupport2.UavTypedLoad,
            supportsAccelerationStructureVertex: false);

        Assert.False(loadOnly.HasFlag(GraphicsFormatSupport.Storage));

        GraphicsFormatSupport loadAndStore = D3D12FormatMapper.MapSupport(
            GraphicsFormat.R32Float,
            FormatSupport1.TypedUnorderedAccessView,
            FormatSupport2.UavTypedLoad |
            FormatSupport2.UavTypedStore,
            supportsAccelerationStructureVertex: false);

        Assert.True(loadAndStore.HasFlag(GraphicsFormatSupport.Storage));
    }

    [Fact]
    public void IntegerFormatDoesNotAdvertiseLinearFiltering()
    {
        GraphicsFormatSupport support = D3D12FormatMapper.MapSupport(
            GraphicsFormat.R32UInt,
            FormatSupport1.ShaderSample,
            (FormatSupport2)0,
            supportsAccelerationStructureVertex: false);

        Assert.True(support.HasFlag(GraphicsFormatSupport.Sampled));
        Assert.False(support.HasFlag(GraphicsFormatSupport.LinearFiltering));
    }

    [Fact]
    public void FloatPositionFormatCanAdvertiseAccelerationStructureVertexUsage()
    {
        GraphicsFormatSupport support = D3D12FormatMapper.MapSupport(
            GraphicsFormat.RGB32Float,
            FormatSupport1.IAVertexBuffer,
            (FormatSupport2)0,
            supportsAccelerationStructureVertex: true);

        Assert.True(support.HasFlag(GraphicsFormatSupport.AccelerationStructureVertex));
    }

    [Fact]
    public void AccelerationStructureVertexSupportDoesNotRequireInputAssemblerSupport()
    {
        GraphicsFormatSupport support = D3D12FormatMapper.MapSupport(
            GraphicsFormat.RG32Float, FormatSupport1.None, FormatSupport2.None, supportsAccelerationStructureVertex: true);
        Assert.True(support.HasFlag(GraphicsFormatSupport.AccelerationStructureVertex));
        Assert.False(support.HasFlag(GraphicsFormatSupport.VertexBuffer));
    }

    [Theory]
    [InlineData(GraphicsFormat.RG32Float, 0xA, true)]
    [InlineData(GraphicsFormat.RGB32Float, 0xA, true)]
    [InlineData(GraphicsFormat.RG16Float, 0xA, true)]
    [InlineData(GraphicsFormat.RGBA16Float, 0xA, true)]
    [InlineData(GraphicsFormat.RG16SNorm, 0xA, true)]
    [InlineData(GraphicsFormat.RGBA16SNorm, 0xA, true)]
    [InlineData(GraphicsFormat.RGBA8UNorm, 0xA, false)]
    [InlineData(GraphicsFormat.RG8SNorm, 0xA, false)]
    [InlineData(GraphicsFormat.RGBA16UNorm, 0xB, true)]
    [InlineData(GraphicsFormat.RG16UNorm, 0xB, true)]
    [InlineData(GraphicsFormat.R10G10B10A2UNorm, 0xB, true)]
    [InlineData(GraphicsFormat.RGBA8UNorm, 0xB, true)]
    [InlineData(GraphicsFormat.RG8UNorm, 0xB, true)]
    [InlineData(GraphicsFormat.RGBA8SNorm, 0xB, true)]
    [InlineData(GraphicsFormat.RG8SNorm, 0xB, true)]
    [InlineData(GraphicsFormat.RG32UInt, 0xB, false)]
    [InlineData(GraphicsFormat.RGBA8SInt, 0xB, false)]
    [InlineData(GraphicsFormat.RG8SNorm, 0xC, true)]
    [InlineData(GraphicsFormat.RGBA8UNorm, 0x0, false)]
    [InlineData(GraphicsFormat.RGBA8UNorm, 0x9, false)]
    public void AccelerationStructureVertexFormatsFollowRayTracingTierRestrictions(
        GraphicsFormat format,
        uint tier,
        bool expected)
    {
        Assert.Equal(expected, D3D12FormatMapper.SupportsAccelerationStructureVertex(format, tier));
    }

    [Fact]
    public void D3D12SampleCountMapperNeverAdvertisesSixtyFour()
    {
        GraphicsSampleCountFlags flags = D3D12FormatMapper.MapSampleCounts(1 | 2 | 4 | 8 | 16 | 32 | 64);
        Assert.Equal(
            GraphicsSampleCountFlags.One | GraphicsSampleCountFlags.Two |
            GraphicsSampleCountFlags.Four | GraphicsSampleCountFlags.Eight |
            GraphicsSampleCountFlags.Sixteen | GraphicsSampleCountFlags.ThirtyTwo,
            flags);
        Assert.False(flags.HasFlag(GraphicsSampleCountFlags.SixtyFour));
    }

    [Fact]
    public void SampleCountBitsMapToCommonFlagsWithoutInventingCounts()
    {
        GraphicsSampleCountFlags flags = D3D12FormatMapper.MapSampleCounts(1 | 4 | 16);

        Assert.Equal(
            GraphicsSampleCountFlags.One |
            GraphicsSampleCountFlags.Four |
            GraphicsSampleCountFlags.Sixteen,
            flags);
    }
}

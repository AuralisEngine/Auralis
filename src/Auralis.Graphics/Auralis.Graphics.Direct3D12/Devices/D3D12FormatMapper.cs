using System.Runtime.Versioning;
using Auralis.Graphics.Resources;
using Silk.NET.Direct3D12;
using Silk.NET.DXGI;

namespace Auralis.Graphics.Direct3D12.Devices;

/// <summary>Exact common-format to DXGI-format mapping and capability conversion.</summary>
[SupportedOSPlatform("windows10.0.10240")]
internal static class D3D12FormatMapper
{
    public static bool TryGetDxgiFormat(GraphicsFormat format, out Format dxgiFormat)
    {
        dxgiFormat = format switch
        {
            GraphicsFormat.R8UNorm => Format.FormatR8Unorm,
            GraphicsFormat.R8SNorm => Format.FormatR8SNorm,
            GraphicsFormat.R8UInt => Format.FormatR8Uint,
            GraphicsFormat.R8SInt => Format.FormatR8Sint,
            GraphicsFormat.RG8UNorm => Format.FormatR8G8Unorm,
            GraphicsFormat.RG8SNorm => Format.FormatR8G8SNorm,
            GraphicsFormat.RG8UInt => Format.FormatR8G8Uint,
            GraphicsFormat.RG8SInt => Format.FormatR8G8Sint,
            GraphicsFormat.RGBA8UNorm => Format.FormatR8G8B8A8Unorm,
            GraphicsFormat.RGBA8UNormSrgb => Format.FormatR8G8B8A8UnormSrgb,
            GraphicsFormat.RGBA8SNorm => Format.FormatR8G8B8A8SNorm,
            GraphicsFormat.RGBA8UInt => Format.FormatR8G8B8A8Uint,
            GraphicsFormat.RGBA8SInt => Format.FormatR8G8B8A8Sint,
            GraphicsFormat.R10G10B10A2UNorm => Format.FormatR10G10B10A2Unorm,
            GraphicsFormat.R10G10B10A2UInt => Format.FormatR10G10B10A2Uint,
            GraphicsFormat.R11G11B10Float => Format.FormatR11G11B10Float,
            GraphicsFormat.BGRA8UNorm => Format.FormatB8G8R8A8Unorm,
            GraphicsFormat.BGRA8UNormSrgb => Format.FormatB8G8R8A8UnormSrgb,
            GraphicsFormat.R16Float => Format.FormatR16Float,
            GraphicsFormat.R16UNorm => Format.FormatR16Unorm,
            GraphicsFormat.R16SNorm => Format.FormatR16SNorm,
            GraphicsFormat.R16UInt => Format.FormatR16Uint,
            GraphicsFormat.R16SInt => Format.FormatR16Sint,
            GraphicsFormat.RG16Float => Format.FormatR16G16Float,
            GraphicsFormat.RG16UNorm => Format.FormatR16G16Unorm,
            GraphicsFormat.RG16SNorm => Format.FormatR16G16SNorm,
            GraphicsFormat.RG16UInt => Format.FormatR16G16Uint,
            GraphicsFormat.RG16SInt => Format.FormatR16G16Sint,
            GraphicsFormat.RGBA16Float => Format.FormatR16G16B16A16Float,
            GraphicsFormat.RGBA16UNorm => Format.FormatR16G16B16A16Unorm,
            GraphicsFormat.RGBA16SNorm => Format.FormatR16G16B16A16SNorm,
            GraphicsFormat.RGBA16UInt => Format.FormatR16G16B16A16Uint,
            GraphicsFormat.RGBA16SInt => Format.FormatR16G16B16A16Sint,
            GraphicsFormat.R32Float => Format.FormatR32Float,
            GraphicsFormat.R32UInt => Format.FormatR32Uint,
            GraphicsFormat.R32SInt => Format.FormatR32Sint,
            GraphicsFormat.RG32Float => Format.FormatR32G32Float,
            GraphicsFormat.RG32UInt => Format.FormatR32G32Uint,
            GraphicsFormat.RG32SInt => Format.FormatR32G32Sint,
            GraphicsFormat.RGB32Float => Format.FormatR32G32B32Float,
            GraphicsFormat.RGBA32Float => Format.FormatR32G32B32A32Float,
            GraphicsFormat.RGBA32UInt => Format.FormatR32G32B32A32Uint,
            GraphicsFormat.RGBA32SInt => Format.FormatR32G32B32A32Sint,
            GraphicsFormat.D16UNorm => Format.FormatD16Unorm,
            GraphicsFormat.D24UNormS8UInt => Format.FormatD24UnormS8Uint,
            GraphicsFormat.D32Float => Format.FormatD32Float,
            GraphicsFormat.D32FloatS8UInt => Format.FormatD32FloatS8X24Uint,
            GraphicsFormat.BC1UNorm => Format.FormatBC1Unorm,
            GraphicsFormat.BC1UNormSrgb => Format.FormatBC1UnormSrgb,
            GraphicsFormat.BC2UNorm => Format.FormatBC2Unorm,
            GraphicsFormat.BC2UNormSrgb => Format.FormatBC2UnormSrgb,
            GraphicsFormat.BC3UNorm => Format.FormatBC3Unorm,
            GraphicsFormat.BC3UNormSrgb => Format.FormatBC3UnormSrgb,
            GraphicsFormat.BC4UNorm => Format.FormatBC4Unorm,
            GraphicsFormat.BC4SNorm => Format.FormatBC4SNorm,
            GraphicsFormat.BC5UNorm => Format.FormatBC5Unorm,
            GraphicsFormat.BC5SNorm => Format.FormatBC5SNorm,
            GraphicsFormat.BC6HUFloat => Format.FormatBC6HUF16,
            GraphicsFormat.BC6HSFloat => Format.FormatBC6HSF16,
            GraphicsFormat.BC7UNorm => Format.FormatBC7Unorm,
            GraphicsFormat.BC7UNormSrgb => Format.FormatBC7UnormSrgb,
            _ => Format.FormatUnknown
        };

        return dxgiFormat != Format.FormatUnknown;
    }

    /// <summary>
    /// Checks the format restrictions imposed by the reported DXR tier for triangle-geometry
    /// vertex buffers. The common RGB/RG/RGBA format distinctions are not interchangeable.
    /// </summary>
    internal static bool SupportsAccelerationStructureVertex(GraphicsFormat format, uint rayTracingTier)
    {
        if (rayTracingTier < 0xA) // D3D12_RAYTRACING_TIER_1_0
            return false;

        bool tier10Format = format is
            GraphicsFormat.RG32Float or
            GraphicsFormat.RGB32Float or
            GraphicsFormat.RG16Float or
            GraphicsFormat.RGBA16Float or
            GraphicsFormat.RG16SNorm or
            GraphicsFormat.RGBA16SNorm;
        if (tier10Format)
            return true;

        // Tier 1.1 adds the UNORM and 8-bit normalized formats to the tier 1.0 list.
        return rayTracingTier >= 0xB && format is
            GraphicsFormat.RGBA16UNorm or
            GraphicsFormat.RG16UNorm or
            GraphicsFormat.R10G10B10A2UNorm or
            GraphicsFormat.RGBA8UNorm or
            GraphicsFormat.RG8UNorm or
            GraphicsFormat.RGBA8SNorm or
            GraphicsFormat.RG8SNorm;
    }

    public static GraphicsFormatSupport MapSupport(
        GraphicsFormat format,
        FormatSupport1 support1,
        FormatSupport2 support2,
        bool supportsAccelerationStructureVertex)
    {
        GraphicsFormatSupport support = GraphicsFormatSupport.None;
        bool shaderResource =
            (support1 & (FormatSupport1.ShaderSample |
                         FormatSupport1.ShaderLoad)) != 0;

        if (shaderResource)
            support |= GraphicsFormatSupport.Sampled;

        if ((support1 & FormatSupport1.TypedUnorderedAccessView) != 0 &&
            (support2 & (FormatSupport2.UavTypedLoad |
                         FormatSupport2.UavTypedStore)) ==
                       (FormatSupport2.UavTypedLoad |
                        FormatSupport2.UavTypedStore))
        {
            support |= GraphicsFormatSupport.Storage;
        }

        if ((support1 & FormatSupport1.RenderTarget) != 0)
            support |= GraphicsFormatSupport.ColorAttachment;

        if ((support1 & FormatSupport1.DepthStencil) != 0)
            support |= GraphicsFormatSupport.DepthStencilAttachment;

        if ((support1 & FormatSupport1.Blendable) != 0)
            support |= GraphicsFormatSupport.Blend;

        if ((support1 & FormatSupport1.IAVertexBuffer) != 0)
            support |= GraphicsFormatSupport.VertexBuffer;

        if ((support1 & (FormatSupport1.Buffer |
                         FormatSupport1.Texture1D |
                         FormatSupport1.Texture2D |
                         FormatSupport1.Texture3D)) != 0)
        {
            support |= GraphicsFormatSupport.CopySource | GraphicsFormatSupport.CopyDestination;
        }

        if (!IsIntegerOrDepthFormat(format) &&
            (support1 & FormatSupport1.ShaderSample) != 0)
        {
            support |= GraphicsFormatSupport.LinearFiltering;
        }

        if (supportsAccelerationStructureVertex)
            support |= GraphicsFormatSupport.AccelerationStructureVertex;

        return support;
    }

    public static GraphicsSampleCountFlags MapSampleCounts(uint supportedSampleCounts)
    {
        GraphicsSampleCountFlags result = GraphicsSampleCountFlags.None;
        if ((supportedSampleCounts & 1) != 0) result |= GraphicsSampleCountFlags.One;
        if ((supportedSampleCounts & 2) != 0) result |= GraphicsSampleCountFlags.Two;
        if ((supportedSampleCounts & 4) != 0) result |= GraphicsSampleCountFlags.Four;
        if ((supportedSampleCounts & 8) != 0) result |= GraphicsSampleCountFlags.Eight;
        if ((supportedSampleCounts & 16) != 0) result |= GraphicsSampleCountFlags.Sixteen;
        if ((supportedSampleCounts & 32) != 0) result |= GraphicsSampleCountFlags.ThirtyTwo;
        if ((supportedSampleCounts & 64) != 0) result |= GraphicsSampleCountFlags.SixtyFour;
        return result;
    }

    private static bool IsIntegerOrDepthFormat(GraphicsFormat format) => format switch
    {
        GraphicsFormat.R8UInt or GraphicsFormat.R8SInt or
        GraphicsFormat.RG8UInt or GraphicsFormat.RG8SInt or
        GraphicsFormat.RGBA8UInt or GraphicsFormat.RGBA8SInt or
        GraphicsFormat.R10G10B10A2UInt or
        GraphicsFormat.R16UInt or GraphicsFormat.R16SInt or
        GraphicsFormat.RG16UInt or GraphicsFormat.RG16SInt or
        GraphicsFormat.RGBA16UInt or GraphicsFormat.RGBA16SInt or
        GraphicsFormat.R32UInt or GraphicsFormat.R32SInt or
        GraphicsFormat.RG32UInt or GraphicsFormat.RG32SInt or
        GraphicsFormat.RGBA32UInt or GraphicsFormat.RGBA32SInt or
        GraphicsFormat.D16UNorm or GraphicsFormat.D24UNormS8UInt or
        GraphicsFormat.D32Float or GraphicsFormat.D32FloatS8UInt => true,
        _ => false
    };
}

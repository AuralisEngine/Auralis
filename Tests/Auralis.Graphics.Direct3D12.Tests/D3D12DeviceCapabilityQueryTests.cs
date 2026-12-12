using System.Runtime.Versioning;
using Auralis.Graphics.Direct3D12.Devices;
using Silk.NET.Direct3D12;
using Xunit;

namespace Auralis.Graphics.Direct3D12.Tests;

[SupportedOSPlatform("windows10.0.10240")]
public sealed class D3D12DeviceCapabilityQueryTests
{
    [Theory]
    [InlineData(false, FormatSupport1.None, FormatSupport2.None, true, true)]
    [InlineData(false, FormatSupport1.None, FormatSupport2.None, false, false)]
    [InlineData(true, FormatSupport1.None, FormatSupport2.None, false, false)]
    [InlineData(true, FormatSupport1.ShaderLoad, FormatSupport2.None, false, true)]
    public void DxRVertexFormatsRemainReportableWithoutGenericFormatSupport(
        bool querySucceeded,
        FormatSupport1 support1,
        FormatSupport2 support2,
        bool accelerationStructureVertex,
        bool expected)
    {
        Assert.Equal(expected, D3D12DeviceCapabilityQuery.ShouldIncludeFormatCapability(
            querySucceeded, support1, support2, accelerationStructureVertex));
    }

    [Fact]
    public void ShaderModelNegotiationTriesVersionsInDescendingOrderAndReturnsTheRuntimeResult()
    {
        Assert.Equal(
            new[]
            {
                Silk.NET.Direct3D12.D3DShaderModel.ShaderModel69,
                Silk.NET.Direct3D12.D3DShaderModel.ShaderModel68,
                Silk.NET.Direct3D12.D3DShaderModel.ShaderModel67,
                Silk.NET.Direct3D12.D3DShaderModel.ShaderModel66,
                Silk.NET.Direct3D12.D3DShaderModel.ShaderModel65,
                Silk.NET.Direct3D12.D3DShaderModel.ShaderModel64,
                Silk.NET.Direct3D12.D3DShaderModel.ShaderModel63,
                Silk.NET.Direct3D12.D3DShaderModel.ShaderModel62,
                Silk.NET.Direct3D12.D3DShaderModel.ShaderModel61,
                Silk.NET.Direct3D12.D3DShaderModel.ShaderModel60,
                Silk.NET.Direct3D12.D3DShaderModel.ShaderModel51
            },
            D3D12DeviceCapabilityQuery.ShaderModelQueryOrder.ToArray());

        List<Silk.NET.Direct3D12.D3DShaderModel> requests = [];
        Silk.NET.Direct3D12.D3DShaderModel selected =
            D3D12DeviceCapabilityQuery.SelectHighestSupportedVersion(
                D3D12DeviceCapabilityQuery.ShaderModelQueryOrder,
                candidate =>
                {
                    requests.Add(candidate);
                    return candidate == Silk.NET.Direct3D12.D3DShaderModel.ShaderModel69
                        ? (false, Silk.NET.Direct3D12.D3DShaderModel.ShaderModelNone)
                        : (true, Silk.NET.Direct3D12.D3DShaderModel.ShaderModel66);
                },
                Silk.NET.Direct3D12.D3DShaderModel.ShaderModelNone);

        Assert.Equal(2, requests.Count);
        Assert.Equal(Silk.NET.Direct3D12.D3DShaderModel.ShaderModel69, requests[0]);
        Assert.Equal(Silk.NET.Direct3D12.D3DShaderModel.ShaderModel68, requests[1]);
        Assert.Equal(Silk.NET.Direct3D12.D3DShaderModel.ShaderModel66, selected);
    }

    [Fact]
    public void RootSignatureNegotiationTriesEveryVersionIncludingIntermediateVersion11()
    {
        Assert.Equal(
            new[]
            {
                Silk.NET.Direct3D12.D3DRootSignatureVersion.Version12,
                Silk.NET.Direct3D12.D3DRootSignatureVersion.Version11,
                Silk.NET.Direct3D12.D3DRootSignatureVersion.Version10
            },
            D3D12DeviceCapabilityQuery.RootSignatureQueryOrder.ToArray());

        Silk.NET.Direct3D12.D3DRootSignatureVersion selected =
            D3D12DeviceCapabilityQuery.SelectHighestSupportedVersion(
                D3D12DeviceCapabilityQuery.RootSignatureQueryOrder,
                candidate => candidate == Silk.NET.Direct3D12.D3DRootSignatureVersion.Version12
                    ? (false, (Silk.NET.Direct3D12.D3DRootSignatureVersion)0)
                    : (true, Silk.NET.Direct3D12.D3DRootSignatureVersion.Version11),
                (Silk.NET.Direct3D12.D3DRootSignatureVersion)0);

        Assert.Equal(Silk.NET.Direct3D12.D3DRootSignatureVersion.Version11, selected);

        Silk.NET.Direct3D12.D3DRootSignatureVersion oldest =
            D3D12DeviceCapabilityQuery.SelectHighestSupportedVersion(
                D3D12DeviceCapabilityQuery.RootSignatureQueryOrder,
                candidate => candidate == Silk.NET.Direct3D12.D3DRootSignatureVersion.Version10
                    ? (true, Silk.NET.Direct3D12.D3DRootSignatureVersion.Version10)
                    : (false, (Silk.NET.Direct3D12.D3DRootSignatureVersion)0),
                (Silk.NET.Direct3D12.D3DRootSignatureVersion)0);

        Assert.Equal(Silk.NET.Direct3D12.D3DRootSignatureVersion.Version10, oldest);
    }

    [Fact]
    public void UnsupportedShaderAndRootQueriesReturnNoSupportedVersion()
    {
        Silk.NET.Direct3D12.D3DShaderModel shader = D3D12DeviceCapabilityQuery.SelectHighestSupportedVersion(
            D3D12DeviceCapabilityQuery.ShaderModelQueryOrder,
            _ => (false, Silk.NET.Direct3D12.D3DShaderModel.ShaderModelNone),
            Silk.NET.Direct3D12.D3DShaderModel.ShaderModelNone);
        Silk.NET.Direct3D12.D3DRootSignatureVersion root = D3D12DeviceCapabilityQuery.SelectHighestSupportedVersion(
            D3D12DeviceCapabilityQuery.RootSignatureQueryOrder,
            _ => (false, (Silk.NET.Direct3D12.D3DRootSignatureVersion)0),
            (Silk.NET.Direct3D12.D3DRootSignatureVersion)0);

        Assert.Equal(Silk.NET.Direct3D12.D3DShaderModel.ShaderModelNone, shader);
        Assert.Equal((Silk.NET.Direct3D12.D3DRootSignatureVersion)0, root);
    }

    [Theory]
    [InlineData(1u, 1u, true)]
    [InlineData(2u, 1u, true)]
    [InlineData(4u, 16u, true)]
    [InlineData(32u, 1u, true)]
    [InlineData(1u, 0u, false)]
    [InlineData(4u, 0u, false)]
    [InlineData(64u, 1u, false)]
    [InlineData(3u, 1u, false)]
    public void SampleCountIsAdvertisedOnlyForValidCountsWithQualityLevels(
        uint sampleCount,
        uint qualityLevels,
        bool expected)
    {
        Assert.Equal(expected, D3D12DeviceCapabilityQuery.HasSampleQualityLevels(sampleCount, qualityLevels));
    }

    [Theory]
    [InlineData(unchecked((int)0x80070057))]
    [InlineData(unchecked((int)0x887A0004))]
    public void OptionalSampleCountQueriesTreatUnsupportedPairsAsAbsent(int hresult) =>
        Assert.True(D3D12DeviceCapabilityQuery.IsOptionalSampleCountQueryUnsupported(hresult));

    [Theory]
    [InlineData(unchecked((int)0x80004005))]
    [InlineData(unchecked((int)0x8007000E))]
    [InlineData(unchecked((int)0x887A0005))]
    [InlineData(unchecked((int)0x80004001))]
    public void OptionalSampleCountQueriesPreserveUnexpectedFailures(int hresult) =>
        Assert.False(D3D12DeviceCapabilityQuery.IsOptionalSampleCountQueryUnsupported(hresult));

    [Fact]
    public void MultisampleQueriesNeverExceedTheD3D12ApiMaximum() =>
        Assert.Equal(32u, D3D12DeviceCapabilityQuery.MaxMultisampleSampleCount);
}

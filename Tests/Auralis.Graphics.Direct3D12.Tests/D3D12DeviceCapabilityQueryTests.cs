using System.Runtime.Versioning;
using Auralis.Graphics.Direct3D12.Devices;
using Auralis.Graphics.Direct3D12.Interop;
using Auralis.Graphics.Resources;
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

    [Fact]
    public void VersionedOptionalFeatureQueriesAcceptSuccessAndTreatOnlyEInvalidArgAsUnavailable()
    {
        int destination = 7;
        Assert.True(D3D12DeviceCapabilityQuery.TryCommitQueryResult(
            1, "D3D12_OPTIONS7", 9, ref destination,
            D3D12DeviceCapabilityQuery.QueryFailurePolicy.OptionalVersionedFeature));
        Assert.Equal(9, destination);

        Assert.False(D3D12DeviceCapabilityQuery.TryCommitQueryResult(
            unchecked((int)0x80070057), "D3D12_OPTIONS7", 11, ref destination,
            D3D12DeviceCapabilityQuery.QueryFailurePolicy.OptionalVersionedFeature));
        Assert.Equal(9, destination);
    }

    [Fact]
    public void StrictFeatureQueriesDoNotHideEInvalidArg()
    {
        int destination = 4;
        D3D12NativeException exception = Assert.Throws<D3D12NativeException>(() =>
            D3D12DeviceCapabilityQuery.TryCommitQueryResult(
                unchecked((int)0x80070057),
                "ID3D12Device::CheckFeatureSupport(GPU_VIRTUAL_ADDRESS_SUPPORT)",
                8, ref destination, D3D12DeviceCapabilityQuery.QueryFailurePolicy.Strict));

        Assert.Equal(unchecked((int)0x80070057), exception.HResultCode);
        Assert.Equal("ID3D12Device::CheckFeatureSupport(GPU_VIRTUAL_ADDRESS_SUPPORT)", exception.Operation);
        Assert.Equal(4, destination);
    }

    [Theory]
    [InlineData(unchecked((int)0x80070057))]
    [InlineData(unchecked((int)0x80004005))]
    [InlineData(unchecked((int)0x8007000E))]
    public void OptionalVersionedFeatureQueriesPreserveUnexpectedFailures(int hresult)
    {
        int destination = 4;
        D3D12NativeException exception = Assert.Throws<D3D12NativeException>(() =>
            D3D12DeviceCapabilityQuery.TryCommitQueryResult(
                hresult, "ID3D12Device::CheckFeatureSupport(D3D12_OPTIONS5)",
                8, ref destination, D3D12DeviceCapabilityQuery.QueryFailurePolicy.OptionalVersionedFeature));

        Assert.Equal(hresult, exception.HResultCode);
        Assert.Equal(4, destination);
    }

    [Fact]
    public void ShaderAndRootSignatureVersionCandidatesMayAdvanceOnEInvalidArgOnly()
    {
        int destination = 4;
        Assert.False(D3D12DeviceCapabilityQuery.TryCommitQueryResult(
            unchecked((int)0x80070057), "SHADER_MODEL candidate", 8,
            ref destination, D3D12DeviceCapabilityQuery.QueryFailurePolicy.VersionCandidate));
        Assert.Equal(4, destination);

        Assert.Throws<D3D12NativeException>(() =>
            D3D12DeviceCapabilityQuery.TryCommitQueryResult(
                unchecked((int)0x80004005), "ROOT_SIGNATURE candidate", 8,
                ref destination, D3D12DeviceCapabilityQuery.QueryFailurePolicy.VersionCandidate));
    }

    [Theory]
    [InlineData(unchecked((int)0x887A0004), true)]
    [InlineData(unchecked((int)0x80070057), false)]
    [InlineData(unchecked((int)0x80004005), false)]
    [InlineData(unchecked((int)0x8007000E), false)]
    public void QueueCreationOnlyTreatsDxgiErrorUnsupportedAsUnavailable(int hresult, bool expected) =>
        Assert.Equal(expected, D3D12DeviceCapabilityQuery.IsQueueCreationUnsupported(hresult));

    [Fact]
    public void MultisampleQualityQueryUsesOnlyValidCountsAndZeroQualityMeansUnsupported()
    {
        List<uint> requested = [];
        GraphicsSampleCountFlags supported = D3D12DeviceCapabilityQuery.QuerySampleCounts(
            count =>
            {
                requested.Add(count);
                return (0, count is 1 or 4 or 32 ? 1u : 0u);
            },
            "R16G16B16A16_FLOAT");

        Assert.Equal(new uint[] { 1, 2, 4, 8, 16, 32 }, requested);
        Assert.Equal(
            GraphicsSampleCountFlags.One | GraphicsSampleCountFlags.Four | GraphicsSampleCountFlags.ThirtyTwo,
            supported);
    }

    [Theory]
    [InlineData(unchecked((int)0x80070057))]
    [InlineData(unchecked((int)0x887A0004))]
    [InlineData(unchecked((int)0x80004005))]
    [InlineData(unchecked((int)0x8007000E))]
    public void MultisampleQualityQueryPreservesAllFailedHresults(int hresult)
    {
        D3D12NativeException exception = Assert.Throws<D3D12NativeException>(() =>
            D3D12DeviceCapabilityQuery.QuerySampleCounts(
                _ => (hresult, 0), "R32_FLOAT"));

        Assert.Equal(hresult, exception.HResultCode);
        Assert.Contains("MULTISAMPLE_QUALITY_LEVELS", exception.Operation);
    }

    [Fact]
    public void MultisampleQueriesNeverExceedTheD3D12ApiMaximum() =>
        Assert.Equal(32u, D3D12DeviceCapabilityQuery.MaxMultisampleSampleCount);
}

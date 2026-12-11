using System.Runtime.Versioning;
using Auralis.Graphics.Direct3D12.Devices;
using Xunit;

namespace Auralis.Graphics.Direct3D12.Tests;

[SupportedOSPlatform("windows10.0.10240")]
public sealed class D3D12DeviceCapabilityQueryTests
{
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

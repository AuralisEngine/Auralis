using Auralis.Graphics.Direct3D12.Devices;
using Auralis.Graphics.Direct3D12.Interop;
using Xunit;

namespace Auralis.Graphics.Direct3D12.Tests;

public sealed class D3D12AdapterSupportProbeTests
{
    [Theory]
    [InlineData(0)] // S_OK
    [InlineData(1)] // S_FALSE, the documented null-output success result
    [InlineData(2)] // other non-negative success status
    public void NonNegativeProbeResultsAreSupported(int hresult)
    {
        Assert.True(D3D12AdapterSupportProbe.IsSupported(
            hresult, "D3D12CreateDevice support probe"));
    }

    [Fact]
    public void DxgiErrorUnsupportedMeansAdapterDoesNotSupportRequestedFeatureLevel()
    {
        Assert.False(D3D12AdapterSupportProbe.IsSupported(
            unchecked((int)0x887A0004), "D3D12CreateDevice support probe"));
    }

    [Theory]
    [InlineData(unchecked((int)0x80070057))] // E_INVALIDARG
    [InlineData(unchecked((int)0x80004002))] // E_NOINTERFACE
    [InlineData(unchecked((int)0x80004005))] // E_FAIL
    [InlineData(unchecked((int)0x8007000E))] // E_OUTOFMEMORY
    public void UnexpectedFailuresPreserveOperationAndHResult(int hresult)
    {
        const string operation = "D3D12CreateDevice support probe for DXGI adapter 0";

        D3D12NativeException exception = Assert.Throws<D3D12NativeException>(
            () => D3D12AdapterSupportProbe.IsSupported(hresult, operation));

        Assert.Equal(operation, exception.Operation);
        Assert.Equal(hresult, exception.HResultCode);
        Assert.Contains($"0x{unchecked((uint)hresult):X8}", exception.Message);
    }
}

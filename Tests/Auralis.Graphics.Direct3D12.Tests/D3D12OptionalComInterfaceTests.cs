using Auralis.Graphics.Abstractions;
using Auralis.Graphics.Direct3D12.Devices;
using Auralis.Graphics.Direct3D12.Interop;
using Xunit;

namespace Auralis.Graphics.Direct3D12.Tests;

public sealed class D3D12OptionalComInterfaceTests
{
    private const string Operation = "IDXGIFactory1::QueryInterface(IDXGIFactory4)";

    [Fact]
    public void ENoInterfaceWithNonNullOutputReleasesTheOutputAndReturnsAbsence()
    {
        const nint output = (nint)0xF401;
        List<nint> released = [];

        nint result = D3D12OptionalComInterface.Resolve(
            unchecked((int)0x80004002), output, Operation, released.Add);

        Assert.Equal(0, result);
        Assert.Equal(new[] { output }, released);
    }

    [Fact]
    public void ENoInterfaceWithoutOutputReturnsAbsenceWithoutRelease()
    {
        List<nint> released = [];

        nint result = D3D12OptionalComInterface.Resolve(
            unchecked((int)0x80004002), 0, Operation, released.Add);

        Assert.Equal(0, result);
        Assert.Empty(released);
    }

    [Fact]
    public void UnexpectedFailureWithNonNullOutputReleasesAndPreservesNativeFailure()
    {
        const nint output = (nint)0xF402;
        const int hresult = unchecked((int)0x80004005);
        List<nint> released = [];

        D3D12NativeException exception = Assert.Throws<D3D12NativeException>(() =>
            D3D12OptionalComInterface.Resolve(hresult, output, Operation, released.Add));

        Assert.Equal(new[] { output }, released);
        Assert.Equal(Operation, exception.Operation);
        Assert.Equal(hresult, exception.HResultCode);
    }

    [Fact]
    public void SuccessfulQueryInterfaceWithNullOutputIsRejected()
    {
        List<nint> released = [];

        GraphicsException exception = Assert.Throws<GraphicsException>(() =>
            D3D12OptionalComInterface.Resolve(0, 0, Operation, released.Add));

        Assert.Contains(Operation, exception.Message);
        Assert.Empty(released);
    }

    [Fact]
    public void SuccessfulQueryInterfaceTransfersTheOutputWithoutReleasingIt()
    {
        const nint output = (nint)0xF403;
        List<nint> released = [];

        nint result = D3D12OptionalComInterface.Resolve(0, output, Operation, released.Add);

        Assert.Equal(output, result);
        Assert.Empty(released);
    }
}

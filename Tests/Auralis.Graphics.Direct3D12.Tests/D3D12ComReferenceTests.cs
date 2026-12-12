using Auralis.Graphics.Direct3D12.Devices;
using Xunit;

namespace Auralis.Graphics.Direct3D12.Tests;

public sealed class D3D12ComReferenceTests
{
    [Fact]
    public void RejectedHardwareAdapterReferenceIsReleasedExactlyOnce() =>
        AssertSingleRelease((nint)0x1234);

    [Fact]
    public void RejectedWarpAdapterReferenceIsReleasedExactlyOnce() =>
        AssertSingleRelease((nint)0x5678);

    [Fact]
    public void FailedNativeCallWithNonNullOutputStillReleasesTheReference() =>
        AssertSingleRelease((nint)0x1111);

    [Fact]
    public void DetachTransfersOwnershipWithoutReleasingTheReference()
    {
        List<nint> releases = [];
        D3D12ComReference reference = new((nint)0x2222, releases.Add);
        nint transferred = reference.Detach();
        reference.Dispose();
        Assert.Equal((nint)0x2222, transferred);
        Assert.Empty(releases);
    }

    [Fact]
    public void RepeatedDisposalReleasesTheReferenceOnlyOnce() =>
        AssertSingleRelease((nint)0x3333, disposeTwice: true);

    [Fact]
    public void ExceptionDuringMetadataMappingReleasesTheReference()
    {
        List<nint> releases = [];
        Assert.Throws<InvalidOperationException>(() => ThrowWhileOwned((nint)0x4444, releases.Add));
        Assert.Equal(new[] { (nint)0x4444 }, releases);
    }

    [Fact]
    public void CancellationDuringReacquisitionReleasesTheReference()
    {
        List<nint> releases = [];
        Assert.Throws<OperationCanceledException>(() => CancelWhileOwned((nint)0x5555, releases.Add));
        Assert.Equal(new[] { (nint)0x5555 }, releases);
    }

    private static void AssertSingleRelease(nint pointer, bool disposeTwice = false)
    {
        List<nint> releases = [];
        D3D12ComReference reference = new(pointer, releases.Add);
        reference.Dispose();
        if (disposeTwice)
            reference.Dispose();
        Assert.Equal(new[] { pointer }, releases);
    }

    private static void ThrowWhileOwned(nint pointer, Action<nint> release)
    {
        using D3D12ComReference reference = new(pointer, release);
        throw new InvalidOperationException("Simulated metadata mapping failure.");
    }

    private static void CancelWhileOwned(nint pointer, Action<nint> release)
    {
        using D3D12ComReference reference = new(pointer, release);
        throw new OperationCanceledException();
    }
}

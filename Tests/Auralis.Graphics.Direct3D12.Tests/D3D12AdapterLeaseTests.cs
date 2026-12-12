using Auralis.Graphics.Direct3D12.Devices;
using Xunit;

namespace Auralis.Graphics.Direct3D12.Tests;

public sealed class D3D12AdapterLeaseTests
{
    [Fact]
    public void RepeatedDisposalReleasesAdapterAndLoaderExactlyOnce()
    {
        int releaseCount = 0;
        int loaderDisposeCount = 0;
        D3D12AdapterLease lease = new(
            (nint)0x1234,
            _ => Interlocked.Increment(ref releaseCount),
            () => Interlocked.Increment(ref loaderDisposeCount));

        lease.Dispose();
        lease.Dispose();

        Assert.Equal(1, releaseCount);
        Assert.Equal(1, loaderDisposeCount);
    }

    [Fact]
    public void ConcurrentDisposalReleasesAdapterAndLoaderExactlyOnce()
    {
        int releaseCount = 0;
        int loaderDisposeCount = 0;
        D3D12AdapterLease lease = new(
            (nint)0x2345,
            _ => Interlocked.Increment(ref releaseCount),
            () => Interlocked.Increment(ref loaderDisposeCount));

        Parallel.For(0, 16, _ => lease.Dispose());

        Assert.Equal(1, releaseCount);
        Assert.Equal(1, loaderDisposeCount);
    }

    [Fact]
    public void AdapterPointerIsInvalidatedBeforeReleaseCallbackRuns()
    {
        int releaseCount = 0;
        int loaderDisposeCount = 0;
        D3D12AdapterLease? lease = null;
        lease = new D3D12AdapterLease(
            (nint)0x3456,
            _ =>
            {
                Interlocked.Increment(ref releaseCount);
                lease!.Dispose();
            },
            () => Interlocked.Increment(ref loaderDisposeCount));

        lease.Dispose();

        Assert.Equal(1, releaseCount);
        Assert.Equal(1, loaderDisposeCount);
    }

    [Fact]
    public async Task DisposalWaitsForAnAdapterOperationToFinishBeforeReleasingItsPointer()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        const nint adapterPointer = (nint)0x5678;
        int releaseCount = 0;
        int loaderDisposeCount = 0;
        using ManualResetEventSlim operationEntered = new();
        using ManualResetEventSlim allowOperationToFinish = new();
        D3D12AdapterLease lease = new(
            adapterPointer,
            _ => Interlocked.Increment(ref releaseCount),
            () => Interlocked.Increment(ref loaderDisposeCount));

        Task<nint> operation = Task.Factory.StartNew(
            () => lease.ExecuteWithAdapter(pointer =>
            {
                operationEntered.Set();
                allowOperationToFinish.Wait(cancellationToken);
                return pointer;
            }),
            cancellationToken,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

        Assert.True(operationEntered.Wait(TimeSpan.FromSeconds(5), cancellationToken));
        Task disposal = Task.Factory.StartNew(
            lease.Dispose,
            cancellationToken,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

        Task completed = await Task.WhenAny(disposal, Task.Delay(100, cancellationToken));
        Assert.NotSame(disposal, completed);
        Assert.Equal(0, Volatile.Read(ref releaseCount));

        allowOperationToFinish.Set();
        Assert.Equal(adapterPointer, await operation);
        await disposal;

        Assert.Equal(1, releaseCount);
        Assert.Equal(1, loaderDisposeCount);
        Assert.Throws<ObjectDisposedException>(() => lease.ExecuteWithAdapter(pointer => pointer));
    }

    [Fact]
    public void LoaderIsDisposedEvenWhenAdapterReleaseCallbackThrows()
    {
        int releaseCount = 0;
        int loaderDisposeCount = 0;
        D3D12AdapterLease lease = new(
            (nint)0x4567,
            _ =>
            {
                Interlocked.Increment(ref releaseCount);
                throw new InvalidOperationException("Simulated COM Release failure.");
            },
            () => Interlocked.Increment(ref loaderDisposeCount));

        Assert.Throws<InvalidOperationException>(lease.Dispose);
        lease.Dispose();

        Assert.Equal(1, releaseCount);
        Assert.Equal(1, loaderDisposeCount);
    }
}

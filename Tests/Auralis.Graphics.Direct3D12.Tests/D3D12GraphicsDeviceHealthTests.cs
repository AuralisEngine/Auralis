using System.Runtime.Versioning;
using Auralis.Graphics.Abstractions;
using Auralis.Graphics.Direct3D12.Devices;
using Auralis.Graphics.Devices;
using Xunit;

namespace Auralis.Graphics.Direct3D12.Tests;

/// <summary>
/// Managed tests for the lifecycle state machine. The numeric handle below is an opaque test token
/// passed to FakeNativeApi; it is never cast to a COM pointer or dereferenced.
/// </summary>
[SupportedOSPlatform("windows10.0.10240")]
public sealed class D3D12GraphicsDeviceHealthTests
{
    private static readonly nint DeviceToken = (nint)0xD312;

    [Fact]
    public void DeviceRemovalPreservesHresultAndMovesOperationalLostDisposedOnce()
    {
        const int deviceRemoved = unchecked((int)0x887A0005);
        FakeNativeApi native = new(() => deviceRemoved);
        FakeLoader loader = new(native.Operations);
        D3D12GraphicsDevice device = CreateDevice(native, loader);
        List<GraphicsDeviceStatus> transitions = [];
        device.StatusChanged += transitions.Add;

        Assert.Equal(GraphicsDeviceStatus.Lost, device.Status);
        string failureReason = Assert.IsType<string>(device.FailureReason);
        Assert.Contains("0x887A0005", failureReason);
        Assert.Throws<GraphicsDeviceLostException>(device.ThrowIfUnavailable);

        device.Dispose();
        device.Dispose();

        Assert.Equal(
            new[] { GraphicsDeviceStatus.Lost, GraphicsDeviceStatus.Disposed },
            transitions);
        Assert.Equal(1, native.GetCalls);
        Assert.Equal(1, native.ReleaseCalls);
        Assert.Equal(1, loader.DisposeCalls);
        Assert.Equal(new[] { "native-release", "loader-dispose" }, native.Operations);
        Assert.Equal(failureReason, device.FailureReason);
        Assert.Equal(GraphicsDeviceStatus.Disposed, device.Status);
        Assert.Equal(1, native.GetCalls);
    }

    [Fact]
    public async Task DisposalWaitsForAnInFlightHealthPollBeforeReleasingTheDevice()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        using ManualResetEventSlim pollEntered = new();
        using ManualResetEventSlim allowPollToFinish = new();
        FakeNativeApi native = new(() =>
        {
            pollEntered.Set();
            allowPollToFinish.Wait(cancellationToken);
            return 0;
        });
        FakeLoader loader = new(native.Operations);
        D3D12GraphicsDevice device = CreateDevice(native, loader);

        Task<GraphicsDeviceStatus> poll = Task.Run(() => device.Status, cancellationToken);
        Assert.True(pollEntered.Wait(TimeSpan.FromSeconds(5), cancellationToken));

        Task dispose = Task.Run(device.Dispose, cancellationToken);
        Assert.False(dispose.IsCompleted);
        Assert.Equal(0, native.ReleaseCalls);

        allowPollToFinish.Set();
        // The status read may observe Disposed if the waiting disposer acquires the lock
        // immediately after the native poll returns. The invariant is that native release waits
        // for the query to exit, not that a racing getter must return the earlier state.
        _ = await poll;
        await dispose;

        Assert.Equal(GraphicsDeviceStatus.Disposed, device.Status);
        Assert.Equal(1, native.GetCalls);
        Assert.Equal(1, native.ReleaseCalls);
        Assert.Equal(1, loader.DisposeCalls);
        Assert.Equal(new[] { "native-release", "loader-dispose" }, native.Operations);
    }

    [Fact]
    public void ReentrantDisposeFromLostCallbackQueuesDisposedAfterLost()
    {
        FakeNativeApi native = new(() => unchecked((int)0x887A0005));
        FakeLoader loader = new(native.Operations);
        int reportedSubscriberExceptions = 0;
        D3D12GraphicsDevice device = CreateDevice(
            native, loader, _ => Interlocked.Increment(ref reportedSubscriberExceptions));
        List<GraphicsDeviceStatus> transitions = [];

        device.StatusChanged += _ => throw new InvalidOperationException("First observer failed.");
        device.StatusChanged += transitions.Add;
        device.StatusChanged += status =>
        {
            if (status == GraphicsDeviceStatus.Lost)
                device.Dispose();
        };

        // The Lost callback disposes reentrantly, so the Status getter observes the final state
        // after PollDeviceHealth has drained both queued transitions.
        Assert.Equal(GraphicsDeviceStatus.Disposed, device.Status);

        Assert.Equal(
            new[] { GraphicsDeviceStatus.Lost, GraphicsDeviceStatus.Disposed },
            transitions);
        Assert.Equal(2, reportedSubscriberExceptions);
        Assert.Equal(1, native.GetCalls);
        Assert.Equal(1, native.ReleaseCalls);
        Assert.Equal(1, loader.DisposeCalls);
    }

    [Fact]
    public void ThrowingSubscriberCannotStopLaterSubscribersOrInterruptDisposal()
    {
        FakeNativeApi native = new(() => 0);
        FakeLoader loader = new(native.Operations);
        int diagnosticCount = 0;
        int laterSubscriberCount = 0;
        D3D12GraphicsDevice device = CreateDevice(native, loader, _ => diagnosticCount++);

        device.StatusChanged += _ => throw new InvalidOperationException("Observer exception.");
        device.StatusChanged += _ => laterSubscriberCount++;

        Exception? disposeException = Record.Exception(device.Dispose);

        Assert.Null(disposeException);
        Assert.Equal(1, diagnosticCount);
        Assert.Equal(1, laterSubscriberCount);
        Assert.Equal(0, native.GetCalls);
        Assert.Equal(1, native.ReleaseCalls);
        Assert.Equal(1, loader.DisposeCalls);
        Assert.Equal(new[] { "native-release", "loader-dispose" }, native.Operations);
    }

    [Fact]
    public async Task ConcurrentRepeatedDisposeReleasesNativeDeviceAndLoaderExactlyOnce()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        FakeNativeApi native = new(() => 0);
        FakeLoader loader = new(native.Operations);
        D3D12GraphicsDevice device = CreateDevice(native, loader);

        await Task.WhenAll(
            Task.Run(device.Dispose, cancellationToken),
            Task.Run(device.Dispose, cancellationToken),
            Task.Run(device.Dispose, cancellationToken),
            Task.Run(device.Dispose, cancellationToken));

        Assert.Equal(0, native.GetCalls);
        Assert.Equal(1, native.ReleaseCalls);
        Assert.Equal(1, loader.DisposeCalls);
        Assert.Equal(new[] { "native-release", "loader-dispose" }, native.Operations);
    }

    [Fact]
    public void DisposedDeviceNeverCallsNativeHealthApiAgain()
    {
        FakeNativeApi native = new(() => 0);
        FakeLoader loader = new(native.Operations);
        D3D12GraphicsDevice device = CreateDevice(native, loader);

        device.Dispose();

        Assert.Equal(GraphicsDeviceStatus.Disposed, device.Status);
        Assert.Null(device.FailureReason);
        Assert.Throws<ObjectDisposedException>(device.ThrowIfUnavailable);
        Assert.Equal(0, native.GetCalls);
        Assert.Equal(1, native.ReleaseCalls);
        Assert.Equal(1, loader.DisposeCalls);
    }

    [Fact]
    public void D3D12SupportedAndEnabledFeaturesReflectQueriedSnapshotWithoutGlobalEnableStep()
    {
        GraphicsFeature queried = GraphicsFeature.MultiViewport | GraphicsFeature.RayTracing;
        GraphicsDeviceCapabilities capabilities = new(
            new GraphicsFeatureSet(queried),
            GraphicsQueueCapabilities.Graphics,
            default,
            ReadOnlySpan<GraphicsFormatCapabilities>.Empty);

        FakeNativeApi native = new(() => 0);
        FakeLoader loader = new(native.Operations);
        D3D12GraphicsDevice device = new(
            loader,
            native,
            DeviceToken,
            default,
            default,
            capabilities,
            GraphicsFeature.None);

        Assert.Equal(GraphicsFeature.None, device.RequestedFeatures);
        Assert.Equal(queried, device.SupportedFeatures);
        Assert.Equal(queried, device.EnabledFeatures);
        device.Dispose();
        Assert.Equal(1, native.ReleaseCalls);
        Assert.Equal(1, loader.DisposeCalls);
    }

    private static D3D12GraphicsDevice CreateDevice(
        FakeNativeApi native,
        FakeLoader loader,
        Action<Exception>? exceptionSink = null)
    {
        GraphicsDeviceCapabilities capabilities = new(
            new GraphicsFeatureSet(GraphicsFeature.None),
            GraphicsQueueCapabilities.Graphics,
            default,
            ReadOnlySpan<GraphicsFormatCapabilities>.Empty);

        return new D3D12GraphicsDevice(
            loader,
            native,
            DeviceToken,
            default,
            default,
            capabilities,
            GraphicsFeature.None,
            exceptionSink);
    }

    private sealed class FakeNativeApi(Func<int> getDeviceRemovedReason) : ID3D12DeviceHealthApi
    {
        private int _getCalls;
        private int _releaseCalls;

        internal List<string> Operations { get; } = [];
        internal int GetCalls => Volatile.Read(ref _getCalls);
        internal int ReleaseCalls => Volatile.Read(ref _releaseCalls);

        public int GetDeviceRemovedReason(nint device)
        {
            Assert.Equal(DeviceToken, device);
            Interlocked.Increment(ref _getCalls);
            return getDeviceRemovedReason();
        }

        public void ReleaseDevice(nint device)
        {
            Assert.Equal(DeviceToken, device);
            Interlocked.Increment(ref _releaseCalls);
            lock (Operations)
                Operations.Add("native-release");
        }
    }

    private sealed class FakeLoader(List<string> operations) : IDisposable
    {
        private int _disposeCalls;
        internal int DisposeCalls => Volatile.Read(ref _disposeCalls);

        public void Dispose()
        {
            Interlocked.Increment(ref _disposeCalls);
            lock (operations)
                operations.Add("loader-dispose");
        }
    }
}

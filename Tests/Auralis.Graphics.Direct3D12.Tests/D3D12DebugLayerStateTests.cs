using System.Collections.Concurrent;
using Auralis.Graphics.Abstractions;
using Auralis.Graphics.Devices;
using Auralis.Graphics.Direct3D12.Devices;
using Auralis.Graphics.Direct3D12.Interop;
using Silk.NET.Direct3D12;
using Xunit;

namespace Auralis.Graphics.Direct3D12.Tests;

public sealed class D3D12DebugLayerStateTests
{
    [Fact]
    public void RepeatedIdenticalConfigurationIsIdempotentAndReleasesInterface()
    {
        D3D12DebugLayerState state = new();
        FakeDebugApi api = new();

        state.Configure(api, GraphicsDebugOptions.EnableDebugLayer);
        state.Configure(api, GraphicsDebugOptions.EnableDebugLayer);

        Assert.Equal(1, api.DebugInterfaceRequests);
        Assert.Equal(1, api.EnableDebugCalls);
        Assert.Equal(new[] { api.DebugPointer }, api.ReleasedPointers.ToArray());
    }

    [Fact]
    public void DebugAndGpuValidationAreConfiguredBeforeDeviceCreation()
    {
        D3D12DebugLayerState state = new();
        FakeDebugApi api = new();

        state.Configure(api, GraphicsDebugOptions.EnableGpuBasedValidation);

        Assert.Equal(1, api.DebugInterfaceRequests);
        Assert.Equal(1, api.GpuInterfaceRequests);
        Assert.Equal(1, api.EnableDebugCalls);
        Assert.Equal(1, api.EnableGpuValidationCalls);
        Assert.Equal(2, api.ReleasedPointers.Count);
    }

    [Fact]
    public void LateNewConfigurationIsRejectedButAlreadyEnabledConfigurationRemainsIdempotent()
    {
        D3D12DebugLayerState state = new();
        FakeDebugApi api = new();
        state.Configure(api, GraphicsDebugOptions.EnableDebugLayer);
        _ = state.CreateDevice(api, GraphicsDebugOptions.EnableDebugLayer, () => (nint)0x1234);

        state.Configure(api, GraphicsDebugOptions.EnableDebugLayer);
        GraphicsException exception = Assert.Throws<GraphicsException>(
            () => state.Configure(api, GraphicsDebugOptions.EnableGpuBasedValidation));

        Assert.Contains("after a Direct3D 12 logical device", exception.Message);
        Assert.Equal(1, api.DebugInterfaceRequests);
        Assert.Equal(0, api.GpuInterfaceRequests);
    }

    [Fact]
    public void MissingDebugInterfacePreservesOperationAndHResult()
    {
        D3D12DebugLayerState state = new();
        FakeDebugApi api = new() { DebugResult = unchecked((int)0x80004002) };

        D3D12NativeException exception = Assert.Throws<D3D12NativeException>(
            () => state.Configure(api, GraphicsDebugOptions.EnableDebugLayer));

        Assert.Contains("D3D12.GetDebugInterface(ID3D12Debug)", exception.Operation);
        Assert.Equal(unchecked((int)0x80004002), exception.HResultCode);
        Assert.Contains("80004002", exception.Message);
        Assert.Equal(new[] { api.DebugPointer }, api.ReleasedPointers.ToArray());
    }

    [Fact]
    public void UnavailableGpuValidationKeepsSuccessfulDebugLayerSetupAndCleansUp()
    {
        D3D12DebugLayerState state = new();
        FakeDebugApi api = new() { GpuResult = unchecked((int)0x80004002) };

        D3D12NativeException exception = Assert.Throws<D3D12NativeException>(
            () => state.Configure(api, GraphicsDebugOptions.EnableGpuBasedValidation));

        Assert.Contains("ID3D12Debug1", exception.Operation);
        Assert.Equal(1, api.EnableDebugCalls);
        Assert.Equal(0, api.EnableGpuValidationCalls);
        Assert.Equal(new[] { api.DebugPointer, api.GpuPointer }, api.ReleasedPointers.ToArray());

        api.GpuResult = 0;
        state.Configure(api, GraphicsDebugOptions.EnableGpuBasedValidation);

        Assert.Equal(1, api.EnableDebugCalls);
        Assert.Equal(1, api.EnableGpuValidationCalls);
        Assert.Equal(3, api.ReleasedPointers.Count);
    }

    [Fact]
    public void FailedEnableReleasesInterfaceAndCanBeRetriedBeforeDeviceCreation()
    {
        D3D12DebugLayerState state = new();
        FakeDebugApi api = new() { ThrowOnEnableDebug = true };

        Assert.Throws<InvalidOperationException>(
            () => state.Configure(api, GraphicsDebugOptions.EnableDebugLayer));
        Assert.Equal(new[] { api.DebugPointer }, api.ReleasedPointers.ToArray());

        api.ThrowOnEnableDebug = false;
        state.Configure(api, GraphicsDebugOptions.EnableDebugLayer);
        Assert.Equal(2, api.DebugInterfaceRequests);
        Assert.Equal(2, api.ReleasedPointers.Count);
    }

    [Fact]
    public void FailedDeviceCreationDoesNotMarkDebugConfigurationAsLate()
    {
        D3D12DebugLayerState state = new();
        FakeDebugApi api = new();

        Assert.Throws<InvalidOperationException>(
            () => state.CreateDevice(api, GraphicsDebugOptions.None, () => throw new InvalidOperationException()));

        state.Configure(api, GraphicsDebugOptions.EnableDebugLayer);
        Assert.Equal(1, api.EnableDebugCalls);
    }

    [Fact]
    public void ConcurrentIdenticalConfigurationInitializesDebugLayerOnce()
    {
        D3D12DebugLayerState state = new();
        FakeDebugApi api = new();

        Parallel.For(0, 16, _ => state.Configure(api, GraphicsDebugOptions.EnableDebugLayer));

        Assert.Equal(1, api.DebugInterfaceRequests);
        Assert.Equal(1, api.EnableDebugCalls);
        Assert.Single(api.ReleasedPointers);
    }

    [Fact]
    public async Task ConcurrentDeviceCreationsAreSerializedAfterOneProcessWideDebugInitialization()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        D3D12DebugLayerState state = new();
        FakeDebugApi api = new();
        using ManualResetEventSlim firstCreationEntered = new();
        using ManualResetEventSlim allowFirstCreationToFinish = new();
        int deviceCreations = 0;

        Task<nint> first = Task.Factory.StartNew(
            () => state.CreateDevice(api, GraphicsDebugOptions.EnableDebugLayer, () =>
            {
                Interlocked.Increment(ref deviceCreations);
                firstCreationEntered.Set();
                allowFirstCreationToFinish.Wait(cancellationToken);
                return (nint)0x1111;
            }),
            cancellationToken,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

        Assert.True(firstCreationEntered.Wait(TimeSpan.FromSeconds(5), cancellationToken));
        Task<nint> second = Task.Factory.StartNew(
            () => state.CreateDevice(api, GraphicsDebugOptions.EnableDebugLayer, () =>
            {
                Interlocked.Increment(ref deviceCreations);
                return (nint)0x2222;
            }),
            cancellationToken,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

        Task completed = await Task.WhenAny(second, Task.Delay(100, cancellationToken));
        Assert.NotSame(second, completed);
        Assert.Equal(1, Volatile.Read(ref deviceCreations));

        allowFirstCreationToFinish.Set();
        Assert.Equal((nint)0x1111, await first);
        Assert.Equal((nint)0x2222, await second);

        Assert.Equal(2, Volatile.Read(ref deviceCreations));
        Assert.Equal(1, api.DebugInterfaceRequests);
        Assert.Equal(1, api.EnableDebugCalls);
        Assert.Single(api.ReleasedPointers);
    }

    [Fact]
    public async Task ConcurrentFirstDeviceCreationAndDebugConfigurationAreSerialized()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        D3D12DebugLayerState state = new();
        FakeDebugApi api = new();
        using ManualResetEventSlim deviceCreationEntered = new();
        using ManualResetEventSlim allowDeviceCreationToFinish = new();
        using ManualResetEventSlim configurationAttempted = new();

        Task<nint> creation = Task.Factory.StartNew(
            () => state.CreateDevice(api, GraphicsDebugOptions.None, () =>
            {
                deviceCreationEntered.Set();
                allowDeviceCreationToFinish.Wait(cancellationToken);
                return (nint)0x1234;
            }),
            cancellationToken,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

        Assert.True(deviceCreationEntered.Wait(TimeSpan.FromSeconds(5), cancellationToken));
        Task<Exception?> configuration = Task.Factory.StartNew(
            () =>
            {
                configurationAttempted.Set();
                return Record.Exception(() => state.Configure(api, GraphicsDebugOptions.EnableDebugLayer));
            },
            cancellationToken,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

        Assert.True(configurationAttempted.Wait(TimeSpan.FromSeconds(5), cancellationToken));
        Task completed = await Task.WhenAny(configuration, Task.Delay(100, cancellationToken));
        Assert.NotSame(configuration, completed);

        allowDeviceCreationToFinish.Set();
        Assert.Equal((nint)0x1234, await creation);
        GraphicsException exception = Assert.IsType<GraphicsException>(await configuration);

        Assert.Contains("after a Direct3D 12 logical device", exception.Message);
        Assert.Equal(0, api.DebugInterfaceRequests);
        Assert.Equal(0, api.EnableDebugCalls);
    }

    private sealed class FakeDebugApi : ID3D12DebugLayerApi
    {
        private int _debugRequests;
        private int _gpuRequests;
        private int _debugEnables;
        private int _gpuEnables;

        internal int DebugResult { get; set; }
        internal int GpuResult { get; set; }
        internal nint DebugPointer { get; } = (nint)0x1000;
        internal nint GpuPointer { get; } = (nint)0x2000;
        internal bool ThrowOnEnableDebug { get; set; }
        internal int DebugInterfaceRequests => Volatile.Read(ref _debugRequests);
        internal int GpuInterfaceRequests => Volatile.Read(ref _gpuRequests);
        internal int EnableDebugCalls => Volatile.Read(ref _debugEnables);
        internal int EnableGpuValidationCalls => Volatile.Read(ref _gpuEnables);
        internal ConcurrentQueue<nint> ReleasedPointers { get; } = new();

        public int GetDebugInterface(Guid iid, out nint pointer)
        {
            if (iid == ID3D12Debug.Guid)
            {
                Interlocked.Increment(ref _debugRequests);
                pointer = DebugPointer;
                return DebugResult;
            }

            Interlocked.Increment(ref _gpuRequests);
            pointer = GpuPointer;
            return GpuResult;
        }

        public void EnableDebugLayer(nint pointer)
        {
            if (ThrowOnEnableDebug)
                throw new InvalidOperationException("Simulated EnableDebugLayer failure.");
            Interlocked.Increment(ref _debugEnables);
        }

        public void EnableGpuBasedValidation(nint pointer) =>
            Interlocked.Increment(ref _gpuEnables);

        public void Release(nint pointer) => ReleasedPointers.Enqueue(pointer);
    }
}

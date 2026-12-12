using Auralis.Graphics.Abstractions;
using Auralis.Graphics.Direct3D12.Devices;
using Auralis.Graphics.Direct3D12.Interop;
using Silk.NET.DXGI;
using Xunit;

namespace Auralis.Graphics.Direct3D12.Tests;

public sealed class D3D12AdapterEnumerationFlowTests
{
    private const int NotFound = unchecked((int)0x887A0002);
    private const int Unsupported = unchecked((int)0x887A0004);
    private const int EFail = unchecked((int)0x80004005);

    [Fact]
    public void NonD3D12HardwareAdapterIsReleasedAndSuccessfulEnumerationTerminates()
    {
        FakeNativeApi native = new() { HasWarp = true, WarpResult = (NotFound, 0) };
        native.AddHardware(0, (0, (nint)0x1010));
        native.AddHardware(1, (NotFound, 0));
        native.Describe(0x1010, Descriptor("Unsupported hardware", 1));
        native.Supported.Add(0x1010, false);

        using D3D12AdapterEnumerationOperations operations = native.CreateOperations();
        ReadOnlyMemory<GraphicsAdapterInfo> result =
            D3D12AdapterEnumerationFlow.Enumerate(operations, CancellationToken.None);

        Assert.Empty(result.ToArray());
        operations.Dispose();
        native.AssertReleasedExactlyOnce(0x1010);
        Assert.Equal(1, native.FactoryReleaseCount);
        Assert.Equal(1, native.OptionalInterfaceReleaseCount);
    }

    [Fact]
    public void NonmatchingHardwareAndNonmatchingWarpAreReleasedAndAdapterNotFoundIsReported()
    {
        FakeNativeApi native = new() { HasWarp = true };
        native.AddHardware(0, (0, (nint)0x2020));
        native.AddHardware(1, (NotFound, 0));
        native.WarpResult = (0, (nint)0x3030);
        native.Describe(0x2020, Descriptor("Hardware", 2));
        native.Describe(0x3030, Descriptor("Software renderer", 3, (uint)AdapterFlag.Software));
        GraphicsAdapterId missing = D3D12AdapterInfoMapper.CreateAdapterId(99, 0);

        using D3D12AdapterEnumerationOperations operations = native.CreateOperations();
        Assert.Throws<GraphicsBackendUnavailableException>(() =>
            D3D12AdapterEnumerationFlow.AcquireAdapter(operations, missing, CancellationToken.None));

        operations.Dispose();
        native.AssertReleasedExactlyOnce(0x2020);
        native.AssertReleasedExactlyOnce(0x3030);
        Assert.Equal(1, native.FactoryReleaseCount);
        Assert.Equal(1, native.OptionalInterfaceReleaseCount);
    }

    [Fact]
    public void AdapterDisappearingBetweenEnumerationAndReacquisitionIsReported()
    {
        FakeNativeApi initialEnumeration = new();
        initialEnumeration.AddHardware(0, (0, (nint)0x3A3A));
        initialEnumeration.AddHardware(1, (NotFound, 0));
        initialEnumeration.Describe(0x3A3A, Descriptor("Adapter before removal", 0x3A));
        GraphicsAdapterId selectedId;

        using (D3D12AdapterEnumerationOperations operations = initialEnumeration.CreateOperations())
        {
            ReadOnlyMemory<GraphicsAdapterInfo> beforeRemoval =
                D3D12AdapterEnumerationFlow.Enumerate(operations, CancellationToken.None);
            selectedId = Assert.Single(beforeRemoval.ToArray()).Id;
            operations.Dispose();
        }

        FakeNativeApi afterRemoval = new();
        afterRemoval.AddHardware(0, (NotFound, 0));
        using D3D12AdapterEnumerationOperations reacquisition = afterRemoval.CreateOperations();

        Assert.Throws<GraphicsBackendUnavailableException>(() =>
            D3D12AdapterEnumerationFlow.AcquireAdapter(reacquisition, selectedId, CancellationToken.None));

        reacquisition.Dispose();
        initialEnumeration.AssertReleasedExactlyOnce(0x3A3A);
        Assert.Equal(1, initialEnumeration.FactoryReleaseCount);
        Assert.Equal(0, afterRemoval.ReleaseCount(0x3A3A));
        Assert.Equal(1, afterRemoval.FactoryReleaseCount);
    }

    [Fact]
    public void DuplicateLuidAdaptersAreSuppressedAndBothEnumerationReferencesAreReleased()
    {
        FakeNativeApi native = new();
        native.AddHardware(0, (0, (nint)0x4141));
        native.AddHardware(1, (0, (nint)0x4242));
        native.AddHardware(2, (NotFound, 0));
        D3D12AdapterDescriptor duplicate = Descriptor("Same adapter LUID", 0x4142);
        native.Describe(0x4141, duplicate);
        native.Describe(0x4242, duplicate);

        using D3D12AdapterEnumerationOperations operations = native.CreateOperations();
        ReadOnlyMemory<GraphicsAdapterInfo> adapters =
            D3D12AdapterEnumerationFlow.Enumerate(operations, CancellationToken.None);

        Assert.Single(adapters.ToArray());
        operations.Dispose();
        native.AssertReleasedExactlyOnce(0x4141);
        native.AssertReleasedExactlyOnce(0x4242);
        Assert.Equal(1, native.FactoryReleaseCount);
    }

    [Fact]
    public void NotFoundWithNonNullOutputReleasesTheOutputExactlyOnce()
    {
        FakeNativeApi native = new();
        native.AddHardware(0, (NotFound, (nint)0x4040));
        using D3D12AdapterEnumerationOperations operations = native.CreateOperations();

        Assert.Empty(D3D12AdapterEnumerationFlow.Enumerate(operations, CancellationToken.None).ToArray());
        native.AssertReleasedExactlyOnce(0x4040);
    }

    [Fact]
    public void FailedHresultWithNonNullOutputPreservesFailureAndReleasesOutput()
    {
        FakeNativeApi native = new();
        native.AddHardware(0, (EFail, (nint)0x5050));
        using D3D12AdapterEnumerationOperations operations = native.CreateOperations();

        D3D12NativeException exception = Assert.Throws<D3D12NativeException>(() =>
            D3D12AdapterEnumerationFlow.Enumerate(operations, CancellationToken.None));

        Assert.Contains("EnumAdapters1(0)", exception.Operation);
        Assert.Equal(EFail, exception.HResultCode);
        native.AssertReleasedExactlyOnce(0x5050);
    }

    [Fact]
    public void SuccessfulHresultWithNullOutputIsRejected()
    {
        FakeNativeApi native = new();
        native.AddHardware(0, (0, 0));
        using D3D12AdapterEnumerationOperations operations = native.CreateOperations();

        Assert.Throws<GraphicsException>(() =>
            D3D12AdapterEnumerationFlow.Enumerate(operations, CancellationToken.None));
        Assert.Empty(native.AcquiredReferences);
    }

    [Fact]
    public void CancellationAfterNativeEnumerationReleasesTheFreshOutput()
    {
        FakeNativeApi native = new();
        using CancellationTokenSource cancellation = new();
        native.AddHardware(0, (0, (nint)0x6060));
        native.AfterHardwareCall = _ => cancellation.Cancel();
        using D3D12AdapterEnumerationOperations operations = native.CreateOperations();

        Assert.Throws<OperationCanceledException>(() =>
            D3D12AdapterEnumerationFlow.Enumerate(operations, cancellation.Token));
        native.AssertReleasedExactlyOnce(0x6060);
    }

    [Fact]
    public void MetadataExceptionReleasesTheCurrentAdapter()
    {
        FakeNativeApi native = new();
        native.AddHardware(0, (0, (nint)0x7070));
        native.Describe(0x7070, Descriptor("GPU", 7));
        native.DescriptionOverride = (_, _) => throw new InvalidOperationException("GetDesc1 mapping failed.");
        using D3D12AdapterEnumerationOperations operations = native.CreateOperations();

        Assert.Throws<InvalidOperationException>(() =>
            D3D12AdapterEnumerationFlow.Enumerate(operations, CancellationToken.None));
        native.AssertReleasedExactlyOnce(0x7070);
    }

    [Fact]
    public void WarpIsSelectedOnlyThroughEnumWarpAdapterNotBySoftwareFlagOrName()
    {
        FakeNativeApi native = new() { HasWarp = true };
        native.AddHardware(0, (0, (nint)0x8080));
        native.AddHardware(1, (NotFound, 0));
        native.WarpResult = (0, (nint)0x9090);
        native.Describe(0x8080, Descriptor("Unrelated software adapter", 8, (uint)AdapterFlag.Software));
        native.Describe(0x9090, Descriptor("Software renderer", 9, (uint)AdapterFlag.Software));
        GraphicsAdapterId warpId = D3D12AdapterInfoMapper.CreateAdapterId(9, 0);

        using D3D12AdapterEnumerationOperations operations = native.CreateOperations();
        using D3D12AdapterLease lease =
            D3D12AdapterEnumerationFlow.AcquireAdapter(operations, warpId, CancellationToken.None);

        native.AssertReleasedExactlyOnce(0x8080);
        Assert.Equal(0, native.ReleaseCount(0x9090));
        lease.Dispose();
        native.AssertReleasedExactlyOnce(0x9090);
        Assert.Equal(1, native.DxgiLoaderReleaseCount);
    }

    [Fact]
    public void SuccessfulOwnershipTransferDetachesTheEnumeratedReferenceIntoTheLease()
    {
        FakeNativeApi native = new();
        native.AddHardware(0, (0, (nint)0xA0A0));
        native.AddHardware(1, (NotFound, 0));
        native.Describe(0xA0A0, Descriptor("Selected hardware", 10));
        GraphicsAdapterId selected = D3D12AdapterInfoMapper.CreateAdapterId(10, 0);

        using D3D12AdapterEnumerationOperations operations = native.CreateOperations();
        D3D12AdapterLease lease =
            D3D12AdapterEnumerationFlow.AcquireAdapter(operations, selected, CancellationToken.None);
        Assert.Equal(0, native.ReleaseCount(0xA0A0));

        operations.Dispose();
        Assert.Equal(1, native.FactoryReleaseCount);
        Assert.Equal(0, native.DxgiLoaderReleaseCount);
        lease.Dispose();

        native.AssertReleasedExactlyOnce(0xA0A0);
        Assert.Equal(1, native.DxgiLoaderReleaseCount);
    }

    [Fact]
    public void FactoryAndOptionalInterfaceReferencesAreReleasedWhenEnumerationThrows()
    {
        FakeNativeApi native = new() { HasWarp = true };
        native.AddHardware(0, (EFail, (nint)0xB0B0));
        using D3D12AdapterEnumerationOperations operations = native.CreateOperations();

        Assert.Throws<D3D12NativeException>(() =>
            D3D12AdapterEnumerationFlow.Enumerate(operations, CancellationToken.None));
        operations.Dispose();

        Assert.Equal(1, native.FactoryReleaseCount);
        Assert.Equal(1, native.OptionalInterfaceReleaseCount);
        Assert.Equal(1, native.D3D12LoaderReleaseCount);
        Assert.Equal(1, native.DxgiLoaderReleaseCount);
        native.AssertReleasedExactlyOnce(0xB0B0);
    }

    [Fact]
    public void WarpEnumerationDoesNotTreatNoInterfaceAsOptionalAbsence()
    {
        FakeNativeApi native = new() { HasWarp = true, WarpResult = (unchecked((int)0x80004002), (nint)0xC0C0) };
        using D3D12AdapterEnumerationOperations operations = native.CreateOperations();

        D3D12NativeException exception = Assert.Throws<D3D12NativeException>(() =>
            D3D12AdapterEnumerationFlow.TryEnumerateWarpAdapter(
                operations, out _, CancellationToken.None));

        Assert.Contains("EnumWarpAdapter", exception.Operation);
        Assert.Equal(unchecked((int)0x80004002), exception.HResultCode);
        native.AssertReleasedExactlyOnce(0xC0C0);
    }

    [Theory]
    [InlineData(unchecked((int)0x887A0004))]
    [InlineData(unchecked((int)0x887A0002))]
    public void WarpEnumerationTreatsDocumentedUnavailableResultsAsAbsence(int hresult)
    {
        FakeNativeApi native = new() { HasWarp = true, WarpResult = (hresult, 0) };
        using D3D12AdapterEnumerationOperations operations = native.CreateOperations();

        Assert.False(D3D12AdapterEnumerationFlow.TryEnumerateWarpAdapter(
            operations, out _, CancellationToken.None));
    }

    [Fact]
    public void OptionalWarpInterfaceAbsenceDoesNotPreventHardwareEnumeration()
    {
        FakeNativeApi native = new() { HasWarp = false };
        native.AddHardware(0, (NotFound, 0));
        using D3D12AdapterEnumerationOperations operations = native.CreateOperations();

        Assert.Empty(D3D12AdapterEnumerationFlow.Enumerate(operations, CancellationToken.None).ToArray());
        operations.Dispose();
        Assert.Equal(1, native.FactoryReleaseCount);
        Assert.Equal(0, native.OptionalInterfaceReleaseCount);
    }

    private static D3D12AdapterDescriptor Descriptor(string name, uint luid, uint flags = 0) =>
        new(name, 0x1234, luid, 1024, luid, 0, flags);

    private sealed class FakeNativeApi
    {
        private readonly Dictionary<uint, (int Result, nint Adapter)> _hardware = [];
        private readonly Dictionary<nint, int> _releaseCounts = [];
        private readonly Dictionary<nint, D3D12AdapterDescriptor> _descriptors = [];

        internal bool HasWarp { get; init; }
        internal (int Result, nint Adapter) WarpResult { get; set; }
        internal Dictionary<nint, bool> Supported { get; } = [];
        internal List<nint> AcquiredReferences { get; } = [];
        internal Action<uint>? AfterHardwareCall { get; set; }
        internal Func<nint, string, D3D12AdapterDescriptor>? DescriptionOverride { get; set; }
        internal int FactoryReleaseCount { get; private set; }
        internal int OptionalInterfaceReleaseCount { get; private set; }
        internal int D3D12LoaderReleaseCount { get; private set; }
        internal int DxgiLoaderReleaseCount { get; private set; }

        internal void AddHardware(uint index, (int Result, nint Adapter) value)
        {
            _hardware.Add(index, value);
        }

        internal void Describe(nint pointer, D3D12AdapterDescriptor descriptor) =>
            _descriptors.Add(pointer, descriptor);

        internal int ReleaseCount(nint pointer) =>
            _releaseCounts.TryGetValue(pointer, out int count) ? count : 0;

        internal void AssertReleasedExactlyOnce(nint pointer) =>
            Assert.Equal(1, ReleaseCount(pointer));

        internal D3D12AdapterEnumerationOperations CreateOperations() =>
            new(
                HasWarp,
                index =>
                {
                    (int result, nint adapter) = _hardware.TryGetValue(index, out var item)
                        ? item
                        : (NotFound, 0);
                    if (adapter != 0)
                        AcquiredReferences.Add(adapter);
                    AfterHardwareCall?.Invoke(index);
                    return (result, adapter);
                },
                () =>
                {
                    if (WarpResult.Adapter != 0)
                        AcquiredReferences.Add(WarpResult.Adapter);
                    return WarpResult;
                },
                (pointer, _) => !Supported.TryGetValue(pointer, out bool supported) || supported,
                (pointer, operation) => DescriptionOverride is null
                    ? _descriptors[pointer]
                    : DescriptionOverride(pointer, operation),
                pointer =>
                {
                    TransferredLease = true;
                    return new D3D12AdapterLease(
                        pointer,
                        ReleaseReference,
                        () => DxgiLoaderReleaseCount++);
                },
                ReleaseReference,
                () =>
                {
                    FactoryReleaseCount++;
                    if (HasWarp)
                        OptionalInterfaceReleaseCount++;
                    D3D12LoaderReleaseCount++;
                    if (!TransferredLease)
                        DxgiLoaderReleaseCount++;
                });

        private bool TransferredLease { get; set; }

        private void ReleaseReference(nint pointer)
        {
            _releaseCounts.TryGetValue(pointer, out int count);
            _releaseCounts[pointer] = count + 1;
        }
    }
}

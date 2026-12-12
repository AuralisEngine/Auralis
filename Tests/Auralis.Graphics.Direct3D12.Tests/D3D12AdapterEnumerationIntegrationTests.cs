using System.Runtime.Versioning;
using Auralis.Graphics.Abstractions;
using Auralis.Graphics.Direct3D12.Devices;
using Xunit;
using D3D12Api = Silk.NET.Direct3D12.D3D12;

namespace Auralis.Graphics.Direct3D12.Tests;

[SupportedOSPlatform("windows10.0.10240")]
public sealed class D3D12AdapterEnumerationIntegrationTests
{
    [D3D12NativeFact]
    public void WindowsEnumerationReturnsUniqueD3D12CapableAdapterIdentities()
    {
        D3D12NativeTestPrerequisites.RequireAnyAdapter();
        ReadOnlyMemory<GraphicsAdapterInfo> adapters = D3D12AdapterEnumerator.Enumerate(TestContext.Current.CancellationToken);
        Assert.NotEmpty(adapters.ToArray());

        ReadOnlySpan<GraphicsAdapterInfo> span = adapters.Span;
        for (int i = 0; i < span.Length; i++)
        {
            Assert.False(span[i].Id.IsDefault);
            Assert.Equal(D3D12CapabilityMapper.RequiredBaselineFeatures,
                span[i].SupportedFeatures.Enabled & D3D12CapabilityMapper.RequiredBaselineFeatures);
            for (int j = 0; j < i; j++)
                Assert.NotEqual(span[j].Id, span[i].Id);
        }
    }
    [D3D12NativeFact]
    public void StaleAdapterIdentifierIsRejectedAfterReacquisitionEnumeration()
    {
        D3D12NativeTestPrerequisites.RequireAnyAdapter();
        using D3D12Api d3d12 = D3D12Api.GetApi();
        GraphicsAdapterId staleId = new(0xBAD0BAD0BAD0BAD0UL, 0x123456789ABCDEF0UL);

        GraphicsBackendUnavailableException exception = Assert.Throws<GraphicsBackendUnavailableException>(
            () => D3D12AdapterEnumerator.AcquireAdapter(
                staleId, d3d12, TestContext.Current.CancellationToken));

        Assert.Equal(GraphicsBackend.Direct3D12, exception.Backend);
    }
}

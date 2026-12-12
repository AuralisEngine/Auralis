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
        D3D12NativeTestPrerequisites.RequireAvailableAdapters();
        ReadOnlyMemory<GraphicsAdapterInfo> adapters =
            D3D12AdapterEnumerator.Enumerate(TestContext.Current.CancellationToken);

        Assert.NotEmpty(adapters.ToArray());
        ReadOnlySpan<GraphicsAdapterInfo> span = adapters.Span;
        for (int i = 0; i < span.Length; i++)
        {
            Assert.False(span[i].Id.IsDefault);
            Assert.Equal(D3D12AdapterInfoMapper.CoreSupportedFeatures, span[i].SupportedFeatures.Enabled);
            for (int previous = 0; previous < i; previous++)
                Assert.NotEqual(span[previous].Id, span[i].Id);
        }
    }

    [D3D12NativeFact]
    public void StaleAdapterIdentifierIsRejectedAfterReacquisitionEnumeration()
    {
        D3D12NativeTestPrerequisites.RequireAvailableAdapters();
        using D3D12Api d3d12 = D3D12Api.GetApi();
        GraphicsAdapterId staleId = new(0xBAD0BAD0BAD0BAD0UL, 0x123456789ABCDEF0UL);

        GraphicsBackendUnavailableException exception = Assert.Throws<GraphicsBackendUnavailableException>(
            () => D3D12AdapterEnumerator.AcquireAdapter(
                staleId, d3d12, TestContext.Current.CancellationToken));

        Assert.Equal(GraphicsBackend.Direct3D12, exception.Backend);
    }

    [D3D12NativeFact]
    public async Task ProviderEnumerationUsesTheSameLuidIdentities()
    {
        D3D12NativeTestPrerequisites.RequireAvailableAdapters();
        D3D12GraphicsBackendProvider provider = new();
        ReadOnlyMemory<GraphicsAdapterInfo> first =
            await provider.EnumerateAdaptersAsync(TestContext.Current.CancellationToken);
        ReadOnlyMemory<GraphicsAdapterInfo> second =
            await provider.EnumerateAdaptersAsync(TestContext.Current.CancellationToken);

        Assert.NotEmpty(first.ToArray());
        Assert.Equal(first.Length, second.Length);
        for (int i = 0; i < first.Length; i++)
            Assert.Contains(second.Span.ToArray(), adapter => adapter.Id == first.Span[i].Id);
    }
}

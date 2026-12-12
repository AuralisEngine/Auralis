using System.Runtime.CompilerServices;
using Auralis.Graphics.Abstractions;
using Auralis.Graphics.Direct3D12.Devices;
using Auralis.Graphics.Direct3D12.Runtime;
using Xunit;

namespace Auralis.Graphics.Direct3D12.Tests;

/// <summary>Native integration fact; only the OS check is performed during discovery.</summary>
public sealed class D3D12NativeFactAttribute : FactAttribute
{
    public D3D12NativeFactAttribute(
        [CallerFilePath] string? sourceFilePath = null,
        [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 10240))
            Skip = "D3D12 native integration requires Windows 10 build 10240 or later.";
    }
}

/// <summary>WARP integration fact; the actual WARP prerequisite is checked during execution.</summary>
public sealed class D3D12WarpFactAttribute : FactAttribute
{
    public D3D12WarpFactAttribute(
        [CallerFilePath] string? sourceFilePath = null,
        [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 10240))
            Skip = "WARP integration requires Windows 10 build 10240 or later.";
    }
}

[System.Runtime.Versioning.SupportedOSPlatform("windows10.0.10240")]
internal static class D3D12NativeTestPrerequisites
{
    internal static GraphicsAdapterInfo RequireAnyAdapter()
    {
        ReadOnlyMemory<GraphicsAdapterInfo> adapters = GetAvailableAdapters();
        return adapters.Span[0];
    }

    internal static GraphicsAdapterInfo RequireNonSoftwareAdapter()
    {
        ReadOnlyMemory<GraphicsAdapterInfo> adapters = GetAvailableAdapters();
        for (int i = 0; i < adapters.Length; i++)
            if (adapters.Span[i].Type != GraphicsAdapterType.Cpu)
                return adapters.Span[i];

        Assert.Skip(
            "No non-software DXGI D3D12 adapter is available; this test verifies non-software adapter creation, not physical-GPU execution.");
        return default;
    }

    internal static GraphicsAdapterInfo RequireWarpAdapter()
    {
        RequireWindowsAndRuntime();
        if (!D3D12AdapterEnumerator.TryEnumerateWarpAdapter(out GraphicsAdapterInfo adapter, TestContext.Current.CancellationToken))
            Assert.Skip("IDXGIFactory4::EnumWarpAdapter did not expose a D3D12-capable WARP adapter.");
        return adapter;
    }

    private static ReadOnlyMemory<GraphicsAdapterInfo> GetAvailableAdapters()
    {
        RequireWindowsAndRuntime();
        ReadOnlyMemory<GraphicsAdapterInfo> adapters = D3D12AdapterEnumerator.Enumerate(TestContext.Current.CancellationToken);
        if (adapters.IsEmpty)
            Assert.Skip("No DXGI adapter passed the D3D12 feature-level 11.0 support test.");
        return adapters;
    }

    private static void RequireWindowsAndRuntime()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 10240))
            Assert.Skip("D3D12 native integration requires Windows 10 build 10240 or later.");

        D3D12RuntimeStatus runtime = D3D12RuntimeAvailability.Probe();
        if (!runtime.IsAvailable)
            Assert.Skip(runtime.UnavailableReason ?? "The DXGI/D3D12 runtime is unavailable.");
    }
}

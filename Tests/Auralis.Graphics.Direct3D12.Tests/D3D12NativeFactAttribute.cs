using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using Auralis.Graphics.Direct3D12.Devices;
using Auralis.Graphics.Direct3D12.Runtime;
using Xunit;

namespace Auralis.Graphics.Direct3D12.Tests;

/// <summary>Native integration fact; only the operating-system prerequisite is checked during discovery.</summary>
public sealed class D3D12NativeFactAttribute : FactAttribute
{
    public D3D12NativeFactAttribute(
        [CallerFilePath] string? sourceFilePath = null,
        [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 10240))
            Skip = "DXGI/D3D12 integration requires Windows 10 build 10240 or later.";
    }
}

[SupportedOSPlatform("windows10.0.10240")]
internal static class D3D12NativeTestPrerequisites
{
    internal static void RequireAvailableAdapters()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 10240))
            Assert.Skip("DXGI/D3D12 integration requires Windows 10 build 10240 or later.");

        D3D12RuntimeStatus runtime = D3D12RuntimeAvailability.Probe();
        if (!runtime.IsAvailable)
            Assert.Skip(runtime.UnavailableReason ?? "The DXGI/D3D12 runtime is unavailable.");

        ReadOnlyMemory<Auralis.Graphics.Abstractions.GraphicsAdapterInfo> adapters =
            D3D12AdapterEnumerator.Enumerate(TestContext.Current.CancellationToken);
        if (adapters.IsEmpty)
            Assert.Skip("No adapter passed the D3D12 feature-level 11.0 support test.");
    }
}

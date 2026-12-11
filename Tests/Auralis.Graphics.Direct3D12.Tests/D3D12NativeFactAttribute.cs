using Auralis.Graphics.Abstractions;
using Auralis.Graphics.Direct3D12.Devices;
using Auralis.Graphics.Direct3D12.Runtime;
using Xunit;

namespace Auralis.Graphics.Direct3D12.Tests;

/// <summary>
/// Marks a Windows native integration test as skipped when the host cannot execute the D3D12
/// runtime path. Prerequisites are evaluated during test discovery so unavailable tests are not
/// reported as successful executions.
/// </summary>
public sealed class D3D12NativeFactAttribute : FactAttribute
{
    public D3D12NativeFactAttribute()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 10240))
        {
            Skip = "D3D12 native integration requires Windows 10 build 10240 or later.";
            return;
        }

        D3D12RuntimeStatus runtime = D3D12RuntimeAvailability.Probe();
        if (!runtime.IsAvailable)
        {
            Skip = runtime.UnavailableReason ?? "The DXGI/D3D12 runtime is unavailable.";
            return;
        }

        ReadOnlyMemory<GraphicsAdapterInfo> adapters =
            D3D12AdapterEnumerator.Enumerate(CancellationToken.None);
        if (adapters.IsEmpty)
            Skip = "No DXGI adapter passed the D3D12 feature-level 11.0 support test.";
    }
}

/// <summary>Marks an integration test that specifically requires the DXGI WARP software adapter.</summary>
public sealed class D3D12WarpFactAttribute : FactAttribute
{
    public D3D12WarpFactAttribute()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 10240))
        {
            Skip = "WARP integration requires Windows 10 build 10240 or later.";
            return;
        }

        D3D12RuntimeStatus runtime = D3D12RuntimeAvailability.Probe();
        if (!runtime.IsAvailable)
        {
            Skip = runtime.UnavailableReason ?? "The DXGI/D3D12 runtime is unavailable.";
            return;
        }

        ReadOnlyMemory<GraphicsAdapterInfo> adapters =
            D3D12AdapterEnumerator.Enumerate(CancellationToken.None);
        for (int i = 0; i < adapters.Length; i++)
        {
            GraphicsAdapterInfo adapter = adapters.Span[i];
            if (adapter.Type == GraphicsAdapterType.Cpu &&
                adapter.Name.Contains("Microsoft Basic Render Driver", StringComparison.OrdinalIgnoreCase))
                return;
        }

        Skip = "DXGI Factory4 did not expose the WARP adapter on this runner.";
    }
}

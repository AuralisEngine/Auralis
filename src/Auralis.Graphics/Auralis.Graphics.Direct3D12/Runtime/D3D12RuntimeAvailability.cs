using System.Runtime.InteropServices;

namespace Auralis.Graphics.Direct3D12.Runtime;

/// <summary>Distinct loader states reported by the Direct3D 12 runtime probe.</summary>
internal enum D3D12RuntimeState
{
    UnsupportedPlatform,
    MissingDxgi,
    MissingDirect3D12,
    Available
}

/// <summary>Result of the Direct3D 12 runtime-loader availability probe.</summary>
internal readonly record struct D3D12RuntimeStatus(
    D3D12RuntimeState State,
    string? UnavailableReason)
{
    public bool IsAvailable => State == D3D12RuntimeState.Available;
}

/// <summary>
/// Checks whether the Windows DXGI and Direct3D 12 system libraries can be loaded from System32.
/// This is only a loader probe; it does not enumerate adapters or test device/feature support.
/// </summary>
internal static class D3D12RuntimeAvailability
{
    private const string DxgiLibraryName = "dxgi.dll";
    private const string D3D12LibraryName = "d3d12.dll";

    public static D3D12RuntimeStatus Probe()
    {
        if (!OperatingSystem.IsWindows())
        {
            return Evaluate(isWindows: false, hasDxgi: false, hasD3D12: false);
        }

        bool hasDxgi = CanLoadSystemLibrary(DxgiLibraryName);
        if (!hasDxgi)
        {
            return Evaluate(isWindows: true, hasDxgi: false, hasD3D12: false);
        }

        bool hasD3D12 = CanLoadSystemLibrary(D3D12LibraryName);
        return Evaluate(isWindows: true, hasDxgi: true, hasD3D12: hasD3D12);
    }

    /// <summary>Pure availability decision logic for deterministic, host-independent tests.</summary>
    internal static D3D12RuntimeStatus Evaluate(
        bool isWindows,
        bool hasDxgi,
        bool hasD3D12)
    {
        if (!isWindows)
        {
            return new D3D12RuntimeStatus(
                D3D12RuntimeState.UnsupportedPlatform,
                "The Direct3D 12 backend is available only on Windows.");
        }

        if (!hasDxgi)
        {
            return new D3D12RuntimeStatus(
                D3D12RuntimeState.MissingDxgi,
                "The DXGI system library (dxgi.dll) could not be loaded from System32.");
        }

        if (!hasD3D12)
        {
            return new D3D12RuntimeStatus(
                D3D12RuntimeState.MissingDirect3D12,
                "The Direct3D 12 system library (d3d12.dll) could not be loaded from System32.");
        }

        return new D3D12RuntimeStatus(D3D12RuntimeState.Available, null);
    }

    private static bool CanLoadSystemLibrary(string libraryName)
    {
        if (!NativeLibrary.TryLoad(
                libraryName,
                typeof(D3D12RuntimeAvailability).Assembly,
                DllImportSearchPath.System32,
                out nint libraryHandle))
        {
            return false;
        }

        // The probe owns only this temporary loader reference. Release it deterministically.
        try
        {
            return true;
        }
        finally
        {
            NativeLibrary.Free(libraryHandle);
        }
    }
}

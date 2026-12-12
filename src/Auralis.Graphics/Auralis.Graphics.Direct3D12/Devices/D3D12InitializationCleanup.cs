namespace Auralis.Graphics.Direct3D12.Devices;

/// <summary>Releases partially-created device state while preserving cleanup of every owned layer.</summary>
internal static class D3D12InitializationCleanup
{
    internal static void Dispose(
        nint device,
        Action<nint> releaseDevice,
        IDisposable? adapterLease,
        IDisposable? loader)
    {
        ArgumentNullException.ThrowIfNull(releaseDevice);
        try
        {
            if (device != 0)
                releaseDevice(device);
        }
        finally
        {
            try
            {
                adapterLease?.Dispose();
            }
            finally
            {
                loader?.Dispose();
            }
        }
    }
}

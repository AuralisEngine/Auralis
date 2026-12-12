using Silk.NET.Core.Native;

namespace Auralis.Graphics.Direct3D12.Devices;

/// <summary>
/// Owns one raw COM reference and supports an explicit ownership transfer.
/// A reference type prevents accidental value copies from duplicating release responsibility.
/// </summary>
internal sealed unsafe class D3D12ComReference : IDisposable
{
    private nint _pointer;
    private readonly Action<nint>? _release;

    internal D3D12ComReference(nint pointer, Action<nint>? release = null)
    {
        _pointer = pointer;
        _release = release;
    }

    internal nint Pointer => Volatile.Read(ref _pointer);

    internal nint Detach() => Interlocked.Exchange(ref _pointer, 0);

    public void Dispose()
    {
        nint pointer = Interlocked.Exchange(ref _pointer, 0);
        if (pointer == 0)
            return;

        if (_release is not null)
            _release(pointer);
        else
            ((IUnknown*)pointer)->Release();
    }
}

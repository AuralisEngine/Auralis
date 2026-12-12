using Silk.NET.Core.Native;

namespace Auralis.Graphics.Direct3D12.Devices;

/// <summary>Owns one raw COM reference and supports an explicit ownership transfer.</summary>
internal unsafe ref struct D3D12ComReference : IDisposable
{
    private nint _pointer;
    private readonly Action<nint>? _release;

    internal D3D12ComReference(nint pointer, Action<nint>? release = null)
    {
        _pointer = pointer;
        _release = release;
    }

    internal nint Pointer => _pointer;

    internal nint Detach()
    {
        nint pointer = _pointer;
        _pointer = 0;
        return pointer;
    }

    public void Dispose()
    {
        nint pointer = _pointer;
        _pointer = 0;
        if (pointer == 0)
            return;

        if (_release is not null)
            _release(pointer);
        else
            ((IUnknown*)pointer)->Release();
    }
}

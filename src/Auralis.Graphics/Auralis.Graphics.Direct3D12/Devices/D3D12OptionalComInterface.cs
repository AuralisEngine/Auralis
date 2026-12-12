using Auralis.Graphics.Abstractions;
using Auralis.Graphics.Direct3D12.Interop;

namespace Auralis.Graphics.Direct3D12.Devices;

/// <summary>
/// Resolves a QueryInterface result while enforcing ownership of any non-null output pointer.
/// E_NOINTERFACE is optional-interface absence; all other failed HRESULTs remain native failures.
/// </summary>
internal static class D3D12OptionalComInterface
{
    private const int ENoInterface = unchecked((int)0x80004002);

    internal static nint Resolve(
        int hresult,
        nint output,
        string operation,
        Action<nint> release)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(release);

        if (hresult == ENoInterface)
        {
            if (output != 0)
                release(output);
            return 0;
        }

        if (hresult < 0)
        {
            if (output != 0)
                release(output);
            D3D12HResult.ThrowIfFailed(hresult, operation);
        }

        if (output == 0)
            throw new GraphicsException($"{operation} succeeded without returning the requested COM interface.");

        return output;
    }
}

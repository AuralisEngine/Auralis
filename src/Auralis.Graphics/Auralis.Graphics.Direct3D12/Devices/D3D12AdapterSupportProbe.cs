using Auralis.Graphics.Direct3D12.Interop;

namespace Auralis.Graphics.Direct3D12.Devices;

/// <summary>Classifies HRESULTs from the null-output D3D12CreateDevice adapter-support probe.</summary>
internal static class D3D12AdapterSupportProbe
{
    private const int DxgiErrorUnsupported = unchecked((int)0x887A0004);

    /// <summary>
    /// A null-output D3D12CreateDevice call returns S_FALSE when device creation would succeed.
    /// Only DXGI_ERROR_UNSUPPORTED is treated as an unsupported adapter. Other failures indicate
    /// invalid arguments, unavailable requested interfaces, or unexpected native errors and must
    /// retain their operation and HRESULT diagnostics.
    /// </summary>
    internal static bool IsSupported(int hresult, string operation)
    {
        if (hresult >= 0)
            return true;
        if (hresult == DxgiErrorUnsupported)
            return false;

        D3D12HResult.ThrowIfFailed(hresult, operation);
        return false;
    }
}

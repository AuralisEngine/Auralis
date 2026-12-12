using System.Runtime.Versioning;
using Auralis.Graphics.Abstractions;
using Silk.NET.DXGI;

namespace Auralis.Graphics.Direct3D12.Devices;

/// <summary>Minimal immutable DXGI adapter data used by the managed adapter-info translation.</summary>
internal readonly record struct D3D12AdapterDescriptor(
    string? Name,
    uint VendorId,
    uint DeviceId,
    ulong DedicatedMemoryBytes,
    uint LuidLowPart,
    int LuidHighPart,
    uint Flags);

/// <summary>
/// Converts DXGI metadata into backend-independent information without guessing at integrated-versus-discrete
/// classification. DXGI_ADAPTER_DESC1 does not provide that distinction.
/// </summary>
internal static class D3D12AdapterInfoMapper
{
    // "D3D12ADP" in ASCII. The high half namespaces these IDs; the low half is the actual DXGI LUID.
    private const ulong AdapterIdentifierNamespace = 0x4433443132414450UL;

    internal const GraphicsFeature CoreSupportedFeatures =
        GraphicsFeature.ComputeShaders |
        GraphicsFeature.IndirectDrawing |
        GraphicsFeature.TessellationShaders |
        GraphicsFeature.GeometryShaders |
        GraphicsFeature.TimelineSynchronization;

    public static GraphicsAdapterInfo Create(in D3D12AdapterDescriptor descriptor)
    {
        GraphicsAdapterId id = CreateAdapterId(descriptor.LuidLowPart, descriptor.LuidHighPart);

        GraphicsAdapterType type = ClassifyAdapterType(descriptor.Flags);

        string name = string.IsNullOrWhiteSpace(descriptor.Name)
            ? "Unknown Direct3D 12 adapter"
            : descriptor.Name;

        return new GraphicsAdapterInfo(
            id,
            name,
            type,
            descriptor.VendorId,
            descriptor.DeviceId,
            descriptor.DedicatedMemoryBytes)
        {
            SupportedFeatures = new GraphicsFeatureSet(CoreSupportedFeatures)
        };
    }

    /// <summary>
    /// Classifies only the DXGI software flag. DXGI_ADAPTER_FLAG_REMOTE is reserved and always zero
    /// in DXGI_ADAPTER_DESC1, so that structure cannot reliably identify remote adapters.
    /// </summary>
    internal static GraphicsAdapterType ClassifyAdapterType(uint flags) =>
        (flags & (uint)AdapterFlag.Software) != 0
            ? GraphicsAdapterType.Cpu
            : GraphicsAdapterType.Unknown;

    /// <summary>
    /// Creates a backend-scoped identifier from both halves of the DXGI LUID.
    /// DXGI LUIDs are system-context-local identifiers, not permanent physical-hardware
    /// identities guaranteed across Windows restarts, installations or system changes.
    /// </summary>
    public static GraphicsAdapterId CreateAdapterId(uint luidLowPart, int luidHighPart)
    {
        ulong luid = ((ulong)unchecked((uint)luidHighPart) << 32) | luidLowPart;
        if (luid == 0)
            throw new ArgumentException("DXGI returned a zero adapter LUID.", nameof(luidLowPart));

        return new GraphicsAdapterId(AdapterIdentifierNamespace, luid);
    }

    [SupportedOSPlatform("windows10.0.10240")]
    public static unsafe D3D12AdapterDescriptor FromNative(in AdapterDesc1 description)
    {
        AdapterDesc1 local = description;
        string name;

        // Description is a generated fixed WCHAR[128] buffer in Silk.NET 2.23.0.
        char* descriptionPointer = local.Description;
        ReadOnlySpan<char> descriptionChars = new(descriptionPointer, 128);
        int terminator = descriptionChars.IndexOf('\0');
        if (terminator >= 0)
            descriptionChars = descriptionChars[..terminator];

        name = descriptionChars.IsEmpty ? string.Empty : new string(descriptionChars);

        return new D3D12AdapterDescriptor(
            name,
            local.VendorId,
            local.DeviceId,
            (ulong)local.DedicatedVideoMemory,
            local.AdapterLuid.Low,
            local.AdapterLuid.High,
            local.Flags);
    }
}

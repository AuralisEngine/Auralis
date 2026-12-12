using Auralis.Graphics.Devices;

namespace Auralis.Graphics.Direct3D12.Devices;

/// <summary>Orders mandatory capability discovery, validation, and optional capability discovery.</summary>
internal static class D3D12CapabilityInitialization
{
    internal static D3D12FeatureSnapshot Initialize(
        GraphicsDeviceOptions options,
        Func<GraphicsDeviceOptions, D3D12RequiredFeatureSnapshot> queryRequired,
        Action<GraphicsDeviceOptions, D3D12RequiredFeatureSnapshot> validateRequired,
        Func<D3D12RequiredFeatureSnapshot, D3D12FeatureSnapshot> queryOptional)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(queryRequired);
        ArgumentNullException.ThrowIfNull(validateRequired);
        ArgumentNullException.ThrowIfNull(queryOptional);

        D3D12RequiredFeatureSnapshot required = queryRequired(options);
        validateRequired(options, required);
        return queryOptional(required);
    }
}

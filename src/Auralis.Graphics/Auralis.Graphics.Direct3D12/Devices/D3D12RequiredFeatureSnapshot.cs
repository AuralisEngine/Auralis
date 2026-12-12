using Auralis.Graphics.Abstractions;
using Auralis.Graphics.Devices;

namespace Auralis.Graphics.Direct3D12.Devices;

[Flags]
internal enum D3D12FeatureQueryMask
{
    None = 0,
    Options2 = 1 << 0,
    Options5 = 1 << 1,
    Options6 = 1 << 2,
    Options7 = 1 << 3
}

/// <summary>Native results needed to validate requested mandatory capabilities before optional queries.</summary>
internal readonly record struct D3D12RequiredFeatureSnapshot(
    D3D12FeatureSnapshot Features,
    D3D12FeatureQueryMask QueriedFeatureMask,
    GraphicsQueueCapabilities CheckedQueueCapabilities);

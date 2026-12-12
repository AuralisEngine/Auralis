using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Auralis.Graphics.Abstractions;
using Auralis.Graphics.Devices;
using Auralis.Graphics.Direct3D12.Interop;
using Auralis.Graphics.Resources;
using Silk.NET.Core.Native;
using Silk.NET.Direct3D12;
using Silk.NET.DXGI;
using D3D12Feature = Silk.NET.Direct3D12.Feature;

namespace Auralis.Graphics.Direct3D12.Devices;

[SupportedOSPlatform("windows10.0.10240")]
internal static unsafe class D3D12DeviceCapabilityQuery
{
    private const int EInvalidArg = unchecked((int)0x80070057);
    private const int DxgiErrorUnsupported = unchecked((int)0x887A0004);

    // D3D12_MAX_MULTISAMPLE_SAMPLE_COUNT from the Direct3D 12 API headers.
    internal const uint MaxMultisampleSampleCount = 32;

    private static readonly GraphicsFormat[] MappableFormats =
    [
        GraphicsFormat.R8UNorm, GraphicsFormat.R8SNorm, GraphicsFormat.R8UInt, GraphicsFormat.R8SInt,
        GraphicsFormat.RG8UNorm, GraphicsFormat.RG8SNorm, GraphicsFormat.RG8UInt, GraphicsFormat.RG8SInt,
        GraphicsFormat.RGBA8UNorm, GraphicsFormat.RGBA8UNormSrgb, GraphicsFormat.RGBA8SNorm,
        GraphicsFormat.RGBA8UInt, GraphicsFormat.RGBA8SInt,
        GraphicsFormat.R10G10B10A2UNorm, GraphicsFormat.R10G10B10A2UInt, GraphicsFormat.R11G11B10Float,
        GraphicsFormat.BGRA8UNorm, GraphicsFormat.BGRA8UNormSrgb,
        GraphicsFormat.R16Float, GraphicsFormat.R16UNorm, GraphicsFormat.R16SNorm,
        GraphicsFormat.R16UInt, GraphicsFormat.R16SInt,
        GraphicsFormat.RG16Float, GraphicsFormat.RG16UNorm, GraphicsFormat.RG16SNorm,
        GraphicsFormat.RG16UInt, GraphicsFormat.RG16SInt,
        GraphicsFormat.RGBA16Float, GraphicsFormat.RGBA16UNorm, GraphicsFormat.RGBA16SNorm,
        GraphicsFormat.RGBA16UInt, GraphicsFormat.RGBA16SInt,
        GraphicsFormat.R32Float, GraphicsFormat.R32UInt, GraphicsFormat.R32SInt,
        GraphicsFormat.RG32Float, GraphicsFormat.RG32UInt, GraphicsFormat.RG32SInt,
        GraphicsFormat.RGB32Float, GraphicsFormat.RGBA32Float, GraphicsFormat.RGBA32UInt,
        GraphicsFormat.RGBA32SInt,
        GraphicsFormat.D16UNorm, GraphicsFormat.D24UNormS8UInt, GraphicsFormat.D32Float,
        GraphicsFormat.D32FloatS8UInt,
        GraphicsFormat.BC1UNorm, GraphicsFormat.BC1UNormSrgb,
        GraphicsFormat.BC2UNorm, GraphicsFormat.BC2UNormSrgb,
        GraphicsFormat.BC3UNorm, GraphicsFormat.BC3UNormSrgb,
        GraphicsFormat.BC4UNorm, GraphicsFormat.BC4SNorm,
        GraphicsFormat.BC5UNorm, GraphicsFormat.BC5SNorm,
        GraphicsFormat.BC6HUFloat, GraphicsFormat.BC6HSFloat,
        GraphicsFormat.BC7UNorm, GraphicsFormat.BC7UNormSrgb
    ];

    public static D3D12FeatureSnapshot QueryFeatures(ID3D12Device* device)
    {
        GraphicsDeviceOptions options = new();
        D3D12RequiredFeatureSnapshot required = QueryRequiredFeatures(device, options);
        return QueryOptionalFeatures(device, required);
    }

    /// <summary>
    /// Stage A: queries only the baseline, requested mandatory feature details, and requested logical
    /// queue roles. Optional discovery is intentionally deferred until mandatory validation succeeds.
    /// </summary>
    public static D3D12RequiredFeatureSnapshot QueryRequiredFeatures(
        ID3D12Device* device,
        GraphicsDeviceOptions options)
    {
        if (device == null)
            throw new ArgumentNullException(nameof(device));
        ArgumentNullException.ThrowIfNull(options);

        FeatureDataD3D12Options optionsData = default;
        QueryRequired(device, D3D12Feature.D3D12Options, ref optionsData,
            "ID3D12Device::CheckFeatureSupport(D3D12_OPTIONS)");

        D3D12FeatureQueryMask queried = D3D12FeatureQueryMask.None;
        FeatureDataD3D12Options2 options2 = default;
        FeatureDataD3D12Options5 options5 = default;
        FeatureDataD3D12Options6 options6 = default;
        FeatureDataD3D12Options7 options7 = default;
        bool hasOptions2 = false;
        bool hasOptions5 = false;
        bool hasOptions6 = false;
        bool hasOptions7 = false;

        GraphicsFeature requiredFeatures = options.RequiredFeatures;
        if ((requiredFeatures & GraphicsFeature.DepthBoundsTest) != 0)
        {
            hasOptions2 = TryQueryOptionalVersionedFeature(device, D3D12Feature.D3D12Options2, ref options2,
                "ID3D12Device::CheckFeatureSupport(D3D12_OPTIONS2)");
            queried |= D3D12FeatureQueryMask.Options2;
        }
        if ((requiredFeatures & GraphicsFeature.RayTracing) != 0)
        {
            hasOptions5 = TryQueryOptionalVersionedFeature(device, D3D12Feature.D3D12Options5, ref options5,
                "ID3D12Device::CheckFeatureSupport(D3D12_OPTIONS5)");
            queried |= D3D12FeatureQueryMask.Options5;
        }
        if ((requiredFeatures & GraphicsFeature.VariableRateShading) != 0)
        {
            hasOptions6 = TryQueryOptionalVersionedFeature(device, D3D12Feature.D3D12Options6, ref options6,
                "ID3D12Device::CheckFeatureSupport(D3D12_OPTIONS6)");
            queried |= D3D12FeatureQueryMask.Options6;
        }
        if ((requiredFeatures & (GraphicsFeature.MeshShaders | GraphicsFeature.TaskShaders)) != 0)
        {
            hasOptions7 = TryQueryOptionalVersionedFeature(device, D3D12Feature.D3D12Options7, ref options7,
                "ID3D12Device::CheckFeatureSupport(D3D12_OPTIONS7)");
            queried |= D3D12FeatureQueryMask.Options7;
        }

        GraphicsQueueCapabilities requiredQueues = options.RequiredQueues;
        if ((requiredFeatures & GraphicsFeature.SeparateComputeQueue) != 0)
            requiredQueues |= GraphicsQueueCapabilities.Compute;
        if ((requiredFeatures & GraphicsFeature.SeparateTransferQueue) != 0)
            requiredQueues |= GraphicsQueueCapabilities.Copy;

        GraphicsQueueCapabilities queues = QueryRequiredQueueCapabilities(
            device, requiredQueues, out GraphicsQueueCapabilities checkedQueues);

        D3D12FeatureSnapshot features = new(
            (uint)D3DFeatureLevel.Level110,
            (uint)optionsData.ResourceBindingTier,
            (uint)optionsData.TiledResourcesTier,
            (uint)optionsData.ConservativeRasterizationTier,
            hasOptions5 ? (uint)options5.RaytracingTier : 0,
            hasOptions6 ? (uint)options6.VariableShadingRateTier : 0,
            hasOptions7 ? (uint)options7.MeshShaderTier : 0,
            optionsData.OutputMergerLogicOp,
            hasOptions2 && options2.DepthBoundsTestSupported,
            false,
            0,
            0,
            0,
            0,
            queues);

        return new D3D12RequiredFeatureSnapshot(features, queried, checkedQueues);
    }

    /// <summary>
    /// Stage C: performs optional capability discovery after Stage B has validated every mandatory
    /// feature, queue role, and descriptor-indexing subfeature.
    /// </summary>
    public static D3D12FeatureSnapshot QueryOptionalFeatures(
        ID3D12Device* device,
        in D3D12RequiredFeatureSnapshot required)
    {
        if (device == null)
            throw new ArgumentNullException(nameof(device));

        D3D12FeatureSnapshot requiredFeatures = required.Features;
        D3D12FeatureQueryMask queried = required.QueriedFeatureMask;

        FeatureDataD3D12Options2 options2 = default;
        bool hasOptions2 = (queried & D3D12FeatureQueryMask.Options2) != 0
            ? requiredFeatures.DepthBoundsTest
            : TryQueryOptionalVersionedFeature(device, D3D12Feature.D3D12Options2, ref options2,
                "ID3D12Device::CheckFeatureSupport(D3D12_OPTIONS2)");
        bool depthBoundsTest = (queried & D3D12FeatureQueryMask.Options2) != 0
            ? requiredFeatures.DepthBoundsTest
            : hasOptions2 && options2.DepthBoundsTestSupported;

        FeatureDataD3D12Options3 options3 = default;
        bool hasOptions3 = TryQueryOptionalVersionedFeature(device, D3D12Feature.D3D12Options3, ref options3,
            "ID3D12Device::CheckFeatureSupport(D3D12_OPTIONS3)");

        FeatureDataD3D12Options5 options5 = default;
        bool hasOptions5 = (queried & D3D12FeatureQueryMask.Options5) != 0
            ? true
            : TryQueryOptionalVersionedFeature(device, D3D12Feature.D3D12Options5, ref options5,
                "ID3D12Device::CheckFeatureSupport(D3D12_OPTIONS5)");
        uint rayTracingTier = (queried & D3D12FeatureQueryMask.Options5) != 0
            ? requiredFeatures.RayTracingTier
            : hasOptions5 ? (uint)options5.RaytracingTier : 0;

        FeatureDataD3D12Options6 options6 = default;
        bool hasOptions6 = (queried & D3D12FeatureQueryMask.Options6) != 0
            ? true
            : TryQueryOptionalVersionedFeature(device, D3D12Feature.D3D12Options6, ref options6,
                "ID3D12Device::CheckFeatureSupport(D3D12_OPTIONS6)");
        uint variableShadingRateTier = (queried & D3D12FeatureQueryMask.Options6) != 0
            ? requiredFeatures.VariableShadingRateTier
            : hasOptions6 ? (uint)options6.VariableShadingRateTier : 0;

        FeatureDataD3D12Options7 options7 = default;
        bool hasOptions7 = (queried & D3D12FeatureQueryMask.Options7) != 0
            ? true
            : TryQueryOptionalVersionedFeature(device, D3D12Feature.D3D12Options7, ref options7,
                "ID3D12Device::CheckFeatureSupport(D3D12_OPTIONS7)");
        uint meshShaderTier = (queried & D3D12FeatureQueryMask.Options7) != 0
            ? requiredFeatures.MeshShaderTier
            : hasOptions7 ? (uint)options7.MeshShaderTier : 0;

        FeatureDataGpuVirtualAddressSupport virtualAddress = default;
        bool hasVirtualAddress = TryQuery(device, D3D12Feature.GpuVirtualAddressSupport, ref virtualAddress,
            "ID3D12Device::CheckFeatureSupport(GPU_VIRTUAL_ADDRESS_SUPPORT)");

        FeatureDataFeatureLevels featureLevels = default;
        D3DFeatureLevel* requestedLevels = stackalloc D3DFeatureLevel[]
        {
            D3DFeatureLevel.Level110, D3DFeatureLevel.Level111,
            D3DFeatureLevel.Level120, D3DFeatureLevel.Level121, D3DFeatureLevel.Level122
        };
        featureLevels.NumFeatureLevels = 5;
        featureLevels.PFeatureLevelsRequested = requestedLevels;
        uint highestFeatureLevel = (uint)D3DFeatureLevel.Level110;
        if (TryQuery(device, D3D12Feature.FeatureLevels, ref featureLevels,
                "ID3D12Device::CheckFeatureSupport(FEATURE_LEVELS)"))
            highestFeatureLevel = (uint)featureLevels.MaxSupportedFeatureLevel;

        nint deviceHandle = (nint)device;
        D3DShaderModel highestShaderModel = SelectHighestSupportedVersion(
            ShaderModelQueryOrder,
            candidate =>
            {
                FeatureDataShaderModel data = new() { HighestShaderModel = candidate };
                bool supported = TryQueryVersionCandidate((ID3D12Device*)deviceHandle, D3D12Feature.ShaderModel, ref data,
                    $"ID3D12Device::CheckFeatureSupport(SHADER_MODEL {candidate})");
                return (supported, data.HighestShaderModel);
            },
            D3DShaderModel.ShaderModelNone);

        D3DRootSignatureVersion highestRootSignature = SelectHighestSupportedVersion(
            RootSignatureQueryOrder,
            candidate =>
            {
                FeatureDataRootSignature data = new() { HighestVersion = candidate };
                bool supported = TryQueryVersionCandidate((ID3D12Device*)deviceHandle, D3D12Feature.RootSignature, ref data,
                    $"ID3D12Device::CheckFeatureSupport(ROOT_SIGNATURE {candidate})");
                return (supported, data.HighestVersion);
            },
            (D3DRootSignatureVersion)0);

        GraphicsQueueCapabilities queues = QueryRemainingQueueCapabilities(
            device, required.CheckedQueueCapabilities, requiredFeatures.QueueCapabilities);

        return new D3D12FeatureSnapshot(
            highestFeatureLevel,
            requiredFeatures.ResourceBindingTier,
            requiredFeatures.TiledResourcesTier,
            requiredFeatures.ConservativeRasterizationTier,
            rayTracingTier,
            variableShadingRateTier,
            meshShaderTier,
            requiredFeatures.LogicOperations,
            depthBoundsTest,
            hasOptions3 && options3.CopyQueueTimestampQueriesSupported,
            hasVirtualAddress ? virtualAddress.MaxGPUVirtualAddressBitsPerResource : 0,
            hasVirtualAddress ? virtualAddress.MaxGPUVirtualAddressBitsPerProcess : 0,
            (uint)highestShaderModel,
            (uint)highestRootSignature,
            queues);
    }

    public static GraphicsDeviceCapabilities QueryCapabilities(
        ID3D12Device* device,
        in D3D12FeatureSnapshot features)
    {
        if (device == null)
            throw new ArgumentNullException(nameof(device));

        List<GraphicsFormatCapabilities> formats = new(MappableFormats.Length);
        foreach (GraphicsFormat format in MappableFormats)
        {
            if (!D3D12FormatMapper.TryGetDxgiFormat(format, out Format dxgiFormat))
                continue;
            bool asVertex = D3D12FormatMapper.SupportsAccelerationStructureVertex(format, features.RayTracingTier);
            FeatureDataFormatSupport data = new() { Format = dxgiFormat };
            bool formatQuerySucceeded = TryQuery(device, D3D12Feature.FormatSupport, ref data,
                $"ID3D12Device::CheckFeatureSupport(FORMAT_SUPPORT, {format})");
            if (!ShouldIncludeFormatCapability(
                    formatQuerySucceeded, data.Support1, data.Support2, asVertex))
                continue;
            GraphicsFormatSupport support = D3D12FormatMapper.MapSupport(
                format, data.Support1, data.Support2, asVertex);
            GraphicsSampleCountFlags samples = QuerySampleCounts(device, dxgiFormat);
            // Preserve independently verified buffer/vertex/storage support even when the optional
            // multisample query reports no quality levels for this format.
            if (support != GraphicsFormatSupport.None)
                formats.Add(new GraphicsFormatCapabilities(format, support, samples));
        }

        return new GraphicsDeviceCapabilities(
            features.SupportedFeatures,
            features.QueueCapabilities,
            D3D12CapabilityMapper.CreateLimits(features),
            CollectionsMarshal.AsSpan(formats),
            features.SupportedDescriptorIndexing);
    }

    private static GraphicsQueueCapabilities QueryRequiredQueueCapabilities(
        ID3D12Device* device,
        GraphicsQueueCapabilities required,
        out GraphicsQueueCapabilities checkedQueues)
    {
        GraphicsQueueCapabilities queues = GraphicsQueueCapabilities.None;
        checkedQueues = GraphicsQueueCapabilities.None;

        if ((required & (GraphicsQueueCapabilities.Graphics | GraphicsQueueCapabilities.Present)) != 0)
        {
            checkedQueues |= GraphicsQueueCapabilities.Graphics | GraphicsQueueCapabilities.Present;
            if (SupportsCommandListType(device, CommandListType.Direct))
                queues |= GraphicsQueueCapabilities.Graphics | GraphicsQueueCapabilities.Present;
        }
        if ((required & GraphicsQueueCapabilities.Compute) != 0)
        {
            checkedQueues |= GraphicsQueueCapabilities.Compute;
            if (SupportsCommandListType(device, CommandListType.Compute))
                queues |= GraphicsQueueCapabilities.Compute;
        }
        if ((required & GraphicsQueueCapabilities.Copy) != 0)
        {
            checkedQueues |= GraphicsQueueCapabilities.Copy;
            if (SupportsCommandListType(device, CommandListType.Copy))
                queues |= GraphicsQueueCapabilities.Copy;
        }

        return queues;
    }

    private static GraphicsQueueCapabilities QueryRemainingQueueCapabilities(
        ID3D12Device* device,
        GraphicsQueueCapabilities checkedQueues,
        GraphicsQueueCapabilities supportedQueues)
    {
        GraphicsQueueCapabilities queues = supportedQueues;
        if ((checkedQueues & (GraphicsQueueCapabilities.Graphics | GraphicsQueueCapabilities.Present)) == 0 &&
            SupportsCommandListType(device, CommandListType.Direct))
            queues |= GraphicsQueueCapabilities.Graphics | GraphicsQueueCapabilities.Present;
        if ((checkedQueues & GraphicsQueueCapabilities.Compute) == 0 &&
            SupportsCommandListType(device, CommandListType.Compute))
            queues |= GraphicsQueueCapabilities.Compute;
        if ((checkedQueues & GraphicsQueueCapabilities.Copy) == 0 &&
            SupportsCommandListType(device, CommandListType.Copy))
            queues |= GraphicsQueueCapabilities.Copy;
        return queues;
    }

    private static bool SupportsCommandListType(ID3D12Device* device, CommandListType type)
    {
        // COMMAND_QUEUE_PRIORITY reports priority support, not whether a queue of this type can
        // actually be created. Probe native queue creation and immediately release the temporary
        // queue. This establishes logical queue availability only; it does not prove a dedicated
        // hardware engine or any asynchronous-concurrency guarantee.
        CommandQueueDesc description = new(
            type,
            (int)CommandQueuePriority.Normal,
            CommandQueueFlags.None,
            nodeMask: 0);
        Guid queueIid = ID3D12CommandQueue.Guid;
        void* queue = null;
        int result = device->CreateCommandQueue(&description, &queueIid, &queue);

        if (result >= 0)
        {
            if (queue == null)
                throw new GraphicsException(
                    $"ID3D12Device::CreateCommandQueue({type}) succeeded without returning ID3D12CommandQueue.");

            try
            {
                return true;
            }
            finally
            {
                ((IUnknown*)queue)->Release();
            }
        }

        if (queue != null)
            ((IUnknown*)queue)->Release();

        if (IsQueueCreationUnsupported(result))
            return false;

        D3D12HResult.ThrowIfFailed(result, $"ID3D12Device::CreateCommandQueue({type})");
        return false;
    }

    private static GraphicsSampleCountFlags QuerySampleCounts(ID3D12Device* device, Format format) =>
        QuerySampleCounts(
            sampleCount =>
            {
                FeatureDataMultisampleQualityLevels data = new()
                {
                    Format = format,
                    SampleCount = sampleCount,
                    Flags = MultisampleQualityLevelFlags.None
                };
                int result = device->CheckFeatureSupport(
                    D3D12Feature.MultisampleQualityLevels, &data,
                    (uint)sizeof(FeatureDataMultisampleQualityLevels));
                return (result, data.NumQualityLevels);
            },
            format.ToString());

    /// <summary>
    /// Queries only valid D3D12 sample counts (1, 2, 4, 8, 16 and 32). A successful query with
    /// zero quality levels means that format/sample pair is unsupported. Any failed HRESULT,
    /// including E_INVALIDARG, indicates a malformed query or unexpected native failure and is
    /// preserved rather than being treated as an unsupported pair.
    /// </summary>
    internal static GraphicsSampleCountFlags QuerySampleCounts(
        Func<uint, (int Result, uint QualityLevelCount)> query,
        string formatName)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentException.ThrowIfNullOrWhiteSpace(formatName);

        uint supported = 0;
        ReadOnlySpan<uint> candidates = [1, 2, 4, 8, 16, MaxMultisampleSampleCount];
        foreach (uint sampleCount in candidates)
        {
            (int result, uint qualityLevels) = query(sampleCount);
            D3D12HResult.ThrowIfFailed(
                result,
                $"ID3D12Device::CheckFeatureSupport(MULTISAMPLE_QUALITY_LEVELS, {formatName}, {sampleCount})");
            if (HasSampleQualityLevels(sampleCount, qualityLevels))
                supported |= sampleCount;
        }

        return D3D12FormatMapper.MapSampleCounts(supported);
    }

    private static readonly D3DShaderModel[] ShaderModelCandidates =
    [
        D3DShaderModel.ShaderModel69, D3DShaderModel.ShaderModel68, D3DShaderModel.ShaderModel67,
        D3DShaderModel.ShaderModel66, D3DShaderModel.ShaderModel65, D3DShaderModel.ShaderModel64,
        D3DShaderModel.ShaderModel63, D3DShaderModel.ShaderModel62, D3DShaderModel.ShaderModel61,
        D3DShaderModel.ShaderModel60, D3DShaderModel.ShaderModel51
    ];

    private static readonly D3DRootSignatureVersion[] RootSignatureCandidates =
    [
        D3DRootSignatureVersion.Version12,
        D3DRootSignatureVersion.Version11,
        D3DRootSignatureVersion.Version10
    ];

    internal static ReadOnlySpan<D3DShaderModel> ShaderModelQueryOrder => ShaderModelCandidates;
    internal static ReadOnlySpan<D3DRootSignatureVersion> RootSignatureQueryOrder => RootSignatureCandidates;

    internal static T SelectHighestSupportedVersion<T>(
        ReadOnlySpan<T> candidates,
        Func<T, (bool Supported, T Value)> probe,
        T unsupportedValue)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(probe);
        foreach (T candidate in candidates)
        {
            (bool supported, T value) = probe(candidate);
            if (supported)
                return value;
        }

        return unsupportedValue;
    }

    internal static bool HasSampleQualityLevels(uint sampleCount, uint qualityLevelCount) =>
        qualityLevelCount != 0 &&
        sampleCount is 1 or 2 or 4 or 8 or 16 or MaxMultisampleSampleCount;

    private static void QueryRequired<T>(ID3D12Device* device, D3D12Feature feature, ref T data, string operation)
        where T : unmanaged
    {
        _ = TryQuery(device, feature, ref data, operation);
    }

    internal static bool ShouldIncludeFormatCapability(
        bool formatQuerySucceeded,
        FormatSupport1 support1,
        FormatSupport2 support2,
        bool supportsAccelerationStructureVertex) =>
        supportsAccelerationStructureVertex ||
        (formatQuerySucceeded &&
         (support1 != FormatSupport1.None || support2 != FormatSupport2.None));

    internal enum QueryFailurePolicy
    {
        Strict,
        OptionalVersionedFeature,
        VersionCandidate
    }

    private static bool TryQuery<T>(ID3D12Device* device, D3D12Feature feature, ref T data, string operation)
        where T : unmanaged =>
        TryQueryWithPolicy(device, feature, ref data, operation, QueryFailurePolicy.Strict);

    private static bool TryQueryOptionalVersionedFeature<T>(
        ID3D12Device* device, D3D12Feature feature, ref T data, string operation)
        where T : unmanaged =>
        TryQueryWithPolicy(device, feature, ref data, operation, QueryFailurePolicy.OptionalVersionedFeature);

    private static bool TryQueryVersionCandidate<T>(
        ID3D12Device* device, D3D12Feature feature, ref T data, string operation)
        where T : unmanaged =>
        TryQueryWithPolicy(device, feature, ref data, operation, QueryFailurePolicy.VersionCandidate);

    private static bool TryQueryWithPolicy<T>(
        ID3D12Device* device,
        D3D12Feature feature,
        ref T data,
        string operation,
        QueryFailurePolicy policy)
        where T : unmanaged
    {
        T nativeData = data;
        int result = device->CheckFeatureSupport(feature, &nativeData, (uint)sizeof(T));
        return TryCommitQueryResult(result, operation, nativeData, ref data, policy);
    }

    /// <summary>
    /// Applies a CheckFeatureSupport HRESULT using a policy scoped to the exact query family.
    /// E_INVALIDARG is accepted only for versioned optional structures and descending version
    /// candidates, where the runtime uses it to indicate an unknown feature structure/version.
    /// </summary>
    internal static bool TryCommitQueryResult<T>(
        int hresult,
        string operation,
        T nativeData,
        ref T destination,
        QueryFailurePolicy policy)
        where T : unmanaged
    {
        if (hresult >= 0)
        {
            destination = nativeData;
            return true;
        }

        bool mayTreatAsUnsupported =
            policy is QueryFailurePolicy.OptionalVersionedFeature or QueryFailurePolicy.VersionCandidate;
        if (mayTreatAsUnsupported && hresult == EInvalidArg)
            return false;

        D3D12HResult.ThrowIfFailed(hresult, operation);
        return false;
    }

    internal static bool IsQueueCreationUnsupported(int hresult) =>
        hresult == DxgiErrorUnsupported;
}

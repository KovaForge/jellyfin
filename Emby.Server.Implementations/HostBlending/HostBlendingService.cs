using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using Jellyfin.Data.Enums;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.HostBlending;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.HostBlending;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Emby.Server.Implementations.HostBlending;

/// <summary>
/// Probes host hardware, storage, and library characteristics and computes or applies compatible settings ("Host Blending").
/// </summary>
public sealed partial class HostBlendingService : IHostBlendingService
{
    private const long SixGiB = 6L * 1024 * 1024 * 1024;
    private static readonly TimeSpan _codecSummaryTtl = TimeSpan.FromMinutes(5);

    private readonly IServerConfigurationManager _config;
    private readonly IServerApplicationPaths _appPaths;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<HostBlendingService> _logger;
    private readonly Lock _codecCacheLock = new();

    private HostLibraryCodecSummary? _cachedCodecSummary;
    private DateTime _codecSummaryExpiresUtc;

    /// <summary>
    /// Initializes a new instance of the <see cref="HostBlendingService"/> class.
    /// </summary>
    /// <param name="config">The server configuration manager.</param>
    /// <param name="appPaths">The server application paths.</param>
    /// <param name="serviceProvider">The application service provider.</param>
    /// <param name="logger">The logger.</param>
    public HostBlendingService(
        IServerConfigurationManager config,
        IServerApplicationPaths appPaths,
        IServiceProvider serviceProvider,
        ILogger<HostBlendingService> logger)
    {
        _config = config;
        _appPaths = appPaths;
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    /// <inheritdoc />
    public HostBlendingReport Analyze()
    {
        var snapshot = ProbeHost();
        var current = ReadCurrentSettings();
        return AnalyzeSnapshot(snapshot, current);
    }

    /// <inheritdoc />
    public HostBlendingReport Apply(IReadOnlyCollection<string>? settingKeys = null)
    {
        var snapshot = ProbeHost();
        var current = ReadCurrentSettings();
        var report = AnalyzeSnapshot(snapshot, current);

        var selectedKeys = settingKeys is null || settingKeys.Count == 0
            ? new HashSet<string>(report.Settings.Select(s => s.Key), StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(settingKeys, StringComparer.OrdinalIgnoreCase);

        var recommendations = report.Settings.ToDictionary(s => s.Key, s => s.RecommendedValue, StringComparer.OrdinalIgnoreCase);
        var encodingOptions = _config.GetEncodingOptions();
        var serverConfig = _config.Configuration;
        var encodingChanged = false;
        var serverChanged = false;

        if (selectedKeys.Contains("HardwareAccelerationType")
            && recommendations.TryGetValue("HardwareAccelerationType", out var hwAccelValue)
            && Enum.TryParse<HardwareAccelerationType>(hwAccelValue, ignoreCase: true, out var hwAccel)
            && encodingOptions.HardwareAccelerationType != hwAccel)
        {
            encodingOptions.HardwareAccelerationType = hwAccel;
            encodingChanged = true;
        }

        if (selectedKeys.Contains("EnableThrottling")
            && recommendations.TryGetValue("EnableThrottling", out var throttlingValue)
            && bool.TryParse(throttlingValue, out var throttling)
            && encodingOptions.EnableThrottling != throttling)
        {
            encodingOptions.EnableThrottling = throttling;
            encodingChanged = true;
        }

        if (selectedKeys.Contains("EnableSegmentDeletion")
            && recommendations.TryGetValue("EnableSegmentDeletion", out var segDelValue)
            && bool.TryParse(segDelValue, out var segDel)
            && encodingOptions.EnableSegmentDeletion != segDel)
        {
            encodingOptions.EnableSegmentDeletion = segDel;
            encodingChanged = true;
        }

        if (selectedKeys.Contains("EncodingThreadCount")
            && recommendations.TryGetValue("EncodingThreadCount", out var threadsValue)
            && int.TryParse(threadsValue, CultureInfo.InvariantCulture, out var threads)
            && encodingOptions.EncodingThreadCount != threads)
        {
            encodingOptions.EncodingThreadCount = threads;
            encodingChanged = true;
        }

        if (selectedKeys.Contains("EncoderPreset")
            && recommendations.TryGetValue("EncoderPreset", out var presetValue)
            && Enum.TryParse<EncoderPreset>(presetValue, ignoreCase: true, out var preset)
            && encodingOptions.EncoderPreset != preset)
        {
            encodingOptions.EncoderPreset = preset;
            encodingChanged = true;
        }

        if (selectedKeys.Contains("ParallelImageEncodingLimit")
            && recommendations.TryGetValue("ParallelImageEncodingLimit", out var imgLimitValue)
            && int.TryParse(imgLimitValue, CultureInfo.InvariantCulture, out var imgLimit)
            && serverConfig.ParallelImageEncodingLimit != imgLimit)
        {
            serverConfig.ParallelImageEncodingLimit = imgLimit;
            serverChanged = true;
        }

        if (selectedKeys.Contains("LibraryScanFanoutConcurrency")
            && recommendations.TryGetValue("LibraryScanFanoutConcurrency", out var scanConcValue)
            && int.TryParse(scanConcValue, CultureInfo.InvariantCulture, out var scanConc)
            && serverConfig.LibraryScanFanoutConcurrency != scanConc)
        {
            serverConfig.LibraryScanFanoutConcurrency = scanConc;
            serverChanged = true;
        }

        if (selectedKeys.Contains("LibraryMetadataRefreshConcurrency")
            && recommendations.TryGetValue("LibraryMetadataRefreshConcurrency", out var metaConcValue)
            && int.TryParse(metaConcValue, CultureInfo.InvariantCulture, out var metaConc)
            && serverConfig.LibraryMetadataRefreshConcurrency != metaConc)
        {
            serverConfig.LibraryMetadataRefreshConcurrency = metaConc;
            serverChanged = true;
        }

        if (encodingChanged)
        {
            _config.SaveConfiguration("encoding", encodingOptions);
        }

        if (serverChanged)
        {
            _config.SaveConfiguration();
        }

        return AnalyzeSnapshot(snapshot, ReadCurrentSettings());
    }

    /// <inheritdoc />
    public bool ApplyDefaultsIfUnconfigured()
    {
        var encodingOptions = _config.GetEncodingOptions();
        var serverConfig = _config.Configuration;

        if (encodingOptions.HardwareAccelerationType != HardwareAccelerationType.none
            || encodingOptions.EncodingThreadCount != -1
            || serverConfig.ParallelImageEncodingLimit != 0)
        {
            return false;
        }

        Apply();
        _logger.LogInformation("Applied automatic Host Blending defaults for initial server onboarding");
        return true;
    }

    internal static HostBlendingReport AnalyzeSnapshot(HostHardwareSnapshot snapshot, CurrentHostSettings current)
    {
        var cpu = snapshot.Cpu;
        var gpus = snapshot.Gpus;
        var memory = snapshot.Memory;
        var storage = snapshot.Storage;
        var codecs = snapshot.LibraryCodecs;

        var hasModernNvidiaReady = gpus.Any(g => g.Vendor == "NVIDIA" && g.Capability == "ModernSupported" && g.RenderNodeAccessible);
        var hasModernIntelReady = gpus.Any(g => g.Vendor == "Intel" && g.Capability == "ModernSupported" && g.RenderNodeAccessible);
        var hasModernAmdReady = gpus.Any(g => g.Vendor == "AMD" && g.Capability == "ModernSupported" && g.RenderNodeAccessible);
        var hasModernGpuMissingNode = gpus.Any(g => g.Capability == "ModernSupported" && !g.RenderNodeAccessible);
        var hasLegacyOnlyGpu = gpus.Count > 0 && gpus.All(g => g.Capability == "LegacyUnsupported");

        string recommendedHw;
        string hwReason;
        if (hasModernNvidiaReady)
        {
            recommendedHw = HardwareAccelerationType.nvenc.ToString();
            hwReason = "Modern NVIDIA GPU and device node are available for NVENC hardware transcoding.";
        }
        else if (hasModernIntelReady)
        {
            recommendedHw = HardwareAccelerationType.qsv.ToString();
            hwReason = "Modern Intel Quick Sync GPU and /dev/dri render node are accessible.";
        }
        else if (hasModernAmdReady)
        {
            recommendedHw = HardwareAccelerationType.vaapi.ToString();
            hwReason = "Modern AMD GPU and /dev/dri render node are accessible for VAAPI transcoding.";
        }
        else
        {
            recommendedHw = HardwareAccelerationType.none.ToString();
            hwReason = hasLegacyOnlyGpu
                ? "Detected legacy GPU(s) lack modern QSV/NVENC support; CPU encoding + client Direct Play is cleaner and more reliable."
                : hasModernGpuMissingNode
                    ? "GPU detected on host but render device (/dev/dri or NVIDIA device) is not exposed to Jellyfin; using CPU fallback until mounted."
                    : "No supported hardware transcoding device is exposed; using CPU transcoding.";
        }

        var physicalCores = Math.Max(1, cpu.PhysicalCores);
        var logicalThreads = Math.Max(physicalCores, cpu.LogicalThreads);
        var isCpuTranscode = string.Equals(recommendedHw, nameof(HardwareAccelerationType.none), StringComparison.OrdinalIgnoreCase);

        var recommendedThrottling = isCpuTranscode || physicalCores <= 4;
        var throttlingReason = recommendedThrottling
            ? "Pauses ffmpeg once buffered ahead so CPU transcodes do not peg a 4-core or laptop CPU at 100% continuously."
            : "Abundant hardware resources available; throttling is optional.";

        const bool RecommendedSegDelete = true;
        const string SegDeleteReason = "Cleans up old HLS segments during playback to save SSD/tmpfs space.";

        var recommendedThreads = isCpuTranscode
            ? (logicalThreads >= 4 ? Math.Clamp(logicalThreads - 2, 2, 8) : Math.Max(1, logicalThreads))
            : 0;
        var threadsReason = isCpuTranscode
            ? $"Uses {recommendedThreads} of {logicalThreads} threads for ffmpeg, reserving headroom for API requests, SQLite, and SMB/Tailscale traffic."
            : "Lets hardware encoder choose optimal worker threads automatically (0 = Auto).";

        var recommendedPreset = !isCpuTranscode
            ? EncoderPreset.auto.ToString()
            : physicalCores < 4
                ? EncoderPreset.superfast.ToString()
                : (physicalCores <= 4 || !cpu.HasAvx2)
                    ? EncoderPreset.veryfast.ToString()
                    : EncoderPreset.auto.ToString();
        var presetReason = !isCpuTranscode
            ? "Hardware encoder handles presets automatically."
            : $"Balances real-time CPU transcode speed and thermals on a {physicalCores}-core ({cpu.IsaSummary}) CPU.";

        var recommendedImageLimit = Math.Clamp(physicalCores, 2, 6);
        var imageLimitReason = $"Matches physical core count ({physicalCores}) instead of hyperthreads ({logicalThreads}) to prevent poster bursts from stalling playback.";

        var recommendedScanFanout = storage.NetworkMediaMountCount > 0
            ? (physicalCores <= 4 ? 2 : 3)
            : Math.Clamp(physicalCores, 2, 6);
        var scanFanoutReason = storage.NetworkMediaMountCount > 0
            ? $"Caps concurrent folder scanning at {recommendedScanFanout} to avoid saturating NAS/SMB round-trips across {storage.NetworkMediaMountCount} network mount(s)."
            : $"Scales folder scan fanout cleanly with {physicalCores} local CPU core(s).";

        var recommendedMetaConcurrency = storage.NetworkMediaMountCount > 0
            ? (physicalCores <= 4 ? 2 : 3)
            : Math.Clamp(physicalCores, 2, 4);
        var metaConcurrencyReason = storage.NetworkMediaMountCount > 0
            ? "Keeps parallel metadata probing modest over CIFS/NFS shares while staying responsive."
            : "Matches local storage and CPU concurrency cleanly.";

        var settings = new List<HostBlendingSetting>
        {
            new(
                "HardwareAccelerationType",
                "Transcoding",
                "Hardware Acceleration",
                current.HardwareAccelerationType.ToString(),
                recommendedHw,
                string.Equals(current.HardwareAccelerationType.ToString(), recommendedHw, StringComparison.OrdinalIgnoreCase),
                hwReason),
            new(
                "EnableThrottling",
                "Transcoding",
                "Throttle Transcodes",
                FormatBool(current.EnableThrottling),
                FormatBool(recommendedThrottling),
                current.EnableThrottling == recommendedThrottling,
                throttlingReason),
            new(
                "EnableSegmentDeletion",
                "Transcoding",
                "Delete Old Segments",
                FormatBool(current.EnableSegmentDeletion),
                FormatBool(RecommendedSegDelete),
                current.EnableSegmentDeletion == RecommendedSegDelete,
                SegDeleteReason),
            new(
                "EncodingThreadCount",
                "Transcoding",
                "Transcoding Thread Count",
                current.EncodingThreadCount.ToString(CultureInfo.InvariantCulture),
                recommendedThreads.ToString(CultureInfo.InvariantCulture),
                current.EncodingThreadCount == recommendedThreads,
                threadsReason),
            new(
                "EncoderPreset",
                "Transcoding",
                "FFmpeg x264 Preset",
                current.EncoderPreset.ToString(),
                recommendedPreset,
                string.Equals(current.EncoderPreset.ToString(), recommendedPreset, StringComparison.OrdinalIgnoreCase),
                presetReason),
            new(
                "ParallelImageEncodingLimit",
                "Performance",
                "Parallel Image Encoding Limit",
                current.ParallelImageEncodingLimit.ToString(CultureInfo.InvariantCulture),
                recommendedImageLimit.ToString(CultureInfo.InvariantCulture),
                current.ParallelImageEncodingLimit == recommendedImageLimit,
                imageLimitReason),
            new(
                "LibraryScanFanoutConcurrency",
                "Library",
                "Library Scan Concurrency",
                current.LibraryScanFanoutConcurrency.ToString(CultureInfo.InvariantCulture),
                recommendedScanFanout.ToString(CultureInfo.InvariantCulture),
                current.LibraryScanFanoutConcurrency == recommendedScanFanout,
                scanFanoutReason),
            new(
                "LibraryMetadataRefreshConcurrency",
                "Library",
                "Metadata Refresh Concurrency",
                current.LibraryMetadataRefreshConcurrency.ToString(CultureInfo.InvariantCulture),
                recommendedMetaConcurrency.ToString(CultureInfo.InvariantCulture),
                current.LibraryMetadataRefreshConcurrency == recommendedMetaConcurrency,
                metaConcurrencyReason)
        };

        var tips = BuildHostTips(snapshot, recommendedHw);
        var archetype = DetermineArchetype(cpu, hasModernNvidiaReady, hasModernIntelReady, hasModernAmdReady, hasLegacyOnlyGpu, memory);
        var status = settings.All(s => s.AlreadyOptimal) ? "Blended" : "Needs Blending";

        return new HostBlendingReport(
            status,
            archetype,
            cpu,
            gpus,
            memory,
            storage,
            codecs,
            settings,
            tips);
    }

    private static string DetermineArchetype(
        HostCpuProfile cpu,
        bool hasModernNvidiaReady,
        bool hasModernIntelReady,
        bool hasModernAmdReady,
        bool hasLegacyOnlyGpu,
        HostMemoryProfile memory)
    {
        if (hasModernNvidiaReady)
        {
            return "NVIDIA NVENC Host";
        }

        if (hasModernIntelReady)
        {
            return "Modern Intel Quick Sync Host";
        }

        if (hasModernAmdReady)
        {
            return "AMD VAAPI Host";
        }

        if (cpu.Architecture.Contains("Arm", StringComparison.OrdinalIgnoreCase)
            || (memory.TotalBytes > 0 && memory.TotalBytes <= 4L * 1024 * 1024 * 1024))
        {
            return "ARM64 / Low-Memory Host";
        }

        if (hasLegacyOnlyGpu || (cpu.PhysicalCores <= 4 && !cpu.HasAvx2))
        {
            return "Legacy Laptop / Low-Power CPU (Direct-Play First)";
        }

        return "General x86-64 Host";
    }

    private static List<HostBlendingTip> BuildHostTips(HostHardwareSnapshot snapshot, string recommendedHw)
    {
        var tips = new List<HostBlendingTip>();
        var storage = snapshot.Storage;
        var memory = snapshot.Memory;
        var codecs = snapshot.LibraryCodecs;

        var missingNodeGpu = snapshot.Gpus.FirstOrDefault(g => g.Capability == "ModernSupported" && !g.RenderNodeAccessible);
        if (missingNodeGpu is not null)
        {
            var hint = missingNodeGpu.Vendor == "NVIDIA"
                ? "Enable NVIDIA Container Toolkit (`--gpus all`) so Jellyfin can use NVENC."
                : "Pass `--device /dev/dri:/dev/dri` in Docker Compose so Jellyfin can access the GPU render node.";
            tips.Add(new HostBlendingTip("warn", $"{missingNodeGpu.Name} is hidden from container", hint));
        }

        if (snapshot.Gpus.Count > 0 && snapshot.Gpus.All(g => g.Capability == "LegacyUnsupported"))
        {
            tips.Add(new HostBlendingTip(
                "info",
                "Legacy GPUs detected (Direct-Play First)",
                "Pre-Haswell Intel (HD 3000) and Fermi NVIDIA (GT 555M) GPUs lack modern hardware encoders. Prefer Direct Play clients like Swiftfin or Infuse so the CPU stays idle."));
        }

        if (string.Equals(storage.ConfigDeviceType, "HDD", StringComparison.OrdinalIgnoreCase)
            || string.Equals(storage.CacheDeviceType, "HDD", StringComparison.OrdinalIgnoreCase))
        {
            tips.Add(new HostBlendingTip(
                "warn",
                "Config or cache is on a spinning HDD",
                "Moving `/config` and `/cache` to an SSD dramatically speeds up SQLite library browsing and poster loading."));
        }
        else if (string.Equals(storage.ConfigDeviceType, "SSD", StringComparison.OrdinalIgnoreCase)
            && string.Equals(storage.CacheDeviceType, "SSD", StringComparison.OrdinalIgnoreCase))
        {
            tips.Add(new HostBlendingTip(
                "good",
                "Config and cache are SSD-backed",
                "Both `/config` (SQLite database & metadata) and `/cache` are running on solid-state storage."));
        }

        if (memory.AvailableBytes >= SixGiB && !storage.TranscodesOnTmpfs)
        {
            tips.Add(new HostBlendingTip(
                "info",
                "Plenty of free RAM for a transcode RAM disk",
                $"This host has {FormatGiB(memory.AvailableBytes)} available RAM. Mounting a 2–4 GB `tmpfs` at `/cache/transcodes` prevents SSD wear and speeds up seeks."));
        }

        if (storage.MinCifsActimeo.HasValue && storage.MinCifsActimeo.Value <= 5)
        {
            tips.Add(new HostBlendingTip(
                "info",
                $"CIFS mounts use actimeo={storage.MinCifsActimeo.Value}",
                "Raising `actimeo=30` on read-only NAS media mounts cuts directory metadata round-trips during library scans."));
        }

        if (storage.RealtimeMonitorEnabledOnNetworkLibraries)
        {
            tips.Add(new HostBlendingTip(
                "warn",
                "Realtime monitoring is enabled on a network library",
                "SMB/NFS shares generally do not forward inotify events reliably and can increase NAS chatter; disable Realtime Monitoring on network libraries."));
        }

        var legacyCount = codecs.Mpeg4Count + codecs.AviCount;
        if (codecs.SampledItemCount >= 20
            && string.Equals(recommendedHw, nameof(HardwareAccelerationType.none), StringComparison.OrdinalIgnoreCase)
            && (codecs.Mpeg4Count * 10) >= codecs.SampledItemCount)
        {
            tips.Add(new HostBlendingTip(
                "info",
                "Large legacy MPEG-4 / AVI library detected",
                $"{codecs.Mpeg4Count} MPEG-4 and {codecs.AviCount} AVI items found across {codecs.SampledItemCount} sampled items. Native Apple TV/mobile apps (Swiftfin / Infuse) Direct-Play these without CPU transcoding, whereas web browsers require CPU transcodes."));
        }

        return tips;
    }

    private static string FormatBool(bool value) => value ? "true" : "false";

    private static string FormatGiB(long bytes)
        => string.Format(CultureInfo.InvariantCulture, "{0:0.0} GiB", bytes / (1024.0 * 1024.0 * 1024.0));

    private HostHardwareSnapshot ProbeHost()
    {
        var cpu = ProbeCpu();
        var gpus = ProbeGpus();
        var memory = ProbeMemory();
        var storage = ProbeStorage();
        var codecs = GetLibraryCodecSummary();

        return new HostHardwareSnapshot(cpu, gpus, memory, storage, codecs);
    }

    private CurrentHostSettings ReadCurrentSettings()
    {
        var enc = _config.GetEncodingOptions();
        var srv = _config.Configuration;

        return new CurrentHostSettings(
            enc.HardwareAccelerationType,
            enc.EnableThrottling,
            enc.EnableSegmentDeletion,
            enc.EncodingThreadCount,
            enc.EncoderPreset,
            srv.ParallelImageEncodingLimit,
            srv.LibraryScanFanoutConcurrency,
            srv.LibraryMetadataRefreshConcurrency);
    }

    private HostCpuProfile ProbeCpu()
    {
        var arch = RuntimeInformation.OSArchitecture.ToString();
        var logicalThreads = Math.Max(1, Environment.ProcessorCount);
        var modelName = $"Generic {arch} CPU";
        var flags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var corePairs = new HashSet<string>(StringComparer.Ordinal);
        int? reportedCoresPerSocket = null;
        string? currentPhysicalId = null;

        try
        {
            if (File.Exists("/proc/cpuinfo"))
            {
                foreach (var line in File.ReadLines("/proc/cpuinfo"))
                {
                    if (string.IsNullOrWhiteSpace(line))
                    {
                        currentPhysicalId = null;
                        continue;
                    }

                    var colonIdx = line.IndexOf(':', StringComparison.Ordinal);
                    if (colonIdx <= 0)
                    {
                        continue;
                    }

                    var key = line[..colonIdx].Trim();
                    var val = line[(colonIdx + 1)..].Trim();

                    if (string.Equals(key, "model name", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(key, "Hardware", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!string.IsNullOrEmpty(val))
                        {
                            modelName = val;
                        }
                    }
                    else if (string.Equals(key, "physical id", StringComparison.OrdinalIgnoreCase))
                    {
                        currentPhysicalId = val;
                    }
                    else if (string.Equals(key, "core id", StringComparison.OrdinalIgnoreCase))
                    {
                        corePairs.Add($"{currentPhysicalId ?? "0"}:{val}");
                    }
                    else if (string.Equals(key, "cpu cores", StringComparison.OrdinalIgnoreCase)
                        && int.TryParse(val, CultureInfo.InvariantCulture, out var parsedCores)
                        && parsedCores > 0)
                    {
                        reportedCoresPerSocket = parsedCores;
                    }
                    else if (string.Equals(key, "flags", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(key, "Features", StringComparison.OrdinalIgnoreCase))
                    {
                        foreach (var flag in val.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                        {
                            flags.Add(flag);
                        }
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug(ex, "Could not inspect /proc/cpuinfo");
        }

        var physicalCores = corePairs.Count > 0
            ? corePairs.Count
            : reportedCoresPerSocket ?? logicalThreads;
        physicalCores = Math.Clamp(physicalCores, 1, logicalThreads);

        var hasAvx2 = flags.Contains("avx2");
        var hasAvx = flags.Contains("avx");
        var hasAes = flags.Contains("aes") || flags.Contains("aesni");
        var hasSse42 = flags.Contains("sse4_2");

        var isaParts = new List<string>();
        if (hasAvx2)
        {
            isaParts.Add("AVX2");
        }
        else if (hasAvx)
        {
            isaParts.Add("AVX");
        }

        if (hasSse42)
        {
            isaParts.Add("SSE4.2");
        }

        if (hasAes)
        {
            isaParts.Add("AES-NI");
        }

        if (flags.Contains("asimd") || flags.Contains("neon"))
        {
            isaParts.Add("NEON");
        }

        var isaSummary = isaParts.Count > 0 ? string.Join(" · ", isaParts) : arch;
        return new HostCpuProfile(modelName, arch, physicalCores, logicalThreads, hasAvx, hasAvx2, hasAes, isaSummary);
    }

    private List<HostGpuInfo> ProbeGpus()
    {
        var gpus = new List<HostGpuInfo>();
        var hasRenderNode = false;
        var hasNvidiaNode = false;

        try
        {
            hasRenderNode = Directory.Exists("/dev/dri")
                && Directory.EnumerateFiles("/dev/dri", "renderD*").Any();
            hasNvidiaNode = File.Exists("/dev/nvidia0");

            if (!Directory.Exists("/sys/class/drm"))
            {
                return gpus;
            }

            foreach (var dir in Directory.GetDirectories("/sys/class/drm", "card*")
                .OrderBy(d => d, StringComparer.Ordinal))
            {
                var cardName = Path.GetFileName(dir);
                if (cardName.Contains('-', StringComparison.Ordinal))
                {
                    continue;
                }

                var deviceDir = Path.Combine(dir, "device");
                var vendorPath = Path.Combine(deviceDir, "vendor");
                var devicePath = Path.Combine(deviceDir, "device");
                if (!File.Exists(vendorPath) || !File.Exists(devicePath))
                {
                    continue;
                }

                var vendorId = File.ReadAllText(vendorPath).Trim().ToLowerInvariant();
                var deviceId = File.ReadAllText(devicePath).Trim().ToLowerInvariant();
                var classified = ClassifyGpu(cardName, vendorId, deviceId, hasRenderNode, hasNvidiaNode);
                gpus.Add(classified);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug(ex, "Could not inspect /sys/class/drm GPU topology");
        }

        return gpus;
    }

    internal static HostGpuInfo ClassifyGpu(
        string cardName,
        string vendorId,
        string deviceId,
        bool hasRenderNode,
        bool hasNvidiaNode)
    {
        var normVendor = vendorId.Trim().ToLowerInvariant();
        var normDevice = deviceId.Trim().ToLowerInvariant();

        if (normVendor == "0x8086")
        {
            var isSandyOrIvy = normDevice.StartsWith("0x010", StringComparison.Ordinal)
                || normDevice.StartsWith("0x011", StringComparison.Ordinal)
                || normDevice.StartsWith("0x012", StringComparison.Ordinal)
                || normDevice.StartsWith("0x015", StringComparison.Ordinal)
                || normDevice.StartsWith("0x016", StringComparison.Ordinal);

            var name = normDevice switch
            {
                "0x0116" => "Intel HD Graphics 3000 (Sandy Bridge)",
                "0x0126" => "Intel HD Graphics 3000 (Sandy Bridge)",
                "0x0102" => "Intel HD Graphics 2000 (Sandy Bridge)",
                "0x0166" => "Intel HD Graphics 4000 (Ivy Bridge)",
                _ => isSandyOrIvy
                    ? $"Legacy Intel Graphics ({normDevice})"
                    : $"Intel Integrated Graphics ({normDevice})"
            };

            var capability = isSandyOrIvy ? "LegacyUnsupported" : "ModernSupported";
            var notes = isSandyOrIvy
                ? "2nd/3rd-gen Intel iGPU lacks modern Quick Sync / HEVC support."
                : hasRenderNode
                    ? "DRM render node available for Quick Sync (QSV)."
                    : "Mount /dev/dri into container to enable Quick Sync (QSV).";

            return new HostGpuInfo(cardName, "Intel", normVendor, normDevice, name, capability, !isSandyOrIvy && hasRenderNode, notes);
        }

        if (normVendor == "0x10de")
        {
            var hexPart = normDevice.StartsWith("0x", StringComparison.Ordinal) ? normDevice[2..] : normDevice;
            var isPreKepler = hexPart.StartsWith("0d", StringComparison.Ordinal)
                || hexPart.StartsWith("0e", StringComparison.Ordinal)
                || hexPart.StartsWith("10", StringComparison.Ordinal)
                || hexPart.StartsWith("12", StringComparison.Ordinal)
                || hexPart.StartsWith("0a", StringComparison.Ordinal)
                || hexPart.StartsWith("0c", StringComparison.Ordinal);

            var name = normDevice switch
            {
                "0x0dcd" => "NVIDIA GeForce GT 555M (Fermi)",
                _ => isPreKepler
                    ? $"Legacy NVIDIA GPU ({normDevice})"
                    : $"NVIDIA GPU ({normDevice})"
            };

            var capability = isPreKepler ? "LegacyUnsupported" : "ModernSupported";
            var notes = isPreKepler
                ? "Pre-Kepler/Fermi GPU predates NVENC hardware encoding."
                : hasNvidiaNode
                    ? "NVIDIA device exposed for NVENC."
                    : "Install/enable NVIDIA Container Toolkit for NVENC.";

            return new HostGpuInfo(cardName, "NVIDIA", normVendor, normDevice, name, capability, !isPreKepler && hasNvidiaNode, notes);
        }

        if (normVendor == "0x1002")
        {
            var name = $"AMD Radeon Graphics ({normDevice})";
            var notes = hasRenderNode
                ? "DRM render node available for VAAPI."
                : "Mount /dev/dri into container to enable VAAPI.";

            return new HostGpuInfo(cardName, "AMD", normVendor, normDevice, name, "ModernSupported", hasRenderNode, notes);
        }

        return new HostGpuInfo(cardName, normVendor, normVendor, normDevice, $"GPU ({normVendor}:{normDevice})", "Unknown", hasRenderNode, "Unclassified display adapter.");
    }

    private HostMemoryProfile ProbeMemory()
    {
        long totalBytes = 0;
        long availableBytes = 0;

        try
        {
            if (File.Exists("/proc/meminfo"))
            {
                foreach (var line in File.ReadLines("/proc/meminfo"))
                {
                    if (line.StartsWith("MemTotal:", StringComparison.OrdinalIgnoreCase))
                    {
                        totalBytes = ParseMemInfoKb(line) * 1024L;
                    }
                    else if (line.StartsWith("MemAvailable:", StringComparison.OrdinalIgnoreCase))
                    {
                        availableBytes = ParseMemInfoKb(line) * 1024L;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug(ex, "Could not inspect /proc/meminfo");
        }

        if (totalBytes <= 0)
        {
            var gcInfo = GC.GetGCMemoryInfo();
            totalBytes = gcInfo.TotalAvailableMemoryBytes;
            availableBytes = Math.Max(0, gcInfo.TotalAvailableMemoryBytes - GC.GetTotalMemory(false));
        }

        long dbSizeBytes = 0;
        try
        {
            var dbPath = Path.Combine(_appPaths.DataPath, "jellyfin.db");
            if (File.Exists(dbPath))
            {
                dbSizeBytes = new FileInfo(dbPath).Length;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug(ex, "Could not inspect jellyfin.db size");
        }

        var fitsInMemory = availableBytes > 0 && dbSizeBytes > 0 && (dbSizeBytes * 2L) < availableBytes;
        return new HostMemoryProfile(totalBytes, availableBytes, dbSizeBytes, fitsInMemory);
    }

    private static long ParseMemInfoKb(string line)
    {
        var match = MemInfoKbRegex().Match(line);
        return match.Success && long.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture, out var kb)
            ? kb
            : 0;
    }

    private HostStorageProfile ProbeStorage()
    {
        var mounts = ReadMounts();
        var configDeviceType = ClassifyStorageForPath(_appPaths.DataPath, mounts);
        var cacheDeviceType = ClassifyStorageForPath(_appPaths.CachePath, mounts);
        var transcodesPath = Path.Combine(_appPaths.CachePath, "transcodes");
        var transcodesMount = FindBestMount(transcodesPath, mounts) ?? FindBestMount(_appPaths.CachePath, mounts);
        var transcodesOnTmpfs = transcodesMount is not null
            && string.Equals(transcodesMount.FsType, "tmpfs", StringComparison.OrdinalIgnoreCase);

        var networkMounts = mounts
            .Where(m => m.FsType.Equals("cifs", StringComparison.OrdinalIgnoreCase)
                || m.FsType.Equals("smb3", StringComparison.OrdinalIgnoreCase)
                || m.FsType.StartsWith("nfs", StringComparison.OrdinalIgnoreCase))
            .ToList();

        int? minActimeo = null;
        foreach (var mount in networkMounts)
        {
            var actimeoMatch = ActimeoRegex().Match(mount.Options);
            if (actimeoMatch.Success && int.TryParse(actimeoMatch.Groups[1].Value, CultureInfo.InvariantCulture, out var value))
            {
                minActimeo = !minActimeo.HasValue ? value : Math.Min(minActimeo.Value, value);
            }
        }

        var realtimeOnNetwork = false;
        try
        {
            var libManager = _serviceProvider.GetService<ILibraryManager>();
            if (libManager is not null && networkMounts.Count > 0)
            {
                foreach (var folder in libManager.GetVirtualFolders())
                {
                    if (folder.LibraryOptions?.EnableRealtimeMonitor != true || folder.Locations is null)
                    {
                        continue;
                    }

                    if (folder.Locations.Any(loc => networkMounts.Any(m => IsUnderPath(loc, m.MountPoint))))
                    {
                        realtimeOnNetwork = true;
                        break;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            _logger.LogDebug(ex, "Could not inspect library realtime monitoring settings");
        }

        return new HostStorageProfile(
            configDeviceType,
            cacheDeviceType,
            transcodesOnTmpfs,
            networkMounts.Count,
            minActimeo,
            realtimeOnNetwork);
    }

    private List<MountEntry> ReadMounts()
    {
        var entries = new List<MountEntry>();
        try
        {
            if (!File.Exists("/proc/mounts"))
            {
                return entries;
            }

            foreach (var line in File.ReadLines("/proc/mounts"))
            {
                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 4)
                {
                    continue;
                }

                var mountPoint = parts[1].Replace("\\040", " ", StringComparison.Ordinal);
                entries.Add(new MountEntry(parts[0], mountPoint, parts[2], parts[3]));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug(ex, "Could not inspect /proc/mounts");
        }

        return entries;
    }

    private static MountEntry? FindBestMount(string path, List<MountEntry> mounts)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        return mounts
            .Where(m => IsUnderPath(path, m.MountPoint))
            .OrderByDescending(m => m.MountPoint.Length)
            .FirstOrDefault();
    }

    private static bool IsUnderPath(string path, string mountPoint)
    {
        if (mountPoint == "/")
        {
            return path.StartsWith('/');
        }

        return string.Equals(path, mountPoint, StringComparison.Ordinal)
            || path.StartsWith(mountPoint.TrimEnd('/') + "/", StringComparison.Ordinal);
    }

    private string ClassifyStorageForPath(string path, List<MountEntry> mounts)
    {
        var mount = FindBestMount(path, mounts);
        if (mount is null)
        {
            return "Unknown";
        }

        if (mount.FsType.Equals("cifs", StringComparison.OrdinalIgnoreCase)
            || mount.FsType.StartsWith("nfs", StringComparison.OrdinalIgnoreCase))
        {
            return "Network";
        }

        if (mount.FsType.Equals("tmpfs", StringComparison.OrdinalIgnoreCase))
        {
            return "RAM";
        }

        if (!mount.Device.StartsWith("/dev/", StringComparison.Ordinal))
        {
            return "Unknown";
        }

        var devName = Path.GetFileName(mount.Device);
        var blockName = ExtractBaseBlockDevice(devName);
        if (string.IsNullOrEmpty(blockName))
        {
            return "Unknown";
        }

        try
        {
            var rotationalPath = $"/sys/block/{blockName}/queue/rotational";
            if (File.Exists(rotationalPath))
            {
                var raw = File.ReadAllText(rotationalPath).Trim();
                return raw switch
                {
                    "0" => "SSD",
                    "1" => "HDD",
                    _ => "Unknown"
                };
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug(ex, "Could not read rotational flag for {BlockDevice}", blockName);
        }

        return "Unknown";
    }

    private static string ExtractBaseBlockDevice(string deviceName)
    {
        if (string.IsNullOrEmpty(deviceName))
        {
            return string.Empty;
        }

        var nvmeMatch = NvmeBaseRegex().Match(deviceName);
        if (nvmeMatch.Success)
        {
            return nvmeMatch.Groups[1].Value;
        }

        var diskMatch = DiskBaseRegex().Match(deviceName);
        if (diskMatch.Success)
        {
            return diskMatch.Groups[1].Value;
        }

        return deviceName;
    }

    private HostLibraryCodecSummary GetLibraryCodecSummary()
    {
        lock (_codecCacheLock)
        {
            if (_cachedCodecSummary is not null && DateTime.UtcNow < _codecSummaryExpiresUtc)
            {
                return _cachedCodecSummary;
            }
        }

        var sampled = 0;
        var h264 = 0;
        var mpeg4 = 0;
        var hevc = 0;
        var av1 = 0;
        var avi = 0;
        var hdr = 0;

        try
        {
            var libManager = _serviceProvider.GetService<ILibraryManager>();
            if (libManager is not null)
            {
                var items = libManager.GetItemList(new InternalItemsQuery
                {
                    IncludeItemTypes = [BaseItemKind.Movie, BaseItemKind.Episode],
                    IsVirtualItem = false,
                    Limit = 1000,
                    Recursive = true
                });

                foreach (var item in items)
                {
                    sampled++;
                    if (string.Equals(item.Container, "avi", StringComparison.OrdinalIgnoreCase))
                    {
                        avi++;
                    }

                    var streams = item.GetMediaStreams();
                    var video = streams.FirstOrDefault(s => s.Type == MediaStreamType.Video);
                    if (video is null)
                    {
                        continue;
                    }

                    var codec = (video.Codec ?? string.Empty).Trim().ToLowerInvariant();
                    if (codec is "h264" or "avc")
                    {
                        h264++;
                    }
                    else if (codec.Contains("mpeg4", StringComparison.Ordinal) || codec is "xvid" or "divx")
                    {
                        mpeg4++;
                    }
                    else if (codec is "hevc" or "h265")
                    {
                        hevc++;
                    }
                    else if (codec == "av1")
                    {
                        av1++;
                    }

                    if (video.VideoRange != VideoRange.SDR && video.VideoRange != VideoRange.Unknown)
                    {
                        hdr++;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            _logger.LogDebug(ex, "Could not sample library codecs");
        }

        var summary = new HostLibraryCodecSummary(sampled, h264, mpeg4, hevc, av1, avi, hdr);
        lock (_codecCacheLock)
        {
            _cachedCodecSummary = summary;
            _codecSummaryExpiresUtc = DateTime.UtcNow.Add(_codecSummaryTtl);
        }

        return summary;
    }

    [GeneratedRegex(@"(\d+)\s*kB", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MemInfoKbRegex();

    [GeneratedRegex(@"(?:^|,)actimeo=(\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ActimeoRegex();

    [GeneratedRegex(@"^(nvme\d+n\d+)p\d+$", RegexOptions.CultureInvariant)]
    private static partial Regex NvmeBaseRegex();

    [GeneratedRegex(@"^([a-z]+)\d+$", RegexOptions.CultureInvariant)]
    private static partial Regex DiskBaseRegex();

    internal sealed record HostHardwareSnapshot(
        HostCpuProfile Cpu,
        IReadOnlyList<HostGpuInfo> Gpus,
        HostMemoryProfile Memory,
        HostStorageProfile Storage,
        HostLibraryCodecSummary LibraryCodecs);

    internal sealed record CurrentHostSettings(
        HardwareAccelerationType HardwareAccelerationType,
        bool EnableThrottling,
        bool EnableSegmentDeletion,
        int EncodingThreadCount,
        EncoderPreset EncoderPreset,
        int ParallelImageEncodingLimit,
        int LibraryScanFanoutConcurrency,
        int LibraryMetadataRefreshConcurrency);

    private sealed record MountEntry(
        string Device,
        string MountPoint,
        string FsType,
        string Options);
}

using System;
using System.Collections.Generic;
using Emby.Server.Implementations.HostBlending;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.HostBlending;
using Xunit;
using static Emby.Server.Implementations.HostBlending.HostBlendingService;

namespace Jellyfin.Server.Implementations.Tests.HostBlending;

public class HostBlendingServiceTests
{
    private static CurrentHostSettings DefaultUpstreamSettings()
        => new(
            HardwareAccelerationType.none,
            EnableThrottling: false,
            EnableSegmentDeletion: false,
            EncodingThreadCount: -1,
            EncoderPreset.auto,
            ParallelImageEncodingLimit: 0,
            LibraryScanFanoutConcurrency: 0,
            LibraryMetadataRefreshConcurrency: 0);

    private static string GetValue(HostBlendingReport report, string key)
    {
        foreach (var setting in report.Settings)
        {
            if (string.Equals(setting.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                return setting.RecommendedValue;
            }
        }

        throw new KeyNotFoundException($"Setting {key} not found in report");
    }

    [Fact]
    public void AnalyzeSnapshot_LegacySandyBridgeAndFermiHost_RecommendsSafeDirectPlayFirstDefaults()
    {
        var snapshot = new HostHardwareSnapshot(
            new HostCpuProfile("Intel(R) Core(TM) i7-2630QM CPU @ 2.00GHz", "X64", 4, 8, true, false, true, "AVX · SSE4.2 · AES-NI"),
            [
                ClassifyGpu("card0", "0x10de", "0x0dcd", false, false),
                ClassifyGpu("card1", "0x8086", "0x0116", false, false)
            ],
            new HostMemoryProfile(16L * 1024 * 1024 * 1024, 10L * 1024 * 1024 * 1024, 380L * 1024 * 1024, true),
            new HostStorageProfile("SSD", "SSD", false, 9, 1, false),
            new HostLibraryCodecSummary(1000, 690, 290, 5, 0, 300, 3));

        var report = AnalyzeSnapshot(snapshot, DefaultUpstreamSettings());

        Assert.Equal("Needs Blending", report.SymbioteStatus);
        Assert.Equal("Legacy Laptop / Low-Power CPU (Direct-Play First)", report.HostArchetype);
        Assert.Equal("none", GetValue(report, "HardwareAccelerationType"));
        Assert.Equal("true", GetValue(report, "EnableThrottling"));
        Assert.Equal("true", GetValue(report, "EnableSegmentDeletion"));
        Assert.Equal("6", GetValue(report, "EncodingThreadCount"));
        Assert.Equal("veryfast", GetValue(report, "EncoderPreset"));
        Assert.Equal("4", GetValue(report, "ParallelImageEncodingLimit"));
        Assert.Equal("2", GetValue(report, "LibraryScanFanoutConcurrency"));
        Assert.Equal("2", GetValue(report, "LibraryMetadataRefreshConcurrency"));

        Assert.Contains(report.HostTips, t => t.Title.Contains("tmpfs", StringComparison.OrdinalIgnoreCase) || t.Detail.Contains("tmpfs", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(report.HostTips, t => t.Title.Contains("actimeo=1", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(report.HostTips, t => t.Title.Contains("MPEG-4", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(report.HostTips, t => t.Severity == "good" && t.Title.Contains("SSD", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void AnalyzeSnapshot_ModernIntelWithRenderNode_RecommendsQsv()
    {
        var snapshot = new HostHardwareSnapshot(
            new HostCpuProfile("Intel(R) Core(TM) i5-1240P", "X64", 12, 16, true, true, true, "AVX2 · SSE4.2 · AES-NI"),
            [ClassifyGpu("card0", "0x8086", "0x46a6", hasRenderNode: true, hasNvidiaNode: false)],
            new HostMemoryProfile(16L * 1024 * 1024 * 1024, 12L * 1024 * 1024 * 1024, 100L * 1024 * 1024, true),
            new HostStorageProfile("SSD", "SSD", true, 0, null, false),
            new HostLibraryCodecSummary(500, 400, 0, 100, 0, 0, 10));

        var report = AnalyzeSnapshot(snapshot, DefaultUpstreamSettings());

        Assert.Equal("Modern Intel Quick Sync Host", report.HostArchetype);
        Assert.Equal("qsv", GetValue(report, "HardwareAccelerationType"));
        Assert.Equal("auto", GetValue(report, "EncoderPreset"));
        Assert.Equal("0", GetValue(report, "EncodingThreadCount"));
        Assert.Equal("6", GetValue(report, "ParallelImageEncodingLimit"));
    }

    [Fact]
    public void AnalyzeSnapshot_ModernIntelWithoutRenderNode_WarnsAndFallsBackToCpu()
    {
        var snapshot = new HostHardwareSnapshot(
            new HostCpuProfile("Intel(R) N100", "X64", 4, 4, true, true, true, "AVX2 · SSE4.2 · AES-NI"),
            [ClassifyGpu("card0", "0x8086", "0x46d1", hasRenderNode: false, hasNvidiaNode: false)],
            new HostMemoryProfile(16L * 1024 * 1024 * 1024, 10L * 1024 * 1024 * 1024, 50L * 1024 * 1024, true),
            new HostStorageProfile("SSD", "SSD", false, 0, null, false),
            new HostLibraryCodecSummary(100, 100, 0, 0, 0, 0, 0));

        var report = AnalyzeSnapshot(snapshot, DefaultUpstreamSettings());

        Assert.Equal("none", GetValue(report, "HardwareAccelerationType"));
        Assert.Contains(report.HostTips, t => t.Severity == "warn" && t.Detail.Contains("/dev/dri", StringComparison.Ordinal));
    }

    [Fact]
    public void AnalyzeSnapshot_ModernNvidiaWithDevice_RecommendsNvenc()
    {
        var snapshot = new HostHardwareSnapshot(
            new HostCpuProfile("AMD Ryzen 7 5800X", "X64", 8, 16, true, true, true, "AVX2 · SSE4.2 · AES-NI"),
            [ClassifyGpu("card0", "0x10de", "0x2504", hasRenderNode: true, hasNvidiaNode: true)],
            new HostMemoryProfile(32L * 1024 * 1024 * 1024, 24L * 1024 * 1024 * 1024, 200L * 1024 * 1024, true),
            new HostStorageProfile("SSD", "SSD", true, 0, null, false),
            new HostLibraryCodecSummary(500, 300, 0, 200, 0, 0, 50));

        var report = AnalyzeSnapshot(snapshot, DefaultUpstreamSettings());

        Assert.Equal("NVIDIA NVENC Host", report.HostArchetype);
        Assert.Equal("nvenc", GetValue(report, "HardwareAccelerationType"));
    }

    [Fact]
    public void AnalyzeSnapshot_LowRamArmHddHost_WarnsHddAndSkipsTmpfsTip()
    {
        var snapshot = new HostHardwareSnapshot(
            new HostCpuProfile("Raspberry Pi 4 Cortex-A72", "Arm64", 4, 4, false, false, false, "NEON"),
            [],
            new HostMemoryProfile(4L * 1024 * 1024 * 1024, 2L * 1024 * 1024 * 1024, 120L * 1024 * 1024, true),
            new HostStorageProfile("HDD", "HDD", false, 1, 30, true),
            new HostLibraryCodecSummary(200, 190, 0, 10, 0, 0, 0));

        var report = AnalyzeSnapshot(snapshot, DefaultUpstreamSettings());

        Assert.Equal("ARM64 / Low-Memory Host", report.HostArchetype);
        Assert.Equal("none", GetValue(report, "HardwareAccelerationType"));
        Assert.Equal("2", GetValue(report, "EncodingThreadCount"));
        Assert.Equal("veryfast", GetValue(report, "EncoderPreset"));
        Assert.Contains(report.HostTips, t => t.Severity == "warn" && t.Title.Contains("HDD", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(report.HostTips, t => t.Severity == "warn" && t.Title.Contains("Realtime monitoring", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(report.HostTips, t => t.Detail.Contains("tmpfs", StringComparison.OrdinalIgnoreCase));
    }
}

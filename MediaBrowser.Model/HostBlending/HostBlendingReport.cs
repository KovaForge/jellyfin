using System.Collections.Generic;

namespace MediaBrowser.Model.HostBlending;

/// <summary>
/// Full host compatibility and adaptation report ("Host Blending") for Jellyfin.
/// </summary>
public sealed class HostBlendingReport
{
    /// <summary>
    /// Initializes a new instance of the <see cref="HostBlendingReport"/> class.
    /// </summary>
    /// <param name="symbioteStatus">Overall status (<c>Blended</c> or <c>Needs Blending</c>).</param>
    /// <param name="hostArchetype">Human-readable archetype describing the host hardware.</param>
    /// <param name="cpu">Detected CPU profile.</param>
    /// <param name="gpus">Detected GPU devices.</param>
    /// <param name="memory">Detected RAM and database footprint profile.</param>
    /// <param name="storage">Detected storage and network mount profile.</param>
    /// <param name="libraryCodecs">Summary of sampled library codecs.</param>
    /// <param name="settings">Actionable Jellyfin configuration settings compared against host recommendations.</param>
    /// <param name="hostTips">Host-level recommendations outside Jellyfin's config files.</param>
    public HostBlendingReport(
        string symbioteStatus,
        string hostArchetype,
        HostCpuProfile cpu,
        IReadOnlyList<HostGpuInfo> gpus,
        HostMemoryProfile memory,
        HostStorageProfile storage,
        HostLibraryCodecSummary libraryCodecs,
        IReadOnlyList<HostBlendingSetting> settings,
        IReadOnlyList<HostBlendingTip> hostTips)
    {
        SymbioteStatus = symbioteStatus;
        HostArchetype = hostArchetype;
        Cpu = cpu;
        Gpus = gpus;
        Memory = memory;
        Storage = storage;
        LibraryCodecs = libraryCodecs;
        Settings = settings;
        HostTips = hostTips;
    }

    /// <summary>
    /// Gets the overall blending status (<c>Blended</c> or <c>Needs Blending</c>).
    /// </summary>
    public string SymbioteStatus { get; }

    /// <summary>
    /// Gets the detected host hardware archetype.
    /// </summary>
    public string HostArchetype { get; }

    /// <summary>
    /// Gets the detected CPU profile.
    /// </summary>
    public HostCpuProfile Cpu { get; }

    /// <summary>
    /// Gets the detected GPUs.
    /// </summary>
    public IReadOnlyList<HostGpuInfo> Gpus { get; }

    /// <summary>
    /// Gets the memory profile.
    /// </summary>
    public HostMemoryProfile Memory { get; }

    /// <summary>
    /// Gets the storage and mount profile.
    /// </summary>
    public HostStorageProfile Storage { get; }

    /// <summary>
    /// Gets the sampled library codec summary.
    /// </summary>
    public HostLibraryCodecSummary LibraryCodecs { get; }

    /// <summary>
    /// Gets the setting comparisons and recommendations.
    /// </summary>
    public IReadOnlyList<HostBlendingSetting> Settings { get; }

    /// <summary>
    /// Gets the host-level advisory tips.
    /// </summary>
    public IReadOnlyList<HostBlendingTip> HostTips { get; }
}

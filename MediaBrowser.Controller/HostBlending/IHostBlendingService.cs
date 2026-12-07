using System.Collections.Generic;
using MediaBrowser.Model.HostBlending;

namespace MediaBrowser.Controller.HostBlending;

/// <summary>
/// Probes the host PC hardware and adapts Jellyfin configuration ("Host Blending").
/// </summary>
public interface IHostBlendingService
{
    /// <summary>
    /// Inspects the host hardware, storage, and library profile and returns compatibility recommendations.
    /// </summary>
    /// <returns>The <see cref="HostBlendingReport"/>.</returns>
    HostBlendingReport Analyze();

    /// <summary>
    /// Applies host-recommended settings (all non-optimal settings or a selected subset) and returns the updated report.
    /// </summary>
    /// <param name="settingKeys">Optional setting keys to apply. When null or empty, all recommended settings are applied.</param>
    /// <returns>The refreshed <see cref="HostBlendingReport"/>.</returns>
    HostBlendingReport Apply(IReadOnlyCollection<string>? settingKeys = null);

    /// <summary>
    /// Applies safe host-adapted defaults during initial onboarding when key performance settings are still at upstream defaults.
    /// </summary>
    /// <returns><c>true</c> if defaults were applied; otherwise <c>false</c>.</returns>
    bool ApplyDefaultsIfUnconfigured();
}

using System.Collections.Generic;

namespace MediaBrowser.Model.HostBlending;

/// <summary>
/// Request payload for applying Host Blending recommendations.
/// </summary>
public sealed class HostBlendingApplyRequest
{
    /// <summary>
    /// Gets or sets the optional subset of setting keys to apply. When null or empty, all recommended settings are applied.
    /// </summary>
    public IReadOnlyList<string>? SettingKeys { get; set; }
}

namespace MediaBrowser.Model.HostBlending;

/// <summary>
/// Represents one tunable Jellyfin setting evaluated against the host hardware.
/// </summary>
public sealed class HostBlendingSetting
{
    /// <summary>
    /// Initializes a new instance of the <see cref="HostBlendingSetting"/> class.
    /// </summary>
    /// <param name="key">Unique setting key.</param>
    /// <param name="section">Settings section name (e.g. Transcoding, Performance, Library).</param>
    /// <param name="label">Human-readable label.</param>
    /// <param name="currentValue">Current configured value.</param>
    /// <param name="recommendedValue">Host-recommended value.</param>
    /// <param name="alreadyOptimal">Whether current matches recommended.</param>
    /// <param name="reason">Explanation for the recommendation.</param>
    public HostBlendingSetting(
        string key,
        string section,
        string label,
        string currentValue,
        string recommendedValue,
        bool alreadyOptimal,
        string reason)
    {
        Key = key;
        Section = section;
        Label = label;
        CurrentValue = currentValue;
        RecommendedValue = recommendedValue;
        AlreadyOptimal = alreadyOptimal;
        Reason = reason;
    }

    /// <summary>
    /// Gets the unique setting key.
    /// </summary>
    public string Key { get; }

    /// <summary>
    /// Gets the settings section.
    /// </summary>
    public string Section { get; }

    /// <summary>
    /// Gets the human-readable setting label.
    /// </summary>
    public string Label { get; }

    /// <summary>
    /// Gets the current value.
    /// </summary>
    public string CurrentValue { get; }

    /// <summary>
    /// Gets the recommended value.
    /// </summary>
    public string RecommendedValue { get; }

    /// <summary>
    /// Gets a value indicating whether the setting already matches the host recommendation.
    /// </summary>
    public bool AlreadyOptimal { get; }

    /// <summary>
    /// Gets the rationale for the recommendation.
    /// </summary>
    public string Reason { get; }
}

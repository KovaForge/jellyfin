namespace MediaBrowser.Model.HostBlending;

/// <summary>
/// Detected storage and network mount characteristics.
/// </summary>
public sealed class HostStorageProfile
{
    /// <summary>
    /// Initializes a new instance of the <see cref="HostStorageProfile"/> class.
    /// </summary>
    /// <param name="configDeviceType">Config volume backing storage type (<c>SSD</c>, <c>HDD</c>, or <c>Unknown</c>).</param>
    /// <param name="cacheDeviceType">Cache volume backing storage type (<c>SSD</c>, <c>HDD</c>, or <c>Unknown</c>).</param>
    /// <param name="transcodesOnTmpfs">Whether the transcodes path is mounted on <c>tmpfs</c>.</param>
    /// <param name="networkMediaMountCount">Number of CIFS/NFS media mounts detected.</param>
    /// <param name="minCifsActimeo">Minimum <c>actimeo</c> across CIFS mounts, if any.</param>
    /// <param name="realtimeMonitorEnabledOnNetworkLibraries">Whether any library using a network mount has realtime monitoring enabled.</param>
    public HostStorageProfile(
        string configDeviceType,
        string cacheDeviceType,
        bool transcodesOnTmpfs,
        int networkMediaMountCount,
        int? minCifsActimeo,
        bool realtimeMonitorEnabledOnNetworkLibraries)
    {
        ConfigDeviceType = configDeviceType;
        CacheDeviceType = cacheDeviceType;
        TranscodesOnTmpfs = transcodesOnTmpfs;
        NetworkMediaMountCount = networkMediaMountCount;
        MinCifsActimeo = minCifsActimeo;
        RealtimeMonitorEnabledOnNetworkLibraries = realtimeMonitorEnabledOnNetworkLibraries;
    }

    /// <summary>
    /// Gets the config storage backing type.
    /// </summary>
    public string ConfigDeviceType { get; }

    /// <summary>
    /// Gets the cache storage backing type.
    /// </summary>
    public string CacheDeviceType { get; }

    /// <summary>
    /// Gets a value indicating whether transcodes reside on <c>tmpfs</c>.
    /// </summary>
    public bool TranscodesOnTmpfs { get; }

    /// <summary>
    /// Gets the number of detected network media mounts.
    /// </summary>
    public int NetworkMediaMountCount { get; }

    /// <summary>
    /// Gets the lowest <c>actimeo</c> value across CIFS mounts, if present.
    /// </summary>
    public int? MinCifsActimeo { get; }

    /// <summary>
    /// Gets a value indicating whether realtime monitoring is enabled on any network-backed library.
    /// </summary>
    public bool RealtimeMonitorEnabledOnNetworkLibraries { get; }
}

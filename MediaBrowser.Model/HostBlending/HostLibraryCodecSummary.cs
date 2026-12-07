namespace MediaBrowser.Model.HostBlending;

/// <summary>
/// Summary of video codecs across sampled library items.
/// </summary>
public sealed class HostLibraryCodecSummary
{
    /// <summary>
    /// Initializes a new instance of the <see cref="HostLibraryCodecSummary"/> class.
    /// </summary>
    /// <param name="sampledItemCount">Number of sampled video items.</param>
    /// <param name="h264Count">Count of H.264 items.</param>
    /// <param name="mpeg4Count">Count of MPEG-4 / XviD / MS-MPEG4 items.</param>
    /// <param name="hevcCount">Count of HEVC items.</param>
    /// <param name="av1Count">Count of AV1 items.</param>
    /// <param name="aviCount">Count of AVI container items.</param>
    /// <param name="hdrCount">Count of HDR/Dolby Vision items.</param>
    public HostLibraryCodecSummary(
        int sampledItemCount,
        int h264Count,
        int mpeg4Count,
        int hevcCount,
        int av1Count,
        int aviCount,
        int hdrCount)
    {
        SampledItemCount = sampledItemCount;
        H264Count = h264Count;
        Mpeg4Count = mpeg4Count;
        HevcCount = hevcCount;
        Av1Count = av1Count;
        AviCount = aviCount;
        HdrCount = hdrCount;
    }

    /// <summary>
    /// Gets the sampled item count.
    /// </summary>
    public int SampledItemCount { get; }

    /// <summary>
    /// Gets the H.264 item count.
    /// </summary>
    public int H264Count { get; }

    /// <summary>
    /// Gets the legacy MPEG-4 item count.
    /// </summary>
    public int Mpeg4Count { get; }

    /// <summary>
    /// Gets the HEVC item count.
    /// </summary>
    public int HevcCount { get; }

    /// <summary>
    /// Gets the AV1 item count.
    /// </summary>
    public int Av1Count { get; }

    /// <summary>
    /// Gets the AVI container count.
    /// </summary>
    public int AviCount { get; }

    /// <summary>
    /// Gets the HDR item count.
    /// </summary>
    public int HdrCount { get; }
}

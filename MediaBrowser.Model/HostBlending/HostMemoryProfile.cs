namespace MediaBrowser.Model.HostBlending;

/// <summary>
/// Detected host memory and database footprint.
/// </summary>
public sealed class HostMemoryProfile
{
    /// <summary>
    /// Initializes a new instance of the <see cref="HostMemoryProfile"/> class.
    /// </summary>
    /// <param name="totalBytes">Total physical RAM in bytes.</param>
    /// <param name="availableBytes">Available RAM in bytes.</param>
    /// <param name="databaseSizeBytes">Size of <c>jellyfin.db</c> in bytes.</param>
    /// <param name="databaseFitsInMemory">Whether <c>jellyfin.db</c> fits comfortably in available RAM.</param>
    public HostMemoryProfile(
        long totalBytes,
        long availableBytes,
        long databaseSizeBytes,
        bool databaseFitsInMemory)
    {
        TotalBytes = totalBytes;
        AvailableBytes = availableBytes;
        DatabaseSizeBytes = databaseSizeBytes;
        DatabaseFitsInMemory = databaseFitsInMemory;
    }

    /// <summary>
    /// Gets total system RAM in bytes.
    /// </summary>
    public long TotalBytes { get; }

    /// <summary>
    /// Gets available system RAM in bytes.
    /// </summary>
    public long AvailableBytes { get; }

    /// <summary>
    /// Gets the size of the library database in bytes.
    /// </summary>
    public long DatabaseSizeBytes { get; }

    /// <summary>
    /// Gets a value indicating whether the database fits comfortably in available memory.
    /// </summary>
    public bool DatabaseFitsInMemory { get; }
}

namespace MediaBrowser.Model.HostBlending;

/// <summary>
/// Detected GPU hardware and container accessibility info.
/// </summary>
public sealed class HostGpuInfo
{
    /// <summary>
    /// Initializes a new instance of the <see cref="HostGpuInfo"/> class.
    /// </summary>
    /// <param name="card">DRM card identifier.</param>
    /// <param name="vendor">GPU vendor name.</param>
    /// <param name="vendorId">PCI vendor ID.</param>
    /// <param name="deviceId">PCI device ID.</param>
    /// <param name="name">Resolved GPU model name.</param>
    /// <param name="capability">Transcoding capability classification (<c>LegacyUnsupported</c>, <c>ModernSupported</c>, or <c>Unknown</c>).</param>
    /// <param name="renderNodeAccessible">Whether the corresponding render/device node is accessible inside the server environment.</param>
    /// <param name="notes">Explanatory notes for this GPU.</param>
    public HostGpuInfo(
        string card,
        string vendor,
        string vendorId,
        string deviceId,
        string name,
        string capability,
        bool renderNodeAccessible,
        string notes)
    {
        Card = card;
        Vendor = vendor;
        VendorId = vendorId;
        DeviceId = deviceId;
        Name = name;
        Capability = capability;
        RenderNodeAccessible = renderNodeAccessible;
        Notes = notes;
    }

    /// <summary>
    /// Gets the DRM card name.
    /// </summary>
    public string Card { get; }

    /// <summary>
    /// Gets the vendor name.
    /// </summary>
    public string Vendor { get; }

    /// <summary>
    /// Gets the PCI vendor ID.
    /// </summary>
    public string VendorId { get; }

    /// <summary>
    /// Gets the PCI device ID.
    /// </summary>
    public string DeviceId { get; }

    /// <summary>
    /// Gets the GPU model name.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the hardware acceleration capability category.
    /// </summary>
    public string Capability { get; }

    /// <summary>
    /// Gets a value indicating whether the GPU device node is accessible inside the server process.
    /// </summary>
    public bool RenderNodeAccessible { get; }

    /// <summary>
    /// Gets explanatory notes for this GPU.
    /// </summary>
    public string Notes { get; }
}

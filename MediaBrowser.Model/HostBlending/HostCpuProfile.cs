namespace MediaBrowser.Model.HostBlending;

/// <summary>
/// Detected host CPU capabilities.
/// </summary>
public sealed class HostCpuProfile
{
    /// <summary>
    /// Initializes a new instance of the <see cref="HostCpuProfile"/> class.
    /// </summary>
    /// <param name="modelName">The CPU model name.</param>
    /// <param name="architecture">The CPU architecture.</param>
    /// <param name="physicalCores">The physical core count.</param>
    /// <param name="logicalThreads">The logical thread count.</param>
    /// <param name="hasAvx">Whether AVX is supported.</param>
    /// <param name="hasAvx2">Whether AVX2 is supported.</param>
    /// <param name="hasAes">Whether hardware AES is supported.</param>
    /// <param name="isaSummary">Summary of notable instruction set extensions.</param>
    public HostCpuProfile(
        string modelName,
        string architecture,
        int physicalCores,
        int logicalThreads,
        bool hasAvx,
        bool hasAvx2,
        bool hasAes,
        string isaSummary)
    {
        ModelName = modelName;
        Architecture = architecture;
        PhysicalCores = physicalCores;
        LogicalThreads = logicalThreads;
        HasAvx = hasAvx;
        HasAvx2 = hasAvx2;
        HasAes = hasAes;
        IsaSummary = isaSummary;
    }

    /// <summary>
    /// Gets the CPU model name.
    /// </summary>
    public string ModelName { get; }

    /// <summary>
    /// Gets the architecture string.
    /// </summary>
    public string Architecture { get; }

    /// <summary>
    /// Gets the physical core count.
    /// </summary>
    public int PhysicalCores { get; }

    /// <summary>
    /// Gets the logical thread count.
    /// </summary>
    public int LogicalThreads { get; }

    /// <summary>
    /// Gets a value indicating whether AVX is available.
    /// </summary>
    public bool HasAvx { get; }

    /// <summary>
    /// Gets a value indicating whether AVX2 is available.
    /// </summary>
    public bool HasAvx2 { get; }

    /// <summary>
    /// Gets a value indicating whether hardware AES is available.
    /// </summary>
    public bool HasAes { get; }

    /// <summary>
    /// Gets a concise ISA summary.
    /// </summary>
    public string IsaSummary { get; }
}

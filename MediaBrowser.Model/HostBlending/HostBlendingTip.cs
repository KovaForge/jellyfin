namespace MediaBrowser.Model.HostBlending;

/// <summary>
/// Represents an advisory tip about the underlying host environment.
/// </summary>
public sealed class HostBlendingTip
{
    /// <summary>
    /// Initializes a new instance of the <see cref="HostBlendingTip"/> class.
    /// </summary>
    /// <param name="severity">Severity level (<c>info</c>, <c>warn</c>, or <c>good</c>).</param>
    /// <param name="title">Short tip title.</param>
    /// <param name="detail">Detailed guidance.</param>
    public HostBlendingTip(string severity, string title, string detail)
    {
        Severity = severity;
        Title = title;
        Detail = detail;
    }

    /// <summary>
    /// Gets the severity level (<c>info</c>, <c>warn</c>, or <c>good</c>).
    /// </summary>
    public string Severity { get; }

    /// <summary>
    /// Gets the tip title.
    /// </summary>
    public string Title { get; }

    /// <summary>
    /// Gets the detailed guidance.
    /// </summary>
    public string Detail { get; }
}

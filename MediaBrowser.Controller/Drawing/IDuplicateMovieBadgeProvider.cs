using MediaBrowser.Controller.Entities;

namespace MediaBrowser.Controller.Drawing;

/// <summary>
/// Resolves optional top-right badge text for duplicate movie items.
/// </summary>
public interface IDuplicateMovieBadgeProvider
{
    /// <summary>
    /// Gets the differentiating badge text for the specified item, or <c>null</c> if none applies.
    /// </summary>
    /// <param name="item">The library item.</param>
    /// <returns>The badge text, or <c>null</c>.</returns>
    string? GetBadgeText(BaseItem item);
}

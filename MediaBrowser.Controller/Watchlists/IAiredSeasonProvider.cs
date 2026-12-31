using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MediaBrowser.Controller.Watchlists;

/// <summary>
/// Looks up which seasons of a series have aired.
/// </summary>
public interface IAiredSeasonProvider
{
    /// <summary>
    /// Gets the numbers of the regular seasons that have aired.
    /// </summary>
    /// <param name="tmdbId">The TMDb series id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The season numbers, or <c>null</c> when they are unknown.</returns>
    Task<IReadOnlyCollection<int>?> GetAiredSeasonsAsync(string? tmdbId, CancellationToken cancellationToken);
}

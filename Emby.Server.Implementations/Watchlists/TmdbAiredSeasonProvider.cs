using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Watchlists;
using MediaBrowser.Providers.Plugins.Tmdb;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Emby.Server.Implementations.Watchlists;

/// <summary>
/// Looks up aired seasons through the bundled, cached TMDb client.
/// </summary>
public class TmdbAiredSeasonProvider : IAiredSeasonProvider
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(5);

    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<TmdbAiredSeasonProvider> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="TmdbAiredSeasonProvider"/> class.
    /// </summary>
    /// <param name="serviceProvider">The service provider.</param>
    /// <param name="logger">The logger.</param>
    public TmdbAiredSeasonProvider(IServiceProvider serviceProvider, ILogger<TmdbAiredSeasonProvider> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyCollection<int>?> GetAiredSeasonsAsync(string? tmdbId, CancellationToken cancellationToken)
    {
        if (!int.TryParse(tmdbId, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            return null;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_timeout);

        try
        {
            // The TMDb client reads its plugin's settings, which are loaded after this service is created.
            var client = _serviceProvider.GetRequiredService<TmdbClientManager>();
            var series = await client.GetSeriesAsync(id, null, null, null, timeout.Token).ConfigureAwait(false);
            var today = DateTime.UtcNow.Date;
            return series?.Seasons?
                .Where(season => season.SeasonNumber > 0 && season.EpisodeCount > 0 && season.AirDate <= today)
                .Select(season => season.SeasonNumber)
                .ToArray();
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Could not look up the aired seasons of TMDb series {TmdbId}", id);
            return null;
        }
    }
}

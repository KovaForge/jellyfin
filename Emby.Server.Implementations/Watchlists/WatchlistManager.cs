using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Extensions.Json;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Watchlists;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Watchlists;
using Microsoft.Extensions.Logging;

namespace Emby.Server.Implementations.Watchlists;

/// <summary>
/// Keeps one Watchlist file per profile and resolves availability on demand.
/// </summary>
public class WatchlistManager : IWatchlistManager
{
    private const string PosterUrlPrefix = "https://image.tmdb.org/";

    private static readonly string[] _matchProviders =
    [
        nameof(MetadataProvider.Tmdb),
        nameof(MetadataProvider.Imdb),
        nameof(MetadataProvider.Tvdb)
    ];

    private readonly ILibraryManager _libraryManager;
    private readonly IAiredSeasonProvider _airedSeasonProvider;
    private readonly ILogger<WatchlistManager> _logger;
    private readonly string _directory;
    private readonly Lock _lock = new();
    private readonly Dictionary<Guid, IReadOnlyList<WatchlistEntry>> _cache = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="WatchlistManager"/> class.
    /// </summary>
    /// <param name="applicationPaths">The application paths.</param>
    /// <param name="libraryManager">The library manager.</param>
    /// <param name="airedSeasonProvider">The aired season provider.</param>
    /// <param name="logger">The logger.</param>
    public WatchlistManager(
        IApplicationPaths applicationPaths,
        ILibraryManager libraryManager,
        IAiredSeasonProvider airedSeasonProvider,
        ILogger<WatchlistManager> logger)
    {
        _libraryManager = libraryManager;
        _airedSeasonProvider = airedSeasonProvider;
        _logger = logger;
        _directory = Path.Combine(applicationPaths.DataPath, "watchlists");
    }

    /// <inheritdoc />
    public bool HasEntries(User user)
    {
        try
        {
            return GetEntries(user).Count > 0;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // An unreadable file must not take the profile's libraries down with it.
            _logger.LogError(ex, "Could not read the Watchlist of user {UserId}", user.Id);
            return false;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<Guid> GetLibraryItemIds(User user)
        => Resolve(user)
            .Where(match => match.Item is not null)
            .Select(match => match.Item!.Id)
            .Distinct()
            .ToArray();

    /// <inheritdoc />
    public async Task<IReadOnlyList<WatchlistItemDto>> GetItemsAsync(User user, CancellationToken cancellationToken)
    {
        var canPlay = user.HasPermission(PermissionKind.EnableMediaPlayback);
        var matches = Resolve(user);

        return await Task.WhenAll(matches.Select(match => ToDtoAsync(match, user, canPlay, cancellationToken))).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void AddItem(User user, BaseItem item)
    {
        var entry = new WatchlistEntry
        {
            Id = Guid.NewGuid(),
            Name = item.Name,
            Type = item.GetBaseItemKind(),
            ProductionYear = item.ProductionYear,
            ProviderIds = SelectProviderIds(item.ProviderIds),
            DateAdded = DateTime.UtcNow
        };

        lock (_lock)
        {
            var entries = GetEntries(user);
            if (!entries.Any(existing => IsSameTitle(existing, entry)))
            {
                Save(user, [.. entries, entry]);
            }
        }
    }

    /// <inheritdoc />
    public bool RemoveItem(User user, Guid entryId)
    {
        lock (_lock)
        {
            var entries = GetEntries(user);
            var remaining = entries.Where(entry => entry.Source is not null || !entry.Id.Equals(entryId)).ToArray();
            if (remaining.Length == entries.Count)
            {
                return false;
            }

            Save(user, remaining);
            return true;
        }
    }

    /// <inheritdoc />
    public void ReplaceSource(User user, string source, IReadOnlyList<WatchlistSourceItem> items)
    {
        lock (_lock)
        {
            var entries = GetEntries(user);
            var existing = entries.Where(entry => IsFromSource(entry, source)).ToDictionary(entry => entry.SourceKey!, StringComparer.Ordinal);

            var replacement = items.Select(item =>
            {
                existing.TryGetValue(item.Key, out var previous);
                return new WatchlistEntry
                {
                    Id = previous?.Id ?? Guid.NewGuid(),
                    Name = item.Name,
                    Type = item.Type,
                    ProductionYear = item.ProductionYear,
                    ProviderIds = SelectProviderIds(item.ProviderIds),
                    PosterUrl = item.PosterUrl?.StartsWith(PosterUrlPrefix, StringComparison.Ordinal) == true ? item.PosterUrl : null,
                    DateAdded = item.DateAdded?.ToUniversalTime() ?? previous?.DateAdded ?? DateTime.UtcNow,
                    Source = source,
                    SourceKey = item.Key
                };
            });

            Save(user, [.. entries.Where(entry => !IsFromSource(entry, source)), .. replacement]);
        }
    }

    private static bool IsFromSource(WatchlistEntry entry, string source)
        => string.Equals(entry.Source, source, StringComparison.Ordinal);

    private static Dictionary<string, string> SelectProviderIds(Dictionary<string, string>? providerIds)
    {
        var result = new Dictionary<string, string>();
        foreach (var provider in _matchProviders)
        {
            var value = providerIds?.FirstOrDefault(pair => string.Equals(pair.Key, provider, StringComparison.OrdinalIgnoreCase)).Value;
            if (!string.IsNullOrWhiteSpace(value))
            {
                result[provider] = value.Trim();
            }
        }

        return result;
    }

    private static bool SharesProviderId(IHasProviderIds first, IHasProviderIds second)
        => _matchProviders.Any(provider =>
            first.TryGetProviderId(provider, out var firstId)
            && second.TryGetProviderId(provider, out var secondId)
            && string.Equals(firstId, secondId, StringComparison.OrdinalIgnoreCase));

    private static bool IsSameNameAndYear(string? firstName, int? firstYear, string? secondName, int? secondYear)
        => firstYear.HasValue
            && firstYear == secondYear
            && string.Equals(firstName, secondName, StringComparison.OrdinalIgnoreCase);

    private static bool IsSameTitle(WatchlistEntry first, WatchlistEntry second)
        => first.Type == second.Type
            && (SharesProviderId(first, second)
                || ((first.ProviderIds.Count == 0 || second.ProviderIds.Count == 0)
                    && IsSameNameAndYear(first.Name, first.ProductionYear, second.Name, second.ProductionYear)));

    private List<Match> Resolve(User user)
    {
        var entries = GetEntries(user);
        if (entries.Count == 0)
        {
            return [];
        }

        var identified = GetItemsByProviderIds(entries);
        List<BaseItem>? unidentified = null;

        var matches = new List<Match>(entries.Count);
        foreach (var entry in entries)
        {
            // The same title saved in Jellyfin and in an external source is shown once.
            if (entry.Source is null && entries.Any(other => other.Source is not null && IsSameTitle(other, entry)))
            {
                continue;
            }

            var candidates = identified
                .Where(item => item.GetBaseItemKind() == entry.Type && SharesProviderId(item, entry))
                .ToList();

            if (candidates.Count == 0 && entry.ProductionYear.HasValue)
            {
                unidentified ??= GetItemsWithoutProviderIds();
                candidates = unidentified
                    .Where(item => item.GetBaseItemKind() == entry.Type
                        && IsSameNameAndYear(item.Name, item.ProductionYear, entry.Name, entry.ProductionYear))
                    .ToList();
            }

            var visible = candidates.Find(item => item.IsVisibleStandalone(user));
            if (visible is null && candidates.Count > 0)
            {
                // In the library but hidden from this profile: neither show it nor claim it is missing.
                continue;
            }

            matches.Add(new Match(entry, visible));
        }

        return matches.OrderByDescending(match => match.Entry.DateAdded).ToList();
    }

    private IReadOnlyList<BaseItem> GetItemsByProviderIds(IReadOnlyList<WatchlistEntry> entries)
    {
        var ids = _matchProviders
            .Select(provider => (Provider: provider, Values: entries
                .Select(entry => entry.ProviderIds.GetValueOrDefault(provider))
                .OfType<string>()
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray()))
            .Where(pair => pair.Values.Length > 0)
            .ToDictionary(pair => pair.Provider, pair => pair.Values);

        return ids.Count == 0
            ? []
            : _libraryManager.GetItemList(new InternalItemsQuery
            {
                IncludeItemTypes = [BaseItemKind.Movie, BaseItemKind.Series],
                HasAnyProviderIds = ids,
                IsVirtualItem = false,
                Recursive = true
            });
    }

    private List<BaseItem> GetItemsWithoutProviderIds()
        => _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = [BaseItemKind.Movie, BaseItemKind.Series],
            HasTmdbId = false,
            HasImdbId = false,
            HasTvdbId = false,
            IsVirtualItem = false,
            Recursive = true
        }).ToList();

    private async Task<WatchlistItemDto> ToDtoAsync(Match match, User user, bool canPlay, CancellationToken cancellationToken)
    {
        var (entry, item) = match;
        var dto = new WatchlistItemDto
        {
            Id = entry.Id,
            Name = item?.Name ?? entry.Name,
            Type = entry.Type,
            ProductionYear = item?.ProductionYear ?? entry.ProductionYear,
            ProviderIds = entry.ProviderIds,
            ItemId = item?.Id,
            PosterUrl = item is null ? entry.PosterUrl : null,
            DateAdded = entry.DateAdded,
            Source = entry.Source,
            SourceKey = entry.SourceKey,
            CanPlay = canPlay && item is not null
        };

        if (item is null)
        {
            dto.Availability = WatchlistAvailability.NotInLibrary;
        }
        else if (entry.Type == BaseItemKind.Movie)
        {
            dto.Availability = WatchlistAvailability.ReadyToWatch;
        }
        else
        {
            var owned = GetSeasonNumbers(item, user);
            var tmdbId = item.GetProviderId(MetadataProvider.Tmdb) ?? entry.GetProviderId(MetadataProvider.Tmdb);
            var aired = await _airedSeasonProvider.GetAiredSeasonsAsync(tmdbId, cancellationToken).ConfigureAwait(false);

            dto.SeasonsInLibrary = owned.Count;
            dto.SeasonsAired = aired?.Count;
            dto.Availability = aired is { Count: > 0 } && aired.All(owned.Contains)
                ? WatchlistAvailability.ReadyToWatch
                : WatchlistAvailability.SomeSeasonsAvailable;
        }

        return dto;
    }

    private HashSet<int> GetSeasonNumbers(BaseItem series, User user)
        => _libraryManager.GetItemList(new InternalItemsQuery(user)
        {
            IncludeItemTypes = [BaseItemKind.Season],
            SeriesPresentationUniqueKey = series.PresentationUniqueKey,
            IsVirtualItem = false,
            DtoOptions = DtoOptions.StoredColumnsOnly
        })
            .Select(season => season.IndexNumber ?? 0)
            .Where(number => number > 0)
            .ToHashSet();

    private string GetPath(User user)
        => Path.Combine(_directory, user.Id.ToString("N", CultureInfo.InvariantCulture) + ".json");

    private IReadOnlyList<WatchlistEntry> GetEntries(User user)
    {
        lock (_lock)
        {
            if (_cache.TryGetValue(user.Id, out var cached))
            {
                return cached;
            }

            var path = GetPath(user);
            IReadOnlyList<WatchlistEntry> entries = File.Exists(path)
                ? JsonSerializer.Deserialize<List<WatchlistEntry>>(File.ReadAllBytes(path), JsonDefaults.Options) ?? []
                : [];

            _cache[user.Id] = entries;
            return entries;
        }
    }

    private void Save(User user, IReadOnlyList<WatchlistEntry> entries)
    {
        Directory.CreateDirectory(_directory);
        var path = GetPath(user);
        var temporaryPath = path + ".tmp";
        File.WriteAllBytes(temporaryPath, JsonSerializer.SerializeToUtf8Bytes(entries, JsonDefaults.Options));
        File.Move(temporaryPath, path, true);
        _cache[user.Id] = entries;
    }

    private sealed record Match(WatchlistEntry Entry, BaseItem? Item);
}

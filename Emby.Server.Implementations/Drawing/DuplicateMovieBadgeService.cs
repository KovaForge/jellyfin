using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Drawing;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Emby.Server.Implementations.Drawing;

/// <summary>
/// Computes concise differentiating poster badges for duplicate movie entries in the library.
/// </summary>
public sealed partial class DuplicateMovieBadgeService : IDuplicateMovieBadgeProvider, IDisposable
{
    /// <summary>
    /// Optional environment variable to toggle duplicate movie poster badges (<c>false</c>/<c>0</c>/<c>no</c> disables).
    /// </summary>
    public const string EnvVarName = "JELLYFIN_DUPLICATE_MOVIE_BADGES";

    private const int MaxBadgeTokens = 2;

    [ThreadStatic]
    private static bool _isRebuilding;

    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<DuplicateMovieBadgeService> _logger;
    private readonly Lock _syncRoot = new();

    private ILibraryManager? _libraryManager;
    private Dictionary<Guid, string> _badges = new();
    private bool _dirty = true;
    private long _generation;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="DuplicateMovieBadgeService"/> class.
    /// </summary>
    /// <param name="serviceProvider">The application service provider.</param>
    /// <param name="logger">The logger.</param>
    public DuplicateMovieBadgeService(
        IServiceProvider serviceProvider,
        ILogger<DuplicateMovieBadgeService> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    /// <inheritdoc />
    public string? GetBadgeText(BaseItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (_disposed || item is not Movie || !IsEnabled())
        {
            return null;
        }

        ILibraryManager? libraryManager;
        long buildGeneration;

        lock (_syncRoot)
        {
            if (_disposed)
            {
                return null;
            }

            if (_libraryManager is null)
            {
                _libraryManager = _serviceProvider.GetService<ILibraryManager>();
                if (_libraryManager is null)
                {
                    return null;
                }

                _libraryManager.ItemAdded += OnLibraryChanged;
                _libraryManager.ItemUpdated += OnLibraryChanged;
                _libraryManager.ItemRemoved += OnLibraryChanged;
            }

            if (!_dirty)
            {
                return _badges.TryGetValue(item.Id, out var cachedBadge) ? cachedBadge : null;
            }

            if (_isRebuilding)
            {
                return null;
            }

            libraryManager = _libraryManager;
            buildGeneration = _generation;
        }

        Dictionary<Guid, string> computed;
        _isRebuilding = true;
        try
        {
            computed = RebuildFromLibrary(libraryManager);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to compute duplicate movie badges");
            return null;
        }
        finally
        {
            _isRebuilding = false;
        }

        lock (_syncRoot)
        {
            if (!_disposed && _generation == buildGeneration)
            {
                _badges = computed;
                _dirty = false;
            }

            return computed.TryGetValue(item.Id, out var badge) ? badge : null;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_syncRoot)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_libraryManager is not null)
            {
                _libraryManager.ItemAdded -= OnLibraryChanged;
                _libraryManager.ItemUpdated -= OnLibraryChanged;
                _libraryManager.ItemRemoved -= OnLibraryChanged;
            }
        }
    }

    internal static Dictionary<Guid, string> ComputeBadges(IReadOnlyList<DuplicateMovieSnapshot> movies)
    {
        var result = new Dictionary<Guid, string>();
        if (movies.Count < 2)
        {
            return result;
        }

        foreach (var group in movies.GroupBy(m => m.GroupKey, StringComparer.OrdinalIgnoreCase))
        {
            var members = group.ToList();
            if (members.Count < 2)
            {
                continue;
            }

            var traits = members.Select(ExtractTraits).ToArray();
            var hasNonSdr = traits.Any(t => !string.IsNullOrEmpty(t.DynamicRange) && !string.Equals(t.DynamicRange, "SDR", StringComparison.OrdinalIgnoreCase));
            var tokensByMember = members.Select(_ => new List<string>(MaxBadgeTokens)).ToArray();

            var extractors = new Func<MovieTraits, string?>[]
            {
                t => t.Edition,
                t => t.Resolution,
                t => hasNonSdr ? t.DynamicRange : null,
                t => t.VideoCodec,
                t => t.AudioCodec,
                t => t.AudioChannels,
                t => t.Container,
                t => t.Part,
                t => t.FileSize
            };

            foreach (var extractor in extractors)
            {
                var unresolvedGroups = BuildUnresolvedSubgroups(tokensByMember);
                if (unresolvedGroups.Count == 0)
                {
                    break;
                }

                var updatedAny = false;
                foreach (var subgroup in unresolvedGroups)
                {
                    if (subgroup.Count == 1)
                    {
                        var idx = subgroup[0];
                        if (tokensByMember[idx].Count == 0)
                        {
                            var value = extractor(traits[idx]);
                            if (!string.IsNullOrEmpty(value))
                            {
                                tokensByMember[idx].Add(value);
                                updatedAny = true;
                            }
                        }

                        continue;
                    }

                    var distinctValues = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var anyNull = false;
                    foreach (var idx in subgroup)
                    {
                        var val = extractor(traits[idx]);
                        if (string.IsNullOrEmpty(val))
                        {
                            anyNull = true;
                        }
                        else
                        {
                            distinctValues.Add(val);
                        }
                    }

                    if (distinctValues.Count >= 2 || (distinctValues.Count == 1 && anyNull))
                    {
                        foreach (var idx in subgroup)
                        {
                            if (tokensByMember[idx].Count >= MaxBadgeTokens)
                            {
                                continue;
                            }

                            var val = extractor(traits[idx]);
                            if (!string.IsNullOrEmpty(val) && !tokensByMember[idx].Contains(val, StringComparer.OrdinalIgnoreCase))
                            {
                                tokensByMember[idx].Add(val);
                                updatedAny = true;
                            }
                        }
                    }
                }

                if (!updatedAny && BuildUnresolvedSubgroups(tokensByMember).Count == 0)
                {
                    break;
                }
            }

            // Fill any singleton that remained empty even after all extractors differed only on siblings.
            for (var i = 0; i < members.Count; i++)
            {
                if (tokensByMember[i].Count == 0)
                {
                    var fallback = traits[i].Resolution
                        ?? traits[i].VideoCodec
                        ?? traits[i].AudioCodec
                        ?? traits[i].Container
                        ?? traits[i].FileSize;
                    if (!string.IsNullOrEmpty(fallback))
                    {
                        tokensByMember[i].Add(fallback);
                    }
                }

                var badge = FormatBadge(tokensByMember[i]);
                if (!string.IsNullOrEmpty(badge))
                {
                    result[members[i].Id] = badge;
                }
            }
        }

        return result;
    }

    internal static string BuildGroupKey(Movie movie)
    {
        if (movie.TryGetProviderId(MetadataProvider.Tmdb, out var tmdb) && !string.IsNullOrWhiteSpace(tmdb))
        {
            return $"tmdb:{tmdb.Trim()}";
        }

        if (movie.TryGetProviderId(MetadataProvider.Imdb, out var imdb) && !string.IsNullOrWhiteSpace(imdb))
        {
            return $"imdb:{imdb.Trim()}";
        }

        var normalizedName = (movie.Name ?? string.Empty).Trim();
        var year = movie.ProductionYear?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        return $"name:{normalizedName}|{year}";
    }

    private static List<List<int>> BuildUnresolvedSubgroups(List<string>[] tokensByMember)
    {
        var byLabel = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < tokensByMember.Length; i++)
        {
            var key = FormatBadge(tokensByMember[i]);
            if (!byLabel.TryGetValue(key, out var list))
            {
                list = new List<int>();
                byLabel[key] = list;
            }

            list.Add(i);
        }

        var unresolved = new List<List<int>>();
        foreach (var (label, indices) in byLabel)
        {
            if ((string.IsNullOrEmpty(label) || indices.Count > 1)
                && indices.Any(i => tokensByMember[i].Count < MaxBadgeTokens))
            {
                unresolved.Add(indices);
            }
        }

        return unresolved;
    }

    private static string FormatBadge(IReadOnlyList<string> tokens)
    {
        if (tokens.Count == 0)
        {
            return string.Empty;
        }

        if (tokens.Count == 1)
        {
            return tokens[0];
        }

        return string.Join(" · ", tokens);
    }

    private static Dictionary<Guid, string> RebuildFromLibrary(ILibraryManager libraryManager)
    {
        var allMovies = new List<Movie>();
        var startIndex = 0;
        const int PageSize = 1000;

        while (true)
        {
            var page = libraryManager.GetItemList(new InternalItemsQuery
            {
                MediaTypes = [MediaType.Video],
                IncludeItemTypes = [BaseItemKind.Movie],
                IsVirtualItem = false,
                StartIndex = startIndex,
                Limit = PageSize,
                Recursive = true
            });

            foreach (var item in page)
            {
                if (item is Movie movie && !movie.PrimaryVersionId.HasValue)
                {
                    allMovies.Add(movie);
                }
            }

            if (page.Count < PageSize)
            {
                break;
            }

            startIndex += PageSize;
        }

        var duplicateSnapshots = new List<DuplicateMovieSnapshot>();
        foreach (var group in allMovies.GroupBy(BuildGroupKey, StringComparer.OrdinalIgnoreCase))
        {
            var members = group.ToList();
            if (members.Count < 2)
            {
                continue;
            }

            foreach (var movie in members)
            {
                var streams = movie.GetMediaStreams();
                var video = streams.FirstOrDefault(s => s.Type == MediaStreamType.Video);
                var audio = streams.FirstOrDefault(s => s.Type == MediaStreamType.Audio);

                duplicateSnapshots.Add(new DuplicateMovieSnapshot(
                    movie.Id,
                    group.Key,
                    movie.Path,
                    movie.Container,
                    movie.Size,
                    video?.Width,
                    video?.Height,
                    video?.Codec,
                    video?.VideoRangeType.ToString(),
                    video?.VideoRange.ToString(),
                    audio?.Codec,
                    audio?.Profile,
                    audio?.DisplayTitle,
                    audio?.Channels));
            }
        }

        return ComputeBadges(duplicateSnapshots);
    }

    private static MovieTraits ExtractTraits(DuplicateMovieSnapshot movie)
    {
        var stem = string.IsNullOrWhiteSpace(movie.Path)
            ? string.Empty
            : Path.GetFileNameWithoutExtension(movie.Path);

        return new MovieTraits(
            Edition: ParseEdition(stem),
            Resolution: FormatResolution(movie.VideoWidth, movie.VideoHeight),
            DynamicRange: FormatDynamicRange(movie.VideoRangeType, movie.VideoRange),
            VideoCodec: FormatVideoCodec(movie.VideoCodec),
            AudioCodec: FormatAudioCodec(movie.AudioCodec, movie.AudioProfile, movie.AudioDisplayTitle),
            AudioChannels: FormatAudioChannels(movie.AudioChannels),
            Container: string.IsNullOrWhiteSpace(movie.Container) ? null : movie.Container.Trim().ToUpperInvariant(),
            Part: ParsePart(stem),
            FileSize: FormatFileSize(movie.Size));
    }

    private static string? ParseEdition(string stem)
    {
        if (string.IsNullOrWhiteSpace(stem))
        {
            return null;
        }

        if (ExtendedRegex().IsMatch(stem))
        {
            return "Extended";
        }

        if (DirectorsCutRegex().IsMatch(stem))
        {
            return "Dir. Cut";
        }

        if (UnratedRegex().IsMatch(stem))
        {
            return "Unrated";
        }

        if (RemasteredRegex().IsMatch(stem))
        {
            return "Remastered";
        }

        if (ImaxRegex().IsMatch(stem))
        {
            return "IMAX";
        }

        if (ThreeDRegex().IsMatch(stem))
        {
            return "3D";
        }

        return null;
    }

    private static string? FormatResolution(int? width, int? height)
    {
        var w = width ?? 0;
        var h = height ?? 0;
        if (w <= 0 && h <= 0)
        {
            return null;
        }

        if (w >= 3800 || h >= 2000)
        {
            return "4K";
        }

        if (w >= 1800 || h >= 1000)
        {
            return "1080p";
        }

        if (w >= 1200 || h >= 680)
        {
            return "720p";
        }

        if (w >= 960 || h >= 540)
        {
            return "576p";
        }

        if (w >= 680 || h >= 420)
        {
            return "480p";
        }

        return "SD";
    }

    private static string FormatDynamicRange(string? videoRangeType, string? videoRange)
    {
        var combined = $"{videoRangeType} {videoRange}".Trim();
        if (string.IsNullOrEmpty(combined))
        {
            return "SDR";
        }

        if (combined.Contains("DOVI", StringComparison.OrdinalIgnoreCase))
        {
            return "DV";
        }

        if (combined.Contains("HDR10Plus", StringComparison.OrdinalIgnoreCase))
        {
            return "HDR10+";
        }

        if (combined.Contains("HDR10", StringComparison.OrdinalIgnoreCase))
        {
            return "HDR10";
        }

        if (combined.Contains("HLG", StringComparison.OrdinalIgnoreCase))
        {
            return "HLG";
        }

        if (combined.Contains("HDR", StringComparison.OrdinalIgnoreCase))
        {
            return "HDR";
        }

        return "SDR";
    }

    private static string? FormatVideoCodec(string? codec)
    {
        if (string.IsNullOrWhiteSpace(codec))
        {
            return null;
        }

        return codec.Trim().ToLowerInvariant() switch
        {
            "hevc" or "h265" or "x265" => "HEVC",
            "h264" or "avc" or "x264" => "H264",
            "av1" => "AV1",
            "mpeg4" or "xvid" or "divx" => "MPEG4",
            "vp9" => "VP9",
            "vc1" => "VC1",
            "mpeg2video" or "mpeg2" => "MPEG2",
            var other => other.ToUpperInvariant()
        };
    }

    private static string? FormatAudioCodec(string? codec, string? profile, string? displayTitle)
    {
        var combined = $"{profile} {displayTitle}";
        if (combined.Contains("Atmos", StringComparison.OrdinalIgnoreCase))
        {
            return "Atmos";
        }

        if (string.IsNullOrWhiteSpace(codec))
        {
            return null;
        }

        var normalized = codec.Trim().ToLowerInvariant();
        if (normalized == "dts")
        {
            if (combined.Contains("DTS:X", StringComparison.OrdinalIgnoreCase)
                || combined.Contains("DTS-X", StringComparison.OrdinalIgnoreCase))
            {
                return "DTS:X";
            }

            if (combined.Contains("HD", StringComparison.OrdinalIgnoreCase)
                || combined.Contains("MA", StringComparison.OrdinalIgnoreCase))
            {
                return "DTS-HD";
            }

            return "DTS";
        }

        return normalized switch
        {
            "truehd" => "TrueHD",
            "eac3" => "EAC3",
            "ac3" => "AC3",
            "aac" => "AAC",
            "flac" => "FLAC",
            "mp3" => "MP3",
            "opus" => "Opus",
            var other => other.ToUpperInvariant()
        };
    }

    private static string? FormatAudioChannels(int? channels)
    {
        if (!channels.HasValue || channels.Value <= 0)
        {
            return null;
        }

        return channels.Value switch
        {
            >= 8 => "7.1",
            >= 6 => "5.1",
            2 => "2.0",
            1 => "1.0",
            var other => other.ToString(CultureInfo.InvariantCulture) + "ch"
        };
    }

    private static string? ParsePart(string stem)
    {
        if (string.IsNullOrWhiteSpace(stem))
        {
            return null;
        }

        var explicitMatch = ExplicitPartRegex().Match(stem);
        if (explicitMatch.Success)
        {
            return $"Part {explicitMatch.Groups[1].Value}";
        }

        var trailingMatch = TrailingPartRegex().Match(stem);
        if (trailingMatch.Success)
        {
            return $"Part {trailingMatch.Groups[1].Value}";
        }

        return null;
    }

    private static string? FormatFileSize(long? size)
    {
        if (!size.HasValue || size.Value <= 0)
        {
            return null;
        }

        if (size.Value >= 1_000_000_000)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:0.0} GB", size.Value / 1_000_000_000.0);
        }

        if (size.Value >= 1_000_000)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:0} MB", size.Value / 1_000_000.0);
        }

        return string.Format(CultureInfo.InvariantCulture, "{0:0} KB", size.Value / 1_000.0);
    }

    private static bool IsEnabled()
    {
        var raw = Environment.GetEnvironmentVariable(EnvVarName);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return true;
        }

        return !string.Equals(raw.Trim(), "false", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(raw.Trim(), "0", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(raw.Trim(), "no", StringComparison.OrdinalIgnoreCase);
    }

    private void OnLibraryChanged(object? sender, ItemChangeEventArgs e)
    {
        if (e.Item is Movie)
        {
            lock (_syncRoot)
            {
                _generation++;
                _dirty = true;
            }
        }
    }

    [GeneratedRegex(@"\bextended(?:\s+(?:edition|cut))?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ExtendedRegex();

    [GeneratedRegex(@"\bdirector'?s[\s._-]*cut\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DirectorsCutRegex();

    [GeneratedRegex(@"\bunrated\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UnratedRegex();

    [GeneratedRegex(@"\bremastered\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RemasteredRegex();

    [GeneratedRegex(@"\bimax\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ImaxRegex();

    [GeneratedRegex(@"\b3d\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ThreeDRegex();

    [GeneratedRegex(@"\b(?:cd|part|pt|disc|disk)[\s._-]*([1-9])\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ExplicitPartRegex();

    [GeneratedRegex(@"(?<![0-9])(?:^|[\s._-])(?:cd)?([1-9])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TrailingPartRegex();

    internal sealed record DuplicateMovieSnapshot(
        Guid Id,
        string GroupKey,
        string? Path,
        string? Container,
        long? Size,
        int? VideoWidth,
        int? VideoHeight,
        string? VideoCodec,
        string? VideoRangeType,
        string? VideoRange,
        string? AudioCodec,
        string? AudioProfile,
        string? AudioDisplayTitle,
        int? AudioChannels);

    private sealed record MovieTraits(
        string? Edition,
        string? Resolution,
        string DynamicRange,
        string? VideoCodec,
        string? AudioCodec,
        string? AudioChannels,
        string? Container,
        string? Part,
        string? FileSize);
}

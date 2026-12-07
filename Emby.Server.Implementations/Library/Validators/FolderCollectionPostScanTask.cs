using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Enums;
using MediaBrowser.Controller.Collections;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.IO;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Globalization;
using MediaBrowser.Model.IO;
using MediaBrowser.Model.Net;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Emby.Server.Implementations.Library.Validators;

/// <summary>
/// Post-scan and scheduled task that groups movies under configured root directories
/// into Jellyfin collections (<see cref="BoxSet"/>) named after each immediate subfolder.
/// </summary>
public class FolderCollectionPostScanTask : ILibraryPostScanTask, IScheduledTask
{
    /// <summary>
    /// Environment variable specifying colon- or semicolon-separated movie root paths
    /// whose immediate subdirectories map 1:1 to Jellyfin collections.
    /// </summary>
    public const string EnvVarName = "JELLYFIN_FOLDER_COLLECTION_PATHS";

    private readonly ILibraryManager _libraryManager;
    private readonly ICollectionManager _collectionManager;
    private readonly ILocalizationManager _localization;
    private readonly IProviderManager _providerManager;
    private readonly IFileSystem _fileSystem;
    private readonly ILogger<FolderCollectionPostScanTask> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="FolderCollectionPostScanTask"/> class.
    /// </summary>
    /// <param name="libraryManager">The library manager.</param>
    /// <param name="collectionManager">The collection manager.</param>
    /// <param name="localization">The localization manager.</param>
    /// <param name="providerManager">The provider manager.</param>
    /// <param name="fileSystem">The filesystem helper.</param>
    /// <param name="logger">The logger.</param>
    public FolderCollectionPostScanTask(
        ILibraryManager libraryManager,
        ICollectionManager collectionManager,
        ILocalizationManager localization,
        IProviderManager providerManager,
        IFileSystem fileSystem,
        ILogger<FolderCollectionPostScanTask> logger)
    {
        _libraryManager = libraryManager;
        _collectionManager = collectionManager;
        _localization = localization;
        _providerManager = providerManager;
        _fileSystem = fileSystem;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Name => "Sync Folder Collections";

    /// <inheritdoc />
    public string Description => "Groups movies located under JELLYFIN_FOLDER_COLLECTION_PATHS into collections named after each immediate subfolder.";

    /// <inheritdoc />
    public string Category => _localization.GetLocalizedString("TasksLibraryCategory");

    /// <inheritdoc />
    public string Key => "SyncFolderCollections";

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers() => [];

    /// <inheritdoc />
    public Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
        => Run(progress, cancellationToken);

    /// <summary>
    /// Scans configured root paths and creates or updates collections for each immediate subfolder.
    /// </summary>
    /// <param name="progress">The progress reporter.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public async Task Run(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var configuredRoots = ParseConfiguredRoots(Environment.GetEnvironmentVariable(EnvVarName));
        if (configuredRoots.Length == 0)
        {
            progress.Report(100);
            return;
        }

        var folderMoviesMap = new Dictionary<string, List<Movie>>(StringComparer.OrdinalIgnoreCase);
        var seenMovieIds = new HashSet<Guid>();
        var startIndex = 0;
        const int PageSize = 1000;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var movies = _libraryManager.GetItemList(new InternalItemsQuery
            {
                MediaTypes = [MediaType.Video],
                IncludeItemTypes = [BaseItemKind.Movie],
                IsVirtualItem = false,
                OrderBy = [(ItemSortBy.SortName, SortOrder.Ascending)],
                StartIndex = startIndex,
                Limit = PageSize,
                Recursive = true
            });

            foreach (var item in movies)
            {
                if (item is not Movie movie || movie.PrimaryVersionId.HasValue || string.IsNullOrEmpty(movie.Path))
                {
                    continue;
                }

                var folderName = TryExtractImmediateSubfolder(movie.Path, configuredRoots);
                if (folderName is null || !seenMovieIds.Add(movie.Id))
                {
                    continue;
                }

                if (!folderMoviesMap.TryGetValue(folderName, out var movieList))
                {
                    movieList = new List<Movie>();
                    folderMoviesMap[folderName] = movieList;
                }

                movieList.Add(movie);
            }

            if (movies.Count < PageSize)
            {
                break;
            }

            startIndex += PageSize;
        }

        if (folderMoviesMap.Count == 0)
        {
            progress.Report(100);
            return;
        }

        var existingBoxSets = _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = [BaseItemKind.BoxSet],
            CollapseBoxSetItems = false,
            Recursive = true
        }).OfType<BoxSet>().ToList();

        var orderedEntries = folderMoviesMap
            .OrderBy(kvp => kvp.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var numComplete = 0;
        var total = orderedEntries.Count;

        foreach (var (folderName, moviesInFolder) in orderedEntries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var movieIds = moviesInFolder.Select(m => m.Id).ToList();

            try
            {
                var boxSet = existingBoxSets.FirstOrDefault(
                    b => string.Equals(b.Name, folderName, StringComparison.OrdinalIgnoreCase));

                if (boxSet is null)
                {
                    boxSet = await _collectionManager.CreateCollectionAsync(new CollectionCreationOptions
                    {
                        Name = folderName,
                        ItemIdList = movieIds.Select(id => id.ToString("N")).ToArray()
                    }).ConfigureAwait(false);

                    existingBoxSets.Add(boxSet);
                    _logger.LogInformation("Created folder collection {CollectionName} with {Count} item(s)", folderName, movieIds.Count);
                }
                else
                {
                    var existingIds = boxSet.LinkedChildren
                        .Where(lc => lc.ItemId.HasValue)
                        .Select(lc => lc.ItemId!.Value)
                        .ToHashSet();
                    var missingMovieIds = movieIds.Where(id => !existingIds.Contains(id)).ToList();
                    if (missingMovieIds.Count > 0)
                    {
                        await _collectionManager.AddToCollectionAsync(boxSet.Id, missingMovieIds).ConfigureAwait(false);
                    }
                }

                await EnsureNameLockedAndArtworkAsync(boxSet, moviesInFolder, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Error syncing folder collection {CollectionName} with {@MovieIds}", folderName, movieIds);
            }

            numComplete++;
            progress.Report((double)numComplete / total * 100);
        }

        progress.Report(100);
    }

    private async Task EnsureNameLockedAndArtworkAsync(BoxSet boxSet, List<Movie> moviesInFolder, CancellationToken cancellationToken)
    {
        if (!boxSet.LockedFields.Contains(MetadataField.Name))
        {
            boxSet.LockedFields = [.. boxSet.LockedFields, MetadataField.Name];
            await boxSet.UpdateToRepositoryAsync(ItemUpdateType.MetadataEdit, cancellationToken).ConfigureAwait(false);
        }

        if (!boxSet.HasImage(ImageType.Primary))
        {
            var refreshOptions = new MetadataRefreshOptions(new DirectoryService(_fileSystem))
            {
                MetadataRefreshMode = MetadataRefreshMode.FullRefresh,
                ImageRefreshMode = MetadataRefreshMode.FullRefresh
            };
            await boxSet.RefreshMetadata(refreshOptions, cancellationToken).ConfigureAwait(false);
        }

        if (boxSet.HasImage(ImageType.Primary))
        {
            return;
        }

        var orderedMovies = moviesInFolder
            .OrderBy(m => m.PremiereDate ?? DateTime.MaxValue)
            .ThenBy(m => m.SortName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var updatedImages = false;
        updatedImages |= await TryCopyImageFromMoviesAsync(boxSet, orderedMovies, ImageType.Primary, cancellationToken).ConfigureAwait(false);
        if (!boxSet.HasImage(ImageType.Backdrop))
        {
            updatedImages |= await TryCopyImageFromMoviesAsync(boxSet, orderedMovies, ImageType.Backdrop, cancellationToken).ConfigureAwait(false);
        }

        if (updatedImages)
        {
            await boxSet.UpdateToRepositoryAsync(ItemUpdateType.ImageUpdate, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<bool> TryCopyImageFromMoviesAsync(
        BoxSet boxSet,
        List<Movie> orderedMovies,
        ImageType imageType,
        CancellationToken cancellationToken)
    {
        foreach (var movie in orderedMovies)
        {
            var imageInfo = movie.GetImageInfo(imageType, 0);
            if (imageInfo is null || !imageInfo.IsLocalFile || string.IsNullOrEmpty(imageInfo.Path) || !File.Exists(imageInfo.Path))
            {
                continue;
            }

            await using var stream = File.OpenRead(imageInfo.Path);
            await _providerManager.SaveImage(
                boxSet,
                stream,
                MimeTypes.GetMimeType(imageInfo.Path),
                imageType,
                null,
                cancellationToken).ConfigureAwait(false);
            return true;
        }

        return false;
    }

    private static string[] ParseConfiguredRoots(string? rawValue)
    {
        if (string.IsNullOrWhiteSpace(rawValue))
        {
            return [];
        }

        return rawValue
            .Split([Path.PathSeparator, ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => p.TrimEnd('/', '\\'))
            .Where(p => p.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static string? TryExtractImmediateSubfolder(string itemPath, string[] roots)
    {
        foreach (var root in roots)
        {
            if (itemPath.Length <= root.Length
                || !itemPath.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                || (itemPath[root.Length] != '/' && itemPath[root.Length] != '\\'))
            {
                continue;
            }

            var relative = itemPath[(root.Length + 1)..].TrimStart('/', '\\');
            var sepIdx = relative.IndexOfAny(['/', '\\']);
            if (sepIdx <= 0)
            {
                return null;
            }

            return relative[..sepIdx];
        }

        return null;
    }
}

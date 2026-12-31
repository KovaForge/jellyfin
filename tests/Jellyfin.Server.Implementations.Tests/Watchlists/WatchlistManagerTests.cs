using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Emby.Server.Implementations.Watchlists;
using Jellyfin.Data;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Watchlists;
using MediaBrowser.Model.Watchlists;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Server.Implementations.Tests.Watchlists;

public sealed class WatchlistManagerTests : IDisposable
{
    private readonly HashSet<Guid> _hidden = [];
    private readonly string _dataPath = Path.Combine(Path.GetTempPath(), "jellyfin-watchlist-" + Guid.NewGuid().ToString("N"));
    private readonly List<BaseItem> _library = [];
    private readonly List<Season> _seasons = [];
    private readonly Mock<IAiredSeasonProvider> _airedSeasons = new();
    private readonly User _user = CreateUser("adult");
    private WatchlistManager _manager;

    public WatchlistManagerTests()
    {
        _manager = CreateManager();
    }

    public void Dispose()
    {
        if (Directory.Exists(_dataPath))
        {
            Directory.Delete(_dataPath, true);
        }
    }

    [Fact]
    public async Task GetItems_MatchesProviderIdOnlyWithinTheSameMediaType()
    {
        // TMDb 1413 is a series here; a movie can carry the same number.
        _library.Add(CreateMovie("Unrelated movie", ids: Ids("Tmdb", "1413")));
        Replace(Title("a", "Some Series", BaseItemKind.Series, 2011, Ids("Tmdb", "1413")));

        var item = Assert.Single(await GetItemsAsync());

        Assert.Equal(WatchlistAvailability.NotInLibrary, item.Availability);
        Assert.Null(item.ItemId);
        Assert.False(item.CanPlay);
    }

    [Fact]
    public async Task GetItems_MovieInLibrary_IsReadyToWatch()
    {
        var movie = CreateMovie("Library name", 2013, ids: Ids("Imdb", "tt1535108"));
        _library.Add(movie);
        Replace(Title("a", "typed name", BaseItemKind.Movie, null, Ids("imdb", "tt1535108")));

        var item = Assert.Single(await GetItemsAsync());

        Assert.Equal(WatchlistAvailability.ReadyToWatch, item.Availability);
        Assert.Equal(movie.Id, item.ItemId);
        Assert.Equal("Library name", item.Name);
        Assert.True(item.CanPlay);
        Assert.Equal([movie.Id], _manager.GetLibraryItemIds(_user));
    }

    [Theory]
    [InlineData(2006, true)]
    [InlineData(2009, false)]
    [InlineData(null, false)]
    public async Task GetItems_UnidentifiedLibraryItem_NeedsExactTitleAndYear(int? savedYear, bool matches)
    {
        _library.Add(CreateMovie("Crank", 2006));
        Replace(Title("a", "Crank", BaseItemKind.Movie, savedYear, null));

        Assert.Equal(matches, Assert.Single(await GetItemsAsync()).ItemId.HasValue);
    }

    [Theory]
    [InlineData("Tmdb")]
    [InlineData("Imdb")]
    [InlineData("Tvdb")]
    public async Task GetItems_IdentifiedLibraryItem_IsNotMatchedByTitle(string provider)
    {
        _library.Add(CreateMovie("The Beach", 2000, ids: Ids(provider, "1907")));
        Replace(Title("a", "The Beach", BaseItemKind.Movie, 2000, Ids(provider, "999")));

        Assert.Equal(WatchlistAvailability.NotInLibrary, Assert.Single(await GetItemsAsync()).Availability);
    }

    [Theory]
    [InlineData(new[] { 1, 2 }, new[] { 1, 2 }, WatchlistAvailability.ReadyToWatch)]
    [InlineData(new[] { 0, 1, 2, 3 }, new[] { 1, 2 }, WatchlistAvailability.ReadyToWatch)]
    [InlineData(new[] { 1, 3 }, new[] { 1, 2, 3 }, WatchlistAvailability.SomeSeasonsAvailable)]
    [InlineData(new[] { 1, 2 }, null, WatchlistAvailability.SomeSeasonsAvailable)]
    [InlineData(new[] { 1 }, new int[0], WatchlistAvailability.SomeSeasonsAvailable)]
    public async Task GetItems_Series_ComparesOwnedAndAiredSeasons(int[] owned, int[]? aired, WatchlistAvailability expected)
    {
        _library.Add(CreateSeries("Series", ids: Ids("Tmdb", "71769")));
        _seasons.AddRange(owned.Select(number => new Season { Id = Guid.NewGuid(), IndexNumber = number }));
        _airedSeasons.Setup(m => m.GetAiredSeasonsAsync("71769", It.IsAny<CancellationToken>())).ReturnsAsync(aired);
        Replace(Title("a", "Series", BaseItemKind.Series, 2018, Ids("Tmdb", "71769")));

        var item = Assert.Single(await GetItemsAsync());

        Assert.Equal(expected, item.Availability);
        Assert.Equal(owned.Count(number => number > 0), item.SeasonsInLibrary);
        Assert.Equal(aired?.Length, item.SeasonsAired);
    }

    [Fact]
    public async Task GetItems_HiddenLibraryItem_IsLeftOutButStaysSaved()
    {
        var movie = CreateMovie("Restricted", ids: Ids("Tmdb", "1"), hidden: true);
        _library.Add(movie);
        Replace(Title("a", "Restricted", BaseItemKind.Movie, 2020, Ids("Tmdb", "1")));

        Assert.Empty(await GetItemsAsync());
        Assert.Empty(_manager.GetLibraryItemIds(_user));

        _hidden.Clear();
        Assert.Single(await GetItemsAsync());
    }

    [Fact]
    public async Task GetItems_PrefersAVisibleCopy()
    {
        var visible = CreateMovie("Copy", ids: Ids("Tmdb", "1"));
        _library.AddRange([CreateMovie("Copy", ids: Ids("Tmdb", "1"), hidden: true), visible]);
        Replace(Title("a", "Copy", BaseItemKind.Movie, 2020, Ids("Tmdb", "1")));

        Assert.Equal(visible.Id, Assert.Single(await GetItemsAsync()).ItemId);
    }

    [Fact]
    public async Task GetItems_PlaybackNotAllowed_CannotPlay()
    {
        _user.SetPermission(PermissionKind.EnableMediaPlayback, false);
        _library.Add(CreateMovie("Movie", ids: Ids("Tmdb", "1")));
        Replace(Title("a", "Movie", BaseItemKind.Movie, 2020, Ids("Tmdb", "1")));

        var item = Assert.Single(await GetItemsAsync());

        Assert.Equal(WatchlistAvailability.ReadyToWatch, item.Availability);
        Assert.False(item.CanPlay);
    }

    [Fact]
    public async Task ReplaceSource_KeepsUnidentifiedTitlesAndOtherEntries()
    {
        var saved = CreateMovie("Saved here", ids: Ids("Tmdb", "5"));
        _library.Add(saved);
        _manager.AddItem(_user, saved);
        _manager.ReplaceSource(_user, "other", [Title("a", "Other source", BaseItemKind.Movie, null, null)]);
        Replace(Title("a", "Vague description of a film", BaseItemKind.Movie, null, null), Title("b", "Dropped", BaseItemKind.Movie, null, null));
        var id = (await GetItemsAsync()).Single(item => item.Name == "Vague description of a film").Id;

        Replace(Title("a", "Vague description of a film", BaseItemKind.Movie, null, null));

        var items = await GetItemsAsync();
        Assert.Equal(["Other source", "Saved here", "Vague description of a film"], items.Select(item => item.Name).Order());
        Assert.Equal(id, items.Single(item => item.Source == "later").Id);
    }

    [Fact]
    public async Task ReplaceSource_DropsPostersFromOtherHosts()
    {
        var trusted = Title("a", "Trusted", BaseItemKind.Movie, null, null);
        trusted.PosterUrl = "https://image.tmdb.org/t/p/w500/poster.jpg";
        var untrusted = Title("b", "Untrusted", BaseItemKind.Movie, null, null);
        untrusted.PosterUrl = "https://image.tmdb.org.example.com/poster.jpg";
        Replace(trusted, untrusted);

        var items = await GetItemsAsync();
        Assert.Equal(trusted.PosterUrl, items.Single(item => item.Name == "Trusted").PosterUrl);
        Assert.Null(items.Single(item => item.Name == "Untrusted").PosterUrl);
    }

    [Fact]
    public async Task RemoveItem_RemovesOnlyTitlesSavedInJellyfin()
    {
        var movie = CreateMovie("Saved here", ids: Ids("Tmdb", "5"));
        _library.Add(movie);
        _manager.AddItem(_user, movie);
        _manager.AddItem(_user, movie);
        Replace(Title("a", "From Later", BaseItemKind.Movie, null, null));
        var items = await GetItemsAsync();
        Assert.Equal(2, items.Count);

        Assert.False(_manager.RemoveItem(_user, items.Single(item => item.Source is not null).Id));
        Assert.True(_manager.RemoveItem(_user, items.Single(item => item.Source is null).Id));
        Assert.Equal("From Later", Assert.Single(await GetItemsAsync()).Name);
    }

    [Fact]
    public async Task Entries_ArePerProfileAndSurviveARestart()
    {
        Replace(Title("a", "Only mine", BaseItemKind.Movie, 2020, Ids("Tmdb", "1")));
        _manager = CreateManager();

        Assert.True(_manager.HasEntries(_user));
        Assert.Equal("Only mine", Assert.Single(await GetItemsAsync()).Name);
        Assert.False(_manager.HasEntries(CreateUser("other")));
    }

    [Fact]
    public void UnreadableFile_IsNeverOverwritten()
    {
        var path = Path.Combine(_dataPath, "watchlists", _user.Id.ToString("N") + ".json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "[{");

        Assert.False(_manager.HasEntries(_user));
        Assert.Throws<JsonException>(() => Replace(Title("a", "New", BaseItemKind.Movie, null, null)));
        Assert.Equal("[{", File.ReadAllText(path));
    }

    private static User CreateUser(string name)
    {
        var user = new User(name, "provider", "reset") { Id = Guid.NewGuid() };
        user.AddDefaultPermissions();
        return user;
    }

    private static Dictionary<string, string> Ids(string provider, string id)
        => new() { [provider] = id };

    private static WatchlistSourceItem Title(string key, string name, BaseItemKind type, int? year, Dictionary<string, string>? ids)
        => new() { Key = key, Name = name, Type = type, ProductionYear = year, ProviderIds = ids };

    private BaseItem CreateMovie(string name, int? year = null, Dictionary<string, string>? ids = null, bool hidden = false)
        => Create<Movie>(name, year, ids, hidden);

    private BaseItem CreateSeries(string name, int? year = null, Dictionary<string, string>? ids = null)
        => Create<Series>(name, year, ids, false);

    private T Create<T>(string name, int? year, Dictionary<string, string>? ids, bool hidden)
        where T : BaseItem
    {
        // Visibility rules belong to BaseItem and depend on static server state, so only their outcome is set here.
        var mock = new Mock<T> { CallBase = true };
        mock.Setup(m => m.GetClientTypeName()).Returns(typeof(T).Name);
        mock.Setup(m => m.IsVisibleStandalone(It.IsAny<User>())).Returns(() => !_hidden.Contains(mock.Object.Id));
        mock.Object.Id = Guid.NewGuid();
        mock.Object.Name = name;
        mock.Object.ProductionYear = year;
        mock.Object.ProviderIds = ids ?? [];
        if (hidden)
        {
            _hidden.Add(mock.Object.Id);
        }

        return mock.Object;
    }

    private void Replace(params WatchlistSourceItem[] items)
        => _manager.ReplaceSource(_user, "later", items);

    private Task<IReadOnlyList<WatchlistItemDto>> GetItemsAsync()
        => _manager.GetItemsAsync(_user, TestContext.Current.CancellationToken);

    private WatchlistManager CreateManager()
    {
        var paths = new Mock<IApplicationPaths>();
        paths.Setup(m => m.DataPath).Returns(_dataPath);

        var libraryManager = new Mock<ILibraryManager>();
        libraryManager.Setup(m => m.GetItemList(It.IsAny<InternalItemsQuery>())).Returns((InternalItemsQuery query) => Query(query));

        return new WatchlistManager(paths.Object, libraryManager.Object, _airedSeasons.Object, NullLogger<WatchlistManager>.Instance);
    }

    private IReadOnlyList<BaseItem> Query(InternalItemsQuery query)
    {
        if (query.IncludeItemTypes.Contains(BaseItemKind.Season))
        {
            return _seasons;
        }

        if (query.HasAnyProviderIds is not null)
        {
            return _library.Where(item => item.ProviderIds.Any(id => query.HasAnyProviderIds.TryGetValue(id.Key, out var values) && values.Contains(id.Value))).ToList();
        }

        Assert.False(query.HasTmdbId);
        Assert.False(query.HasImdbId);
        return _library.Where(item => !item.ProviderIds.ContainsKey("Tmdb")
            && !item.ProviderIds.ContainsKey("Imdb")
            && !(query.HasTvdbId == false && item.ProviderIds.ContainsKey("Tvdb"))).ToList();
    }
}

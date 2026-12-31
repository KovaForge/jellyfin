using System;
using System.Net;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Extensions.Json;
using MediaBrowser.Model.Watchlists;
using Xunit;

namespace Jellyfin.Server.Integration.Tests.Controllers;

public sealed class WatchlistControllerTests : IClassFixture<JellyfinApplicationFactory>
{
    private readonly JellyfinApplicationFactory _factory;
    private static string? _accessToken;

    public WatchlistControllerTests(JellyfinApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task GetWatchlist_Anonymous_Unauthorized()
    {
        using var response = await _factory.CreateClient().GetAsync("Watchlist", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ReplaceSource_SavedTitles_AppearInListAndView()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.AddAuthHeader(_accessToken ??= await AuthHelper.CompleteStartupAsync(client));
        var user = await AuthHelper.GetUserDtoAsync(client);

        using var response = await client.PutAsJsonAsync(
            $"Watchlist/Sources/later?userId={user.Id}",
            new[] { new WatchlistSourceItem { Key = "1", Name = "Not here yet", Type = BaseItemKind.Movie } },
            JsonDefaults.Options,
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var watchlist = await client.GetFromJsonAsync<WatchlistResult>("Watchlist", JsonDefaults.Options, TestContext.Current.CancellationToken);
        var item = Assert.Single(watchlist!.Items);
        Assert.Equal(WatchlistAvailability.NotInLibrary, item.Availability);

        var views = await client.GetStringAsync("UserViews", TestContext.Current.CancellationToken);
        Assert.Contains(watchlist.ViewId.ToString("N"), views, StringComparison.Ordinal);

        var viewItems = await client.GetStringAsync($"Items?parentId={watchlist.ViewId:N}", TestContext.Current.CancellationToken);
        Assert.Contains("\"TotalRecordCount\":0", viewItems, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("later", BaseItemKind.Episode)]
    [InlineData("Not%20valid", BaseItemKind.Movie)]
    public async Task ReplaceSource_InvalidRequest_BadRequest(string source, BaseItemKind type)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.AddAuthHeader(_accessToken ??= await AuthHelper.CompleteStartupAsync(client));
        var user = await AuthHelper.GetUserDtoAsync(client);

        using var response = await client.PutAsJsonAsync(
            $"Watchlist/Sources/{source}?userId={user.Id}",
            new[] { new WatchlistSourceItem { Key = "1", Name = "Title", Type = type } },
            JsonDefaults.Options,
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ItemRequests_UnknownIds_NotFound()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.AddAuthHeader(_accessToken ??= await AuthHelper.CompleteStartupAsync(client));

        using var add = await client.PostAsync($"Watchlist/Items/{Guid.NewGuid()}", null, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, add.StatusCode);

        using var remove = await client.DeleteAsync($"Watchlist/Items/{Guid.NewGuid()}", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, remove.StatusCode);
    }
}

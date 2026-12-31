using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Api.Helpers;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Extensions;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Watchlists;
using MediaBrowser.Model.Watchlists;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Api.Controllers;

/// <summary>
/// The Watchlist controller.
/// </summary>
[Route("Watchlist")]
[Authorize]
public class WatchlistController : BaseJellyfinApiController
{
    private readonly IWatchlistManager _watchlistManager;
    private readonly IUserManager _userManager;
    private readonly ILibraryManager _libraryManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="WatchlistController"/> class.
    /// </summary>
    /// <param name="watchlistManager">Instance of the <see cref="IWatchlistManager"/> interface.</param>
    /// <param name="userManager">Instance of the <see cref="IUserManager"/> interface.</param>
    /// <param name="libraryManager">Instance of the <see cref="ILibraryManager"/> interface.</param>
    public WatchlistController(IWatchlistManager watchlistManager, IUserManager userManager, ILibraryManager libraryManager)
    {
        _watchlistManager = watchlistManager;
        _userManager = userManager;
        _libraryManager = libraryManager;
    }

    /// <summary>
    /// Gets the saved titles of a profile with their library availability.
    /// </summary>
    /// <param name="userId">Optional. The profile. Defaults to the current one.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <response code="200">Watchlist returned.</response>
    /// <response code="404">Profile not found.</response>
    /// <returns>The Watchlist.</returns>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<WatchlistResult>> GetWatchlist([FromQuery] Guid? userId, CancellationToken cancellationToken)
    {
        var user = GetUser(userId);
        if (user is null)
        {
            return NotFound();
        }

        return new WatchlistResult
        {
            ViewId = _libraryManager.GetNamedViewId(user, Guid.Empty, CollectionType.watchlist),
            Items = await _watchlistManager.GetItemsAsync(user, cancellationToken).ConfigureAwait(false)
        };
    }

    /// <summary>
    /// Saves a library movie or series.
    /// </summary>
    /// <param name="itemId">The library item id.</param>
    /// <param name="userId">Optional. The profile. Defaults to the current one.</param>
    /// <response code="204">Title saved.</response>
    /// <response code="400">The item is not a movie or series.</response>
    /// <response code="404">Profile or item not found.</response>
    /// <returns>No content on success.</returns>
    [HttpPost("Items/{itemId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult AddWatchlistItem([FromRoute, Required] Guid itemId, [FromQuery] Guid? userId)
    {
        var user = GetUser(userId);
        var item = user is null ? null : _libraryManager.GetItemById<BaseItem>(itemId, user);
        if (user is null || item is null)
        {
            return NotFound();
        }

        if (!IsSupported(item.GetBaseItemKind()))
        {
            return BadRequest("Only movies and series can be saved.");
        }

        _watchlistManager.AddItem(user, item);
        return NoContent();
    }

    /// <summary>
    /// Removes a title that was saved in Jellyfin.
    /// </summary>
    /// <param name="entryId">The Watchlist entry id.</param>
    /// <param name="userId">Optional. The profile. Defaults to the current one.</param>
    /// <response code="204">Title removed.</response>
    /// <response code="404">Profile or removable entry not found.</response>
    /// <returns>No content on success.</returns>
    [HttpDelete("Items/{entryId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult RemoveWatchlistItem([FromRoute, Required] Guid entryId, [FromQuery] Guid? userId)
    {
        var user = GetUser(userId);
        return user is not null && _watchlistManager.RemoveItem(user, entryId)
            ? NoContent()
            : NotFound();
    }

    /// <summary>
    /// Replaces every entry of one external source for a profile. Other entries are not changed.
    /// </summary>
    /// <param name="source">The source name.</param>
    /// <param name="userId">The profile.</param>
    /// <param name="items">The complete list of titles in the source.</param>
    /// <response code="204">Source replaced.</response>
    /// <response code="400">The list is not valid.</response>
    /// <response code="404">Profile not found.</response>
    /// <returns>No content on success.</returns>
    [HttpPut("Sources/{source}")]
    [Authorize(Policy = Policies.RequiresElevation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult ReplaceWatchlistSource(
        [FromRoute, Required, RegularExpression("^[a-z0-9-]{1,32}$")] string source,
        [FromQuery, Required] Guid userId,
        [FromBody, Required] IReadOnlyList<WatchlistSourceItem> items)
    {
        var user = GetUser(userId);
        if (user is null)
        {
            return NotFound();
        }

        if (items.Any(item => !IsSupported(item.Type)) || items.DistinctBy(item => item.Key).Count() != items.Count)
        {
            return BadRequest("Every title must be a movie or series with a unique key.");
        }

        _watchlistManager.ReplaceSource(user, source, items);
        return NoContent();
    }

    private static bool IsSupported(BaseItemKind kind)
        => kind is BaseItemKind.Movie or BaseItemKind.Series;

    private User? GetUser(Guid? userId)
    {
        var id = RequestHelpers.GetUserId(User, userId);
        return id.IsEmpty() ? null : _userManager.GetUserById(id);
    }
}

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations.Entities;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Model.Watchlists;

namespace MediaBrowser.Controller.Watchlists;

/// <summary>
/// Stores the titles each profile has saved and resolves them against the library.
/// </summary>
public interface IWatchlistManager
{
    /// <summary>
    /// Gets a value indicating whether the profile has saved any title.
    /// </summary>
    /// <param name="user">The profile.</param>
    /// <returns><c>true</c> if at least one title is saved.</returns>
    bool HasEntries(User user);

    /// <summary>
    /// Gets the ids of the saved titles that are in the library and visible to the profile.
    /// </summary>
    /// <param name="user">The profile.</param>
    /// <returns>The library item ids.</returns>
    IReadOnlyList<Guid> GetLibraryItemIds(User user);

    /// <summary>
    /// Gets the saved titles with their availability. Titles whose library item is hidden from the profile are left out.
    /// </summary>
    /// <param name="user">The profile.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The saved titles, newest first.</returns>
    Task<IReadOnlyList<WatchlistItemDto>> GetItemsAsync(User user, CancellationToken cancellationToken);

    /// <summary>
    /// Saves a library movie or series. Saving a title twice has no effect.
    /// </summary>
    /// <param name="user">The profile.</param>
    /// <param name="item">The movie or series.</param>
    void AddItem(User user, BaseItem item);

    /// <summary>
    /// Removes an entry that was saved in Jellyfin. Entries of an external source are not removed.
    /// </summary>
    /// <param name="user">The profile.</param>
    /// <param name="entryId">The entry id.</param>
    /// <returns><c>true</c> if an entry was removed.</returns>
    bool RemoveItem(User user, Guid entryId);

    /// <summary>
    /// Replaces all entries of one external source, leaving every other entry untouched.
    /// </summary>
    /// <param name="user">The profile.</param>
    /// <param name="source">The source name.</param>
    /// <param name="items">The complete list of titles in the source.</param>
    void ReplaceSource(User user, string source, IReadOnlyList<WatchlistSourceItem> items);
}

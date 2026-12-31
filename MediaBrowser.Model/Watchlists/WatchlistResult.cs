using System;
using System.Collections.Generic;

namespace MediaBrowser.Model.Watchlists;

/// <summary>
/// The Watchlist of a profile.
/// </summary>
public class WatchlistResult
{
    /// <summary>
    /// Gets or sets the id of the profile's Watchlist view.
    /// </summary>
    public Guid ViewId { get; set; }

    /// <summary>
    /// Gets or sets the saved titles, newest first.
    /// </summary>
    public required IReadOnlyList<WatchlistItemDto> Items { get; set; }
}

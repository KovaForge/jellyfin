using System;
using System.Collections.Generic;
using Jellyfin.Data.Enums;
using MediaBrowser.Model.Entities;

namespace Emby.Server.Implementations.Watchlists;

/// <summary>
/// A stored Watchlist entry.
/// </summary>
internal sealed class WatchlistEntry : IHasProviderIds
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public BaseItemKind Type { get; set; }

    public int? ProductionYear { get; set; }

    public Dictionary<string, string> ProviderIds { get; set; } = [];

    public string? PosterUrl { get; set; }

    public DateTime DateAdded { get; set; }

    public string? Source { get; set; }

    public string? SourceKey { get; set; }
}

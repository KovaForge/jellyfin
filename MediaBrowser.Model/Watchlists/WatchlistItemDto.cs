using System;
using System.Collections.Generic;
using Jellyfin.Data.Enums;

namespace MediaBrowser.Model.Watchlists;

/// <summary>
/// A saved title with its current library availability.
/// </summary>
public class WatchlistItemDto
{
    /// <summary>
    /// Gets or sets the entry id.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the title.
    /// </summary>
    public required string Name { get; set; }

    /// <summary>
    /// Gets or sets the media type.
    /// </summary>
    public BaseItemKind Type { get; set; }

    /// <summary>
    /// Gets or sets the production year.
    /// </summary>
    public int? ProductionYear { get; set; }

    /// <summary>
    /// Gets or sets the provider ids.
    /// </summary>
    public required IReadOnlyDictionary<string, string> ProviderIds { get; set; }

    /// <summary>
    /// Gets or sets the availability.
    /// </summary>
    public WatchlistAvailability Availability { get; set; }

    /// <summary>
    /// Gets or sets the id of the matching library item.
    /// </summary>
    public Guid? ItemId { get; set; }

    /// <summary>
    /// Gets or sets the number of regular seasons in the library.
    /// </summary>
    public int? SeasonsInLibrary { get; set; }

    /// <summary>
    /// Gets or sets the number of regular seasons that have aired, when known.
    /// </summary>
    public int? SeasonsAired { get; set; }

    /// <summary>
    /// Gets or sets the poster address for a title that is not in the library.
    /// </summary>
    public string? PosterUrl { get; set; }

    /// <summary>
    /// Gets or sets the date the title was saved.
    /// </summary>
    public DateTime DateAdded { get; set; }

    /// <summary>
    /// Gets or sets the external source, or <c>null</c> when the title was saved in Jellyfin.
    /// </summary>
    public string? Source { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the title within its external source.
    /// </summary>
    public string? SourceKey { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the profile may play the matching library item.
    /// </summary>
    public bool CanPlay { get; set; }
}

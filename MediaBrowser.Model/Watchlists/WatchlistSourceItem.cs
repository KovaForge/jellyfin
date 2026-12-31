using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Jellyfin.Data.Enums;

namespace MediaBrowser.Model.Watchlists;

/// <summary>
/// A title supplied by an external save-for-later source.
/// </summary>
public class WatchlistSourceItem
{
    /// <summary>
    /// Gets or sets the stable identifier of the title within its source.
    /// </summary>
    [Required]
    [StringLength(200, MinimumLength = 1)]
    public required string Key { get; set; }

    /// <summary>
    /// Gets or sets the title.
    /// </summary>
    [Required]
    [StringLength(500, MinimumLength = 1)]
    public required string Name { get; set; }

    /// <summary>
    /// Gets or sets the media type, either <see cref="BaseItemKind.Movie"/> or <see cref="BaseItemKind.Series"/>.
    /// </summary>
    public BaseItemKind Type { get; set; }

    /// <summary>
    /// Gets or sets the production year.
    /// </summary>
    public int? ProductionYear { get; set; }

    /// <summary>
    /// Gets or sets the provider ids.
    /// </summary>
    public Dictionary<string, string>? ProviderIds { get; set; }

    /// <summary>
    /// Gets or sets the TMDb poster address shown while the title is not in the library.
    /// </summary>
    public string? PosterUrl { get; set; }

    /// <summary>
    /// Gets or sets the date the title was saved.
    /// </summary>
    public DateTime? DateAdded { get; set; }
}

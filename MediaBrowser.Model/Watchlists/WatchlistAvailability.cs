namespace MediaBrowser.Model.Watchlists;

/// <summary>
/// Describes how much of a saved title can be watched from the library.
/// </summary>
public enum WatchlistAvailability
{
    /// <summary>
    /// No matching library item exists.
    /// </summary>
    NotInLibrary = 0,

    /// <summary>
    /// The series is in the library, but aired seasons are missing or their number is unknown.
    /// </summary>
    SomeSeasonsAvailable = 1,

    /// <summary>
    /// The movie, or every aired season of the series, is in the library.
    /// </summary>
    ReadyToWatch = 2
}

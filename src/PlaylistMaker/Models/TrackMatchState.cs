namespace PlaylistMaker.Models
{
    /// <summary>What happened to one line of the text file while the import looked for its file.</summary>
    public enum TrackMatchState
    {
        /// <summary>Nothing on disk looked enough like the line.</summary>
        NotFound = 0,

        /// <summary>The matcher picked this file.</summary>
        Matched = 1,

        /// <summary>The user picked this file by hand, so its similarity does not matter.</summary>
        Picked = 2,

        /// <summary>The user dropped this line, so it will not reach the playlist.</summary>
        Skipped = 3
    }

    /// <summary>Which colour a row of the import window gets.</summary>
    public enum TrackMatchSeverity
    {
        /// <summary>Close enough (or picked by hand): no background.</summary>
        Acceptable = 0,

        /// <summary>Below the yellow threshold: the row is highlighted.</summary>
        Warning = 1,

        /// <summary>Below the red threshold, or no file at all: the row is highlighted harder.</summary>
        Problem = 2,

        /// <summary>Dropped by the user: grey text, no background.</summary>
        Skipped = 3
    }
}

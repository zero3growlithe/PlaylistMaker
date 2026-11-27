namespace PlaylistMaker.Services
{
    /// <summary>
    /// One way of reading a line of the text file. The same line is scored more than once - whole, without its
    /// bracketed parts, and (when it looks like "artists - title") only its title - and <see cref="Ceiling"/>
    /// says how much that reading can ever be worth. Comparing a whole line with a whole file name stays the
    /// only way to reach a perfect score, so a match that leans on the title alone always shows up as a near
    /// miss instead of pretending the names are identical.
    /// </summary>
    public sealed class TrackQueryForm
    {
        private static readonly string[] EmptyTokens = new string[0];

        public TrackQueryForm(string normalized, double ceiling)
        {
            Normalized = normalized ?? string.Empty;
            Ceiling = ceiling;
            Tokens = Normalized.Length == 0 ? EmptyTokens : TrackNameMatcher.Tokenize(Normalized);
        }

        /// <summary>The line reduced by <see cref="TrackNameMatcher.Normalize"/>.</summary>
        public string Normalized { get; }

        public string[] Tokens { get; }

        /// <summary>The highest score this reading is allowed to produce, 0.0 to 1.0.</summary>
        public double Ceiling { get; }

        /// <summary>True for the whole line, which is the only form that may score a perfect 1.0.</summary>
        public bool IsWholeLine => Ceiling >= 1.0;
    }
}

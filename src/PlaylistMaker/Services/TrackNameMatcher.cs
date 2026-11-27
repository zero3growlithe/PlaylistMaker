using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PlaylistMaker.Services
{
    /// <summary>One music file the matcher may pick, with its name already reduced to the comparable forms.</summary>
    public sealed class TrackNameCandidate
    {
        private static readonly string[] EmptyTokens = new string[0];

        public TrackNameCandidate(string fullPath)
        {
            FullPath = fullPath ?? string.Empty;
            string fileName = System.IO.Path.GetFileNameWithoutExtension(FullPath);
            NormalizedName = TrackNameMatcher.Normalize(fileName);
            Tokens = NormalizedName.Length == 0 ? EmptyTokens : TrackNameMatcher.Tokenize(NormalizedName);

            // JDownloader and friends decorate downloaded names: "Bitches (128kbit_AAC).m4a". The bracketed
            // part is bitrate/language/encoder noise, so every name is also offered without it.
            string stripped = TrackNameMatcher.StripBracketed(fileName);
            CleanNormalizedName = TrackNameMatcher.Normalize(stripped);
            CleanTokens = CleanNormalizedName.Length == 0 ? EmptyTokens : TrackNameMatcher.Tokenize(CleanNormalizedName);
        }

        public string FullPath { get; }

        /// <summary>File name without extension, lower case, de-accented, punctuation turned into single spaces.</summary>
        public string NormalizedName { get; }

        public string[] Tokens { get; }

        /// <summary>The same name with every "(...)", "[...]" and "{...}" segment removed; empty when nothing is left.</summary>
        public string CleanNormalizedName { get; }

        public string[] CleanTokens { get; }
    }

    /// <summary>
    /// Turns "track names" into something comparable and scores how close two of them are.
    /// Both sides are reduced the same way (<see cref="Normalize"/>), so case, accents, punctuation,
    /// a leading track number and the file extension never decide a match.
    /// </summary>
    public static class TrackNameMatcher
    {
        /// <summary>
        /// A file name that contains every word of the text line scores this instead of a full 1.0, so a
        /// perfect score really does mean "the same name": "Artist - Title" against
        /// "Artist - Title (Official Video).mp3" is a near miss that the colours still show.
        /// </summary>
        private const double TokenCoverageCeiling = 0.98;

        /// <summary>Two words that differ by one letter ("Luky"/"Lucky") still count as the same word.</summary>
        private const double TokenSimilarityFloor = 0.80;

        /// <summary>
        /// What a word that only nearly matches is worth, so a typo inside a long file name lands just below
        /// the yellow line instead of falling all the way to red.
        /// </summary>
        private const double TokenPartialCredit = 0.90;

        /// <summary>The whole line against the whole file name is the only reading that may reach 1.0.</summary>
        private const double WholeLineCeiling = 1.0;

        /// <summary>The whole line without its own bracketed parts, against the whole file name.</summary>
        private const double StrippedLineCeiling = 0.99;

        /// <summary>Only the title of the line ("artists - title") against the whole file name.</summary>
        private const double TitleCeiling = 0.97;

        /// <summary>Only the title, and without the title's own bracketed parts.</summary>
        private const double StrippedTitleCeiling = 0.96;

        /// <summary>Any reading of the line against a file name whose bracketed parts are ignored.</summary>
        private const double StrippedFileNameCeiling = 0.99;

        /// <summary>How many readings of one line are scored; text-file lines are short, so this is plenty.</summary>
        private const int MaximumQueryForms = 8;

        /// <summary>Separators that sit between the artist block and the title.</summary>
        private static readonly string[] TitleSeparators = { " - ", " – ", " — ", " | " };

        private const string MiddleDotSeparator = " · ";

        private static readonly Regex LeadingTrackNumber = new Regex(
            @"^\s*\d{1,3}\s*(?:[\.\)\-_:]|\s)\s*",
            RegexOptions.CultureInvariant | RegexOptions.Compiled);

        /// <summary>"(128kbit_AAC)", "[Official Video]" - the parts of a downloaded name that carry no title.</summary>
        private static readonly Regex BracketedPart = new Regex(
            @"[\(\[\{][^\)\]\}]*[\)\]\}]",
            RegexOptions.CultureInvariant | RegexOptions.Compiled);

        /// <summary>Letters that survive Unicode decomposition as themselves and have to be mapped by hand.</summary>
        private static readonly Dictionary<char, string> SpecialLetters = new Dictionary<char, string>
        {
            { 'ł', "l" },
            { 'ø', "o" },
            { 'đ', "d" },
            { 'ð', "d" },
            { 'þ', "th" },
            { 'æ', "ae" },
            { 'œ', "oe" },
            { 'ß', "ss" },
            { 'ı', "i" }
        };

        /// <summary>Lower case, de-accented, alphanumeric words separated by single spaces, leading track number dropped.</summary>
        public static string Normalize(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return string.Empty;
            }

            string working = text.Trim();
            Match numbered = LeadingTrackNumber.Match(working);
            if (numbered.Success && numbered.Length < working.Length)
            {
                working = working.Substring(numbered.Length);
            }

            string decomposed;
            try
            {
                decomposed = working.Normalize(NormalizationForm.FormD);
            }
            catch (ArgumentException)
            {
                decomposed = working;
            }

            StringBuilder builder = new StringBuilder(decomposed.Length);
            bool lastWasSpace = true;
            foreach (char character in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
                {
                    continue;
                }

                char lower = char.ToLowerInvariant(character);
                if (SpecialLetters.TryGetValue(lower, out string? replacement))
                {
                    builder.Append(replacement);
                    lastWasSpace = false;
                    continue;
                }

                if (char.IsLetterOrDigit(lower))
                {
                    builder.Append(lower);
                    lastWasSpace = false;
                    continue;
                }

                if (!lastWasSpace)
                {
                    builder.Append(' ');
                    lastWasSpace = true;
                }
            }

            return builder.ToString().Trim();
        }

        public static string[] Tokenize(string normalized)
        {
            if (string.IsNullOrEmpty(normalized))
            {
                return new string[0];
            }
            return normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        }

        /// <summary>Drops "(...)", "[...]" and "{...}" segments - bitrate, language and encoder noise in downloaded names.</summary>
        public static string StripBracketed(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return string.Empty;
            }
            return BracketedPart.Replace(text, " ").Trim();
        }

        /// <summary>
        /// The title part of a line that carries artists or an album in front of it. "Everything after the first
        /// separator" and "everything after the last one" are both offered, because a line can be either
        /// "Artist - Title" or "Artist - Album - 03 - Title".
        /// </summary>
        public static List<string> ExtractTitles(string line)
        {
            List<string> titles = new List<string>();
            if (string.IsNullOrWhiteSpace(line))
            {
                return titles;
            }

            string trimmed = line.Trim();
            int firstSeparator = -1;
            int firstSeparatorLength = 0;
            int lastSeparator = -1;
            int lastSeparatorLength = 0;

            foreach (string separator in TitleSeparators)
            {
                int index = trimmed.IndexOf(separator, StringComparison.Ordinal);
                if (index >= 0 && (firstSeparator < 0 || index < firstSeparator))
                {
                    firstSeparator = index;
                    firstSeparatorLength = separator.Length;
                }

                index = trimmed.LastIndexOf(separator, StringComparison.Ordinal);
                if (index > lastSeparator)
                {
                    lastSeparator = index;
                    lastSeparatorLength = separator.Length;
                }
            }

            if (firstSeparator >= 0)
            {
                titles.Add(trimmed.Substring(firstSeparator + firstSeparatorLength).Trim());
            }
            if (lastSeparator >= 0 && lastSeparator != firstSeparator)
            {
                titles.Add(trimmed.Substring(lastSeparator + lastSeparatorLength).Trim());
            }

            int middleDot = trimmed.LastIndexOf(MiddleDotSeparator, StringComparison.Ordinal);
            if (middleDot >= 0)
            {
                titles.Add(trimmed.Substring(middleDot + MiddleDotSeparator.Length).Trim());
            }

            titles.RemoveAll(title => title.Length == 0);
            return titles;
        }

        /// <summary>
        /// Every way this line is worth comparing: whole, whole without bracketed parts, and - for lines that put
        /// artists in front - each title reading, again with and without its own bracketed parts.
        /// </summary>
        public static List<TrackQueryForm> BuildQueryForms(string line)
        {
            List<TrackQueryForm> forms = new List<TrackQueryForm>();
            if (string.IsNullOrWhiteSpace(line))
            {
                return forms;
            }

            string trimmed = line.Trim();
            AddForm(forms, trimmed, WholeLineCeiling);
            AddForm(forms, StripBracketed(trimmed), StrippedLineCeiling);

            foreach (string title in ExtractTitles(trimmed))
            {
                AddForm(forms, title, TitleCeiling);
                AddForm(forms, StripBracketed(title), StrippedTitleCeiling);
            }

            return forms;
        }

        /// <summary>How close a text line is to one candidate file, 0.0 (unrelated) to 1.0 (the same name).</summary>
        public static double Score(string textLine, TrackNameCandidate candidate)
        {
            if (candidate == null)
            {
                return 0.0;
            }
            return ScoreForms(BuildQueryForms(textLine), candidate);
        }

        /// <summary>Same as <see cref="Score(string, TrackNameCandidate)"/> for a path the user picked by hand.</summary>
        public static double ScorePath(string textLine, string candidatePath)
        {
            if (string.IsNullOrWhiteSpace(candidatePath))
            {
                return 0.0;
            }
            return Score(textLine, new TrackNameCandidate(candidatePath));
        }

        /// <summary>The best score any reading of the line reaches against any reading of the file name.</summary>
        internal static double ScoreForms(IReadOnlyList<TrackQueryForm> forms, TrackNameCandidate candidate)
        {
            if (forms == null || forms.Count == 0 || candidate == null)
            {
                return 0.0;
            }

            bool hasCleanName = candidate.CleanNormalizedName.Length > 0
                && !string.Equals(candidate.CleanNormalizedName, candidate.NormalizedName, StringComparison.Ordinal);

            double best = 0.0;
            foreach (TrackQueryForm form in forms)
            {
                // a reading whose ceiling is already below the best score cannot improve it
                if (form.Ceiling > best)
                {
                    double score = ScoreAgainst(form.Normalized, form.Tokens, candidate.NormalizedName, candidate.Tokens);
                    best = Math.Max(best, Math.Min(score, form.Ceiling));
                }

                if (!hasCleanName)
                {
                    continue;
                }

                double cleanCeiling = Math.Min(form.Ceiling, StrippedFileNameCeiling);
                if (cleanCeiling <= best)
                {
                    continue;
                }

                double cleanScore = ScoreAgainst(form.Normalized, form.Tokens, candidate.CleanNormalizedName, candidate.CleanTokens);
                best = Math.Max(best, Math.Min(cleanScore, cleanCeiling));
            }
            return best;
        }

        internal static double ScoreAgainst(
            string normalizedQuery,
            string[] queryTokens,
            string normalizedCandidate,
            string[] candidateTokens)
        {
            if (normalizedQuery.Length == 0 || normalizedCandidate.Length == 0)
            {
                return 0.0;
            }
            if (string.Equals(normalizedQuery, normalizedCandidate, StringComparison.Ordinal))
            {
                return 1.0;
            }

            double distanceScore = LevenshteinSimilarity(normalizedQuery, normalizedCandidate);
            if (queryTokens.Length == 0 || candidateTokens.Length == 0)
            {
                return distanceScore;
            }

            int matchableTokens = 0;
            double coveredTokens = 0.0;
            foreach (string token in queryTokens)
            {
                // single letters ("a", "&") decide nothing and would match almost every file
                if (token.Length < 2)
                {
                    continue;
                }
                matchableTokens++;
                coveredTokens += TokenCredit(candidateTokens, token);
            }

            if (matchableTokens == 0 || coveredTokens == 0.0)
            {
                return distanceScore;
            }

            double coverageScore = coveredTokens / matchableTokens * TokenCoverageCeiling;
            return Math.Max(distanceScore, coverageScore);
        }

        /// <summary>1.0 for the same word, <see cref="TokenPartialCredit"/> for a near miss, 0.0 for a different word.</summary>
        private static double TokenCredit(string[] candidateTokens, string token)
        {
            double bestSimilarity = 0.0;
            foreach (string candidateToken in candidateTokens)
            {
                if (string.Equals(candidateToken, token, StringComparison.Ordinal))
                {
                    return 1.0;
                }
                if (candidateToken.Length < 2)
                {
                    continue;
                }
                double similarity = LevenshteinSimilarity(candidateToken, token);
                if (similarity > bestSimilarity)
                {
                    bestSimilarity = similarity;
                }
            }
            return bestSimilarity >= TokenSimilarityFloor ? TokenPartialCredit : 0.0;
        }

        private static void AddForm(List<TrackQueryForm> forms, string text, double ceiling)
        {
            if (forms.Count >= MaximumQueryForms)
            {
                return;
            }

            string normalized = Normalize(text);
            if (normalized.Length == 0)
            {
                return;
            }

            for (int index = 0; index < forms.Count; index++)
            {
                if (!string.Equals(forms[index].Normalized, normalized, StringComparison.Ordinal))
                {
                    continue;
                }
                // the same text reached twice keeps the better ceiling
                if (ceiling > forms[index].Ceiling)
                {
                    forms[index] = new TrackQueryForm(normalized, ceiling);
                }
                return;
            }

            forms.Add(new TrackQueryForm(normalized, ceiling));
        }

        /// <summary>1.0 for identical strings, 0.0 when nothing matches; edit distance over the longer of the two.</summary>
        internal static double LevenshteinSimilarity(string left, string right)
        {
            if (string.Equals(left, right, StringComparison.Ordinal))
            {
                return 1.0;
            }
            if (left.Length == 0 || right.Length == 0)
            {
                return 0.0;
            }

            int longest = Math.Max(left.Length, right.Length);
            int distance = LevenshteinDistance(left, right);
            double similarity = 1.0 - (double)distance / longest;
            return similarity < 0.0 ? 0.0 : similarity;
        }

        private static int LevenshteinDistance(string left, string right)
        {
            // shorter string on the columns keeps the row buffers small
            if (left.Length > right.Length)
            {
                string swap = left;
                left = right;
                right = swap;
            }

            int[] previous = new int[left.Length + 1];
            int[] current = new int[left.Length + 1];
            for (int column = 0; column <= left.Length; column++)
            {
                previous[column] = column;
            }

            for (int row = 1; row <= right.Length; row++)
            {
                current[0] = row;
                char rightCharacter = right[row - 1];
                for (int column = 1; column <= left.Length; column++)
                {
                    int substitutionCost = left[column - 1] == rightCharacter ? 0 : 1;
                    int deletion = previous[column] + 1;
                    int insertion = current[column - 1] + 1;
                    int substitution = previous[column - 1] + substitutionCost;
                    int best = deletion < insertion ? deletion : insertion;
                    current[column] = best < substitution ? best : substitution;
                }

                int[] swapRow = previous;
                previous = current;
                current = swapRow;
            }

            return previous[left.Length];
        }
    }
}

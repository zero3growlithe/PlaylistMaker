using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PlaylistMaker.Services
{
    /// <summary>One music file the matcher may pick, with its name already reduced to the comparable form.</summary>
    public sealed class TrackNameCandidate
    {
        private static readonly string[] EmptyTokens = new string[0];

        public TrackNameCandidate(string fullPath)
        {
            FullPath = fullPath ?? string.Empty;
            string fileName = System.IO.Path.GetFileNameWithoutExtension(FullPath);
            NormalizedName = TrackNameMatcher.Normalize(fileName);
            Tokens = NormalizedName.Length == 0 ? EmptyTokens : TrackNameMatcher.Tokenize(NormalizedName);
        }

        public string FullPath { get; }

        /// <summary>File name without extension, lower case, de-accented, punctuation turned into single spaces.</summary>
        public string NormalizedName { get; }

        public string[] Tokens { get; }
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

        private static readonly Regex LeadingTrackNumber = new Regex(
            @"^\s*\d{1,3}\s*(?:[\.\)\-_:]|\s)\s*",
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

        /// <summary>How close a text line is to one candidate file, 0.0 (unrelated) to 1.0 (the same name).</summary>
        public static double Score(string textLine, TrackNameCandidate candidate)
        {
            if (candidate == null)
            {
                return 0.0;
            }
            string normalizedQuery = Normalize(textLine);
            string[] queryTokens = Tokenize(normalizedQuery);
            return Score(normalizedQuery, queryTokens, candidate);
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

        internal static double Score(string normalizedQuery, string[] queryTokens, TrackNameCandidate candidate)
        {
            if (normalizedQuery.Length == 0 || candidate.NormalizedName.Length == 0)
            {
                return 0.0;
            }
            if (string.Equals(normalizedQuery, candidate.NormalizedName, StringComparison.Ordinal))
            {
                return 1.0;
            }

            double distanceScore = LevenshteinSimilarity(normalizedQuery, candidate.NormalizedName);
            if (queryTokens.Length == 0 || candidate.Tokens.Length == 0)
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
                coveredTokens += TokenCredit(candidate.Tokens, token);
            }

            if (matchableTokens == 0 || coveredTokens == 0.0)
            {
                return distanceScore;
            }

            double coverageScore = coveredTokens / matchableTokens * TokenCoverageCeiling;
            return Math.Max(distanceScore, coverageScore);
        }

        /// <summary>How many of the text line's words appear in the candidate; used to shortlist before the expensive score.</summary>
        internal static int CountTokenOverlap(string[] queryTokens, string[] candidateTokens)
        {
            if (queryTokens.Length == 0 || candidateTokens.Length == 0)
            {
                return 0;
            }

            int overlap = 0;
            foreach (string token in queryTokens)
            {
                if (token.Length < 2)
                {
                    continue;
                }
                if (HasExactToken(candidateTokens, token))
                {
                    overlap++;
                }
            }
            return overlap;
        }

        /// <summary>Exact word matches only: the shortlist has to stay cheap, so it may not compare letters.</summary>
        private static bool HasExactToken(string[] tokens, string token)
        {
            foreach (string candidateToken in tokens)
            {
                if (string.Equals(candidateToken, token, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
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

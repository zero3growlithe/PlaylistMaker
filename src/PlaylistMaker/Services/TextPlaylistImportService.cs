using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PlaylistMaker.Models;

namespace PlaylistMaker.Services
{
    /// <summary>
    /// Turns a text file of track names into matched files: one line is one track, the file behind it is
    /// looked for in one folder (optionally including its subfolders).
    /// </summary>
    public static class TextPlaylistImportService
    {
        /// <summary>How many candidates per line get the expensive comparison.</summary>
        private const int ShortlistSize = 24;

        /// <summary>Below this the row counts as "not found" - the matcher does not offer a file it barely recognises.</summary>
        private const double MinimumUsefulSimilarity = 0.34;

        /// <summary>Every line of the file, in order, each one still without a file.</summary>
        public static List<TrackMatchResult> ReadTrackNames(string textFilePath)
        {
            List<TrackMatchResult> results = new List<TrackMatchResult>();
            if (string.IsNullOrWhiteSpace(textFilePath) || !File.Exists(textFilePath))
            {
                return results;
            }

            string[] lines = File.ReadAllLines(textFilePath);
            for (int index = 0; index < lines.Length; index++)
            {
                string line = lines[index].Trim();
                if (line.Length == 0)
                {
                    continue;
                }
                // '#' and ';' are the comment markers of playlist files, so a pasted .m3u imports too
                if (line[0] == '#' || line[0] == ';')
                {
                    continue;
                }
                results.Add(new TrackMatchResult(index + 1, line));
            }
            return results;
        }

        /// <summary>
        /// Reads the text file and finds the best file for every line. A line that already is a full path to
        /// an existing music file is taken as it is; everything else is compared against the files under
        /// <paramref name="searchFolder"/>.
        /// </summary>
        public static List<TrackMatchResult> Match(
            string textFilePath,
            string searchFolder,
            bool includeSubfolders,
            double warningThreshold,
            double problemThreshold,
            CancellationToken cancellationToken)
        {
            List<TrackMatchResult> results = ReadTrackNames(textFilePath);
            if (results.Count == 0)
            {
                return results;
            }

            List<TrackNameCandidate> candidates = BuildCandidates(searchFolder, includeSubfolders, cancellationToken);
            Dictionary<string, List<int>> tokenIndex = BuildTokenIndex(candidates);
            HashSet<string> usedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (TrackMatchResult result in results)
            {
                cancellationToken.ThrowIfCancellationRequested();

                string line = result.SourceName;
                if (MusicFormats.IsMusicFile(line) && File.Exists(line))
                {
                    result.Assign(line, 1.0, true);
                    usedPaths.Add(line);
                    continue;
                }

                // a line may carry the extension ("01 - Song.mp3"); the candidate names never do
                string matchingText = MusicFormats.IsMusicFile(line) ? Path.GetFileNameWithoutExtension(line) : line;
                List<TrackQueryForm> forms = TrackNameMatcher.BuildQueryForms(matchingText);
                if (forms.Count == 0 || candidates.Count == 0)
                {
                    continue;
                }

                List<int> shortlist = BuildShortlist(forms, candidates, tokenIndex);

                int bestIndex = -1;
                double bestScore = 0.0;
                foreach (int candidateIndex in shortlist)
                {
                    TrackNameCandidate candidate = candidates[candidateIndex];
                    double score = TrackNameMatcher.ScoreForms(forms, candidate);
                    bool scoreIsBetter = score > bestScore;
                    if (score == bestScore && bestIndex >= 0)
                    {
                        // same score: prefer a file no other line has taken, then the shorter name
                        bool bestIsUsed = usedPaths.Contains(candidates[bestIndex].FullPath);
                        bool candidateIsUsed = usedPaths.Contains(candidate.FullPath);
                        scoreIsBetter = bestIsUsed && !candidateIsUsed;
                    }
                    if (scoreIsBetter)
                    {
                        bestScore = score;
                        bestIndex = candidateIndex;
                    }
                }

                if (bestIndex < 0 || bestScore < MinimumUsefulSimilarity)
                {
                    continue;
                }

                result.Assign(candidates[bestIndex].FullPath, bestScore, false);
                usedPaths.Add(candidates[bestIndex].FullPath);
            }

            foreach (TrackMatchResult result in results)
            {
                result.SetThresholds(warningThreshold, problemThreshold);
            }
            return results;
        }

        private static List<TrackNameCandidate> BuildCandidates(string searchFolder, bool includeSubfolders, CancellationToken cancellationToken)
        {
            List<TrackNameCandidate> candidates = new List<TrackNameCandidate>();
            if (string.IsNullOrWhiteSpace(searchFolder) || !Directory.Exists(searchFolder))
            {
                return candidates;
            }

            foreach (string path in MissingFileResolver.EnumerateFiles(searchFolder, includeSubfolders))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!MusicFormats.IsMusicFile(path))
                {
                    continue;
                }
                candidates.Add(new TrackNameCandidate(path));
            }
            return candidates;
        }

        /// <summary>Word -> candidate indices, so a line only has to look at files that share a word with it.</summary>
        private static Dictionary<string, List<int>> BuildTokenIndex(List<TrackNameCandidate> candidates)
        {
            Dictionary<string, List<int>> index = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            for (int candidateIndex = 0; candidateIndex < candidates.Count; candidateIndex++)
            {
                foreach (string token in candidates[candidateIndex].Tokens)
                {
                    if (token.Length < 2)
                    {
                        continue;
                    }
                    if (!index.TryGetValue(token, out List<int>? bucket))
                    {
                        bucket = new List<int>();
                        index[token] = bucket;
                    }
                    if (bucket.Count == 0 || bucket[bucket.Count - 1] != candidateIndex)
                    {
                        bucket.Add(candidateIndex);
                    }
                }
            }
            return index;
        }

        /// <summary>
        /// Candidates worth scoring for one line: everything that shares a word with any reading of it, ranked
        /// by the share of that reading the words cover - a file called just "Bitches" covers 100% of the title
        /// reading of a line full of artists, so it still makes the cut. When nothing shares a word, the files
        /// whose name has a similar length are offered instead, which catches a badly misspelled line.
        /// </summary>
        private static List<int> BuildShortlist(
            IReadOnlyList<TrackQueryForm> forms,
            List<TrackNameCandidate> candidates,
            Dictionary<string, List<int>> tokenIndex)
        {
            Dictionary<int, double> bestRatio = new Dictionary<int, double>();
            foreach (TrackQueryForm form in forms)
            {
                if (form.Tokens.Length == 0)
                {
                    continue;
                }

                Dictionary<int, int> overlapByCandidate = new Dictionary<int, int>();
                foreach (string token in form.Tokens)
                {
                    if (token.Length < 2 || !tokenIndex.TryGetValue(token, out List<int>? bucket))
                    {
                        continue;
                    }
                    foreach (int candidateIndex in bucket)
                    {
                        overlapByCandidate.TryGetValue(candidateIndex, out int overlap);
                        overlapByCandidate[candidateIndex] = overlap + 1;
                    }
                }

                foreach (KeyValuePair<int, int> pair in overlapByCandidate)
                {
                    double ratio = (double)pair.Value / form.Tokens.Length;
                    if (!bestRatio.TryGetValue(pair.Key, out double existing) || ratio > existing)
                    {
                        bestRatio[pair.Key] = ratio;
                    }
                }
            }

            int wholeLineLength = forms[0].Normalized.Length;
            List<int> ranked = new List<int>(bestRatio.Keys);
            ranked.Sort((left, right) =>
            {
                int ratioComparison = bestRatio[right].CompareTo(bestRatio[left]);
                if (ratioComparison != 0)
                {
                    return ratioComparison;
                }
                int leftDistance = Math.Abs(candidates[left].NormalizedName.Length - wholeLineLength);
                int rightDistance = Math.Abs(candidates[right].NormalizedName.Length - wholeLineLength);
                int distanceComparison = leftDistance.CompareTo(rightDistance);
                return distanceComparison != 0 ? distanceComparison : left.CompareTo(right);
            });

            if (ranked.Count > ShortlistSize)
            {
                ranked.RemoveRange(ShortlistSize, ranked.Count - ShortlistSize);
            }

            if (ranked.Count >= ShortlistSize / 3)
            {
                return ranked;
            }

            // nothing shares a word with this line: fall back to files of a comparable name length
            List<int> nearestByLength = new List<int>(ShortlistSize);
            for (int candidateIndex = 0; candidateIndex < candidates.Count; candidateIndex++)
            {
                if (ranked.Contains(candidateIndex))
                {
                    continue;
                }
                int distance = Math.Abs(candidates[candidateIndex].NormalizedName.Length - wholeLineLength);
                if (nearestByLength.Count == ShortlistSize && distance >= Math.Abs(candidates[nearestByLength[nearestByLength.Count - 1]].NormalizedName.Length - wholeLineLength))
                {
                    continue;
                }

                int insertAt = nearestByLength.Count;
                while (insertAt > 0
                    && Math.Abs(candidates[nearestByLength[insertAt - 1]].NormalizedName.Length - wholeLineLength) > distance)
                {
                    insertAt--;
                }
                nearestByLength.Insert(insertAt, candidateIndex);
                if (nearestByLength.Count > ShortlistSize)
                {
                    nearestByLength.RemoveAt(nearestByLength.Count - 1);
                }
            }

            foreach (int candidateIndex in nearestByLength)
            {
                ranked.Add(candidateIndex);
            }
            return ranked;
        }
    }
}

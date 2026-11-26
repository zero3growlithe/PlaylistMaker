using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;

namespace PlaylistMaker.Models
{
    /// <summary>
    /// One line of the text file next to the file the import found for it. The import window binds
    /// straight to this, so picking a different file or moving a threshold has to go through the
    /// properties below rather than through the backing fields.
    /// </summary>
    public sealed class TrackMatchResult : INotifyPropertyChanged
    {
        private const string UnknownText = "\u2014";
        private const double ExactMatchFloor = 0.999;

        private string foundPath = string.Empty;
        private double similarity;
        private TrackMatchState state = TrackMatchState.NotFound;
        private TrackMatchSeverity severity = TrackMatchSeverity.Problem;
        private double warningThreshold = 0.99;
        private double problemThreshold = 0.95;

        public TrackMatchResult(int lineNumber, string sourceName)
        {
            LineNumber = lineNumber;
            SourceName = sourceName ?? string.Empty;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>1-based line number in the text file, so the user can look the line up.</summary>
        public int LineNumber { get; }

        /// <summary>The line exactly as it was written in the text file.</summary>
        public string SourceName { get; }

        public string FoundPath => foundPath;

        public string FoundFileName
        {
            get
            {
                if (foundPath.Length == 0)
                {
                    return string.Empty;
                }
                string fileName = Path.GetFileName(foundPath);
                return fileName.Length == 0 ? foundPath : fileName;
            }
        }

        /// <summary>What the "Found file" cell shows: the clickable name, or a dash when there is nothing.</summary>
        public string FoundFileNameText => foundPath.Length == 0 ? UnknownText : FoundFileName;

        public string FoundFolder
        {
            get
            {
                if (foundPath.Length == 0)
                {
                    return string.Empty;
                }
                try
                {
                    return Path.GetDirectoryName(foundPath) ?? string.Empty;
                }
                catch (ArgumentException)
                {
                    return string.Empty;
                }
            }
        }

        public double Similarity => similarity;

        /// <summary>Similarity as a percentage, or a dash when the line has no file.</summary>
        public string SimilarityText => foundPath.Length == 0
            ? UnknownText
            : (similarity * 100.0).ToString("0.#", CultureInfo.CurrentCulture) + "%";

        public TrackMatchState State => state;

        public TrackMatchSeverity Severity => severity;

        public bool IsPicked => state == TrackMatchState.Picked;

        /// <summary>True when this line contributes a track to the playlist.</summary>
        public bool IsIncluded => state == TrackMatchState.Matched || state == TrackMatchState.Picked;

        public string StatusText
        {
            get
            {
                switch (state)
                {
                    case TrackMatchState.Matched:
                        return similarity >= ExactMatchFloor ? "exact name" : "similar name";
                    case TrackMatchState.Picked:
                        return "picked by hand";
                    case TrackMatchState.Skipped:
                        return "skipped";
                    default:
                        return "not found";
                }
            }
        }

        /// <summary>Shows a file for this line. <paramref name="pickedByHand"/> suppresses the colours.</summary>
        public void Assign(string fullPath, double similarityValue, bool pickedByHand)
        {
            foundPath = fullPath ?? string.Empty;
            similarity = foundPath.Length == 0 ? 0.0 : Clamp(similarityValue);
            state = foundPath.Length == 0
                ? TrackMatchState.NotFound
                : (pickedByHand ? TrackMatchState.Picked : TrackMatchState.Matched);
            UpdateSeverity();
            RaiseMatchChanged();
        }

        /// <summary>Drops this line from the import; the row stays visible but greyed out.</summary>
        public void Skip()
        {
            state = TrackMatchState.Skipped;
            UpdateSeverity();
            RaiseMatchChanged();
        }

        /// <summary>Puts a skipped line back to whatever the matcher had found for it.</summary>
        public void Unskip()
        {
            if (state != TrackMatchState.Skipped)
            {
                return;
            }
            state = foundPath.Length == 0 ? TrackMatchState.NotFound : TrackMatchState.Matched;
            UpdateSeverity();
            RaiseMatchChanged();
        }

        public void SetThresholds(double warning, double problem)
        {
            warningThreshold = Clamp(warning);
            problemThreshold = Clamp(problem);
            UpdateSeverity();
            RaisePropertyChanged(nameof(Severity));
        }

        private void UpdateSeverity()
        {
            switch (state)
            {
                case TrackMatchState.Skipped:
                    severity = TrackMatchSeverity.Skipped;
                    return;
                case TrackMatchState.Picked:
                    severity = TrackMatchSeverity.Acceptable;
                    return;
                case TrackMatchState.NotFound:
                    severity = TrackMatchSeverity.Problem;
                    return;
                default:
                    if (similarity >= warningThreshold)
                    {
                        severity = TrackMatchSeverity.Acceptable;
                    }
                    else if (similarity >= problemThreshold)
                    {
                        severity = TrackMatchSeverity.Warning;
                    }
                    else
                    {
                        severity = TrackMatchSeverity.Problem;
                    }
                    return;
            }
        }

        private void RaiseMatchChanged()
        {
            RaisePropertyChanged(nameof(FoundPath));
            RaisePropertyChanged(nameof(FoundFileName));
            RaisePropertyChanged(nameof(FoundFileNameText));
            RaisePropertyChanged(nameof(FoundFolder));
            RaisePropertyChanged(nameof(Similarity));
            RaisePropertyChanged(nameof(SimilarityText));
            RaisePropertyChanged(nameof(State));
            RaisePropertyChanged(nameof(Severity));
            RaisePropertyChanged(nameof(IsPicked));
            RaisePropertyChanged(nameof(IsIncluded));
            RaisePropertyChanged(nameof(StatusText));
        }

        private static double Clamp(double value)
        {
            if (value < 0.0)
            {
                return 0.0;
            }
            if (value > 1.0)
            {
                return 1.0;
            }
            return value;
        }

        private void RaisePropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}

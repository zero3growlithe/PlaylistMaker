using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using PlaylistMaker.Models;
using PlaylistMaker.Services;

namespace PlaylistMaker.Views
{
    /// <summary>
    /// The result of a text import: what each line of the text file said next to the file that was found for
    /// it. Every row can be re-pointed at another file by hand, and the yellow/red lines can be moved while
    /// looking at the list.
    /// </summary>
    public partial class TextImportMatchWindow : Window
    {
        private const double ExactMatchFloor = 0.999;

        private readonly List<TrackMatchResult> matchResults;

        /// <summary>
        /// Starts true: the sliders can raise ValueChanged while the window is still being built, and at that
        /// point the results are not there yet.
        /// </summary>
        private bool isSyncingThresholds = true;

        public TextImportMatchWindow(
            List<TrackMatchResult> matchResults,
            string textFilePath,
            string searchFolder,
            double warningThreshold,
            double problemThreshold)
        {
            InitializeComponent();

            this.matchResults = matchResults ?? new List<TrackMatchResult>();
            MatchList.ItemsSource = this.matchResults;

            HeaderText.Text = "\"" + Path.GetFileName(textFilePath) + "\" gave " + this.matchResults.Count
                + (this.matchResults.Count == 1 ? " track name" : " track names")
                + ", compared with the music files in \"" + searchFolder + "\". Click a file name to pick "
                + "another file for that line, or right-click a row to skip it.";

            WarningSlider.Value = ClampPercent(warningThreshold * 100.0);
            ProblemSlider.Value = ClampPercent(problemThreshold * 100.0);
            if (ProblemSlider.Value > WarningSlider.Value)
            {
                ProblemSlider.Value = WarningSlider.Value;
            }
            isSyncingThresholds = false;

            ApplyThresholds();
        }

        /// <summary>The files the user accepted, in text-file order; filled in when the window is confirmed.</summary>
        public List<string> SelectedPaths { get; private set; } = new List<string>();

        private void OnThresholdChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (isSyncingThresholds || WarningSlider == null || ProblemSlider == null)
            {
                return;
            }

            isSyncingThresholds = true;
            if (ProblemSlider.Value > WarningSlider.Value)
            {
                if (ReferenceEquals(sender, WarningSlider))
                {
                    ProblemSlider.Value = WarningSlider.Value;
                }
                else
                {
                    WarningSlider.Value = ProblemSlider.Value;
                }
            }
            isSyncingThresholds = false;

            ApplyThresholds();
        }

        private void ApplyThresholds()
        {
            double warning = WarningSlider.Value / 100.0;
            double problem = ProblemSlider.Value / 100.0;
            foreach (TrackMatchResult result in matchResults)
            {
                result.SetThresholds(warning, problem);
            }

            WarningValueText.Text = FormatPercent(WarningSlider.Value);
            ProblemValueText.Text = FormatPercent(ProblemSlider.Value);
            UpdateSummary();
        }

        private void UpdateSummary()
        {
            int exact = 0;
            int similar = 0;
            int picked = 0;
            int skipped = 0;
            int notFound = 0;

            foreach (TrackMatchResult result in matchResults)
            {
                if (result.State == TrackMatchState.Skipped)
                {
                    skipped++;
                }
                else if (result.State == TrackMatchState.NotFound)
                {
                    notFound++;
                }
                else if (result.IsPicked)
                {
                    picked++;
                }
                else if (result.Similarity >= ExactMatchFloor)
                {
                    exact++;
                }
                else
                {
                    similar++;
                }
            }

            int included = exact + similar + picked;
            List<string> parts = new List<string>();
            parts.Add(exact + " exact");
            parts.Add(similar + " only similar");
            if (picked > 0)
            {
                parts.Add(picked + " picked by hand");
            }
            if (skipped > 0)
            {
                parts.Add(skipped + " skipped");
            }
            if (notFound > 0)
            {
                parts.Add(notFound + " not found");
            }

            SummaryText.Text = included + " of " + matchResults.Count
                + (matchResults.Count == 1 ? " line goes" : " lines go")
                + " into the playlist: " + string.Join(", ", parts) + ".";

            AcceptButton.Content = "Add " + included + (included == 1 ? " track" : " tracks") + " to the playlist";
            AcceptButton.IsEnabled = included > 0;
        }

        private void OnPickFileForRowClick(object sender, RoutedEventArgs e)
        {
            Button? button = sender as Button;
            PickFileFor(button?.Tag as TrackMatchResult);
            e.Handled = true;
        }

        private void OnPickFileForSelectedClick(object sender, RoutedEventArgs e)
        {
            PickFileFor(MatchList.SelectedItem as TrackMatchResult);
        }

        private void OnSkipSelectedClick(object sender, RoutedEventArgs e)
        {
            TrackMatchResult? result = MatchList.SelectedItem as TrackMatchResult;
            if (result == null)
            {
                return;
            }
            result.Skip();
            UpdateSummary();
        }

        private void OnUnskipSelectedClick(object sender, RoutedEventArgs e)
        {
            TrackMatchResult? result = MatchList.SelectedItem as TrackMatchResult;
            if (result == null)
            {
                return;
            }
            result.Unskip();
            UpdateSummary();
        }

        private void OnMatchListDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (OriginatesInButton(e.OriginalSource))
            {
                return;
            }
            PickFileFor(MatchList.SelectedItem as TrackMatchResult);
        }

        private void PickFileFor(TrackMatchResult? result)
        {
            if (result == null)
            {
                return;
            }

            OpenFileDialog dialog = new OpenFileDialog
            {
                Title = "Line " + result.LineNumber + ": \"" + result.SourceName + "\"",
                Filter = MusicFormats.MusicDialogFilter,
                CheckFileExists = true
            };

            string startFolder = result.FoundFolder;
            if (startFolder.Length == 0 || !Directory.Exists(startFolder))
            {
                startFolder = SafeDirectoryOf(result.FoundPath);
            }
            if (startFolder.Length > 0 && Directory.Exists(startFolder))
            {
                dialog.InitialDirectory = startFolder;
            }

            if (dialog.ShowDialog(this) != true)
            {
                return;
            }

            result.Assign(dialog.FileName, TrackNameMatcher.ScorePath(result.SourceName, dialog.FileName), true);
            UpdateSummary();
        }

        private void OnAcceptClick(object sender, RoutedEventArgs e)
        {
            List<string> selectedPaths = new List<string>();
            foreach (TrackMatchResult result in matchResults)
            {
                if (result.IsIncluded && result.FoundPath.Length > 0)
                {
                    selectedPaths.Add(result.FoundPath);
                }
            }

            if (selectedPaths.Count == 0)
            {
                MessageBox.Show(this, "No line of the text file has a file yet, so there is nothing to add.",
                    "Import playlist from a text file", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            SelectedPaths = selectedPaths;
            DialogResult = true;
        }

        private static bool OriginatesInButton(object? source)
        {
            DependencyObject? current = source as DependencyObject;
            while (current != null)
            {
                if (current is Button)
                {
                    return true;
                }
                current = current is Visual || current is System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(current)
                    : LogicalTreeHelper.GetParent(current);
            }
            return false;
        }

        private static string SafeDirectoryOf(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }
            try
            {
                return Path.GetDirectoryName(path) ?? string.Empty;
            }
            catch (ArgumentException)
            {
                return string.Empty;
            }
        }

        private static double ClampPercent(double percent)
        {
            if (double.IsNaN(percent) || percent < 0.0)
            {
                return 0.0;
            }
            if (percent > 100.0)
            {
                return 100.0;
            }
            return percent;
        }

        private static string FormatPercent(double percent)
        {
            return percent.ToString("0.#", CultureInfo.CurrentCulture) + "%";
        }
    }
}

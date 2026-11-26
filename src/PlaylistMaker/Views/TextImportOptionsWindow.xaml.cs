using System;
using System.Globalization;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace PlaylistMaker.Views
{
    /// <summary>
    /// Asked once before the matching starts: which text file, which folder to search, and from which
    /// similarity on a row counts as a near miss (yellow) or as wrong (red).
    /// </summary>
    public partial class TextImportOptionsWindow : Window
    {
        /// <summary>
        /// Starts true: the sliders can raise ValueChanged while the window is still being built.
        /// </summary>
        private bool isSyncingThresholds = true;

        public TextImportOptionsWindow(
            string textFilePath,
            string searchFolder,
            bool includeSubfolders,
            double warningPercent,
            double problemPercent,
            bool createNewTab)
        {
            InitializeComponent();

            TextFileBox.Text = textFilePath ?? string.Empty;
            FolderBox.Text = searchFolder ?? string.Empty;
            SubfoldersCheck.IsChecked = includeSubfolders;
            NewTabCheck.IsChecked = createNewTab;

            WarningSlider.Value = ClampPercent(warningPercent, 99.0);
            ProblemSlider.Value = ClampPercent(problemPercent, 95.0);
            if (ProblemSlider.Value > WarningSlider.Value)
            {
                ProblemSlider.Value = WarningSlider.Value;
            }
            isSyncingThresholds = false;
            UpdateThresholdTexts();

            HeaderText.Text = "The text file is read line by line, each line is a track name, and the folder you "
                + "pick is searched for the file that fits it best.";
        }

        public string TextFilePath => TextFileBox.Text.Trim();

        public string SearchFolder => FolderBox.Text.Trim();

        public bool IncludeSubfolders => SubfoldersCheck.IsChecked == true;

        public double WarningThreshold => WarningSlider.Value / 100.0;

        public double ProblemThreshold => ProblemSlider.Value / 100.0;

        public bool CreateNewTab => NewTabCheck.IsChecked == true;

        private void OnPickFileClick(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dialog = new OpenFileDialog
            {
                Title = "Pick the text file with one track name per line",
                Filter = "Text files (*.txt)|*.txt|Playlists (*.m3u;*.m3u8)|*.m3u;*.m3u8|All files (*.*)|*.*",
                CheckFileExists = true
            };

            string currentFolder = SafeDirectoryOf(TextFileBox.Text);
            if (currentFolder != null)
            {
                dialog.InitialDirectory = currentFolder;
            }

            if (dialog.ShowDialog(this) == true)
            {
                TextFileBox.Text = dialog.FileName;
                if (FolderBox.Text.Trim().Length == 0)
                {
                    FolderBox.Text = SafeDirectoryOf(dialog.FileName) ?? string.Empty;
                }
            }
        }

        private void OnPickFolderClick(object sender, RoutedEventArgs e)
        {
            OpenFolderDialog dialog = new OpenFolderDialog
            {
                Title = "Pick the folder the tracks are in"
            };

            string currentFolder = FolderBox.Text.Trim();
            if (currentFolder.Length > 0 && Directory.Exists(currentFolder))
            {
                dialog.InitialDirectory = currentFolder;
            }

            if (dialog.ShowDialog(this) == true)
            {
                FolderBox.Text = dialog.FolderName;
            }
        }

        private void OnThresholdChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (isSyncingThresholds || WarningSlider == null || ProblemSlider == null)
            {
                return;
            }

            // the red line can never sit above the yellow one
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

            UpdateThresholdTexts();
        }

        private void UpdateThresholdTexts()
        {
            if (WarningValueText == null || ProblemValueText == null)
            {
                return;
            }
            WarningValueText.Text = FormatPercent(WarningSlider.Value);
            ProblemValueText.Text = FormatPercent(ProblemSlider.Value);
        }

        private void OnMatchClick(object sender, RoutedEventArgs e)
        {
            if (TextFilePath.Length == 0)
            {
                ShowProblem("Pick the text file first.");
                return;
            }
            if (!File.Exists(TextFilePath))
            {
                ShowProblem("The text file \"" + TextFilePath + "\" is not there any more.");
                return;
            }
            if (SearchFolder.Length == 0)
            {
                ShowProblem("Pick the folder the tracks are in.");
                return;
            }
            if (!Directory.Exists(SearchFolder))
            {
                ShowProblem("The folder \"" + SearchFolder + "\" is not there any more.");
                return;
            }
            if (ProblemThreshold > WarningThreshold)
            {
                ShowProblem("The red line has to be below the yellow one.");
                return;
            }

            DialogResult = true;
        }

        private void ShowProblem(string message)
        {
            MessageBox.Show(this, message, "Import playlist from a text file",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private static string? SafeDirectoryOf(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return null;
            }
            try
            {
                return Path.GetDirectoryName(path);
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        private static double ClampPercent(double percent, double fallback)
        {
            double value = double.IsNaN(percent) || double.IsInfinity(percent) ? fallback : percent;
            if (value < 0.0)
            {
                return 0.0;
            }
            if (value > 100.0)
            {
                return 100.0;
            }
            return value;
        }

        private static string FormatPercent(double percent)
        {
            return percent.ToString("0.#", CultureInfo.CurrentCulture) + "%";
        }
    }
}

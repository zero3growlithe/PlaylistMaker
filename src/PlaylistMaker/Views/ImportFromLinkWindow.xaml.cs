using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PlaylistMaker.Services;

namespace PlaylistMaker.Views
{
    /// <summary>
    /// Asks for a playlist link and shows the track names it yields before anything is imported. Only the
    /// names travel over the network - the files are matched locally afterwards, exactly like the text
    /// import does it, because the window hands the names back as a text file.
    /// </summary>
    public partial class ImportFromLinkWindow : Window
    {
        private CancellationTokenSource? pending;
        private PlaylistLinkImportResult? result;

        public ImportFromLinkWindow()
        {
            InitializeComponent();

            HeaderText.Text = "Paste the link of a public or unlisted playlist. The names are downloaded first, "
                + "then passed to the normal text import, so you pick the music folder and the similarity "
                + "thresholds exactly as before.";

            Loaded += (sender, args) => LinkBox.Focus();
            Closed += (sender, args) => pending?.Cancel();
        }

        /// <summary>The track names that were read, empty when nothing was downloaded yet.</summary>
        public IReadOnlyList<string> TrackNames => result != null ? result.TrackNames : (IReadOnlyList<string>)Array.Empty<string>();

        /// <summary>Name of the playlist on the site, used as the tab name.</summary>
        public string PlaylistName => result?.PlaylistName ?? string.Empty;

        public PlaylistLinkProvider Provider => result?.Provider ?? PlaylistLinkProvider.Unknown;

        private async void OnFetchClick(object sender, RoutedEventArgs e)
        {
            await FetchAsync().ConfigureAwait(true);
        }

        private async void OnLinkKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter)
            {
                return;
            }

            e.Handled = true;

            // Enter in the box means "download"; Enter in the dialog (IsDefault) means "continue"
            if (ContinueButton.IsEnabled)
            {
                DialogResult = true;
                return;
            }

            await FetchAsync().ConfigureAwait(true);
        }

        private async Task FetchAsync()
        {
            string link = LinkBox.Text.Trim();
            if (link.Length == 0)
            {
                SetStatus("Paste a playlist link first.", isProblem: true);
                return;
            }

            pending?.Cancel();
            pending?.Dispose();
            pending = new CancellationTokenSource();
            CancellationTokenSource current = pending;

            FetchButton.IsEnabled = false;
            ContinueButton.IsEnabled = false;
            TrackListBox.ItemsSource = null;
            NoteText.Text = string.Empty;
            result = null;

            PlaylistLinkProvider provider = PlaylistLinkImportService.Detect(link);
            SetStatus("Reading " + PlaylistLinkImportService.Describe(provider) + "...", isProblem: false);

            try
            {
                PlaylistLinkImportResult fetched = await PlaylistLinkImportService
                    .FetchAsync(link, current.Token)
                    .ConfigureAwait(true);

                if (current.IsCancellationRequested)
                {
                    return;
                }

                result = fetched;
                TrackListBox.ItemsSource = fetched.TrackNames;
                ContinueButton.IsEnabled = fetched.TrackNames.Count > 0;

                string name = fetched.PlaylistName.Length > 0 ? fetched.PlaylistName : "playlist";
                SetStatus(
                    PlaylistLinkImportService.Describe(fetched.Provider) + " - \"" + name + "\": "
                    + fetched.TrackNames.Count + (fetched.TrackNames.Count == 1 ? " track" : " tracks")
                    + " read. Continue to look the files up.",
                    isProblem: false);

                NoteText.Text = fetched.Note;
            }
            catch (PlaylistLinkImportException exception)
            {
                if (!current.IsCancellationRequested)
                {
                    SetStatus(exception.Message, isProblem: true);
                }
            }
            catch (OperationCanceledException)
            {
                // the window is closing
            }
            finally
            {
                if (!current.IsCancellationRequested)
                {
                    FetchButton.IsEnabled = true;
                }
            }
        }

        private void OnContinueClick(object sender, RoutedEventArgs e)
        {
            if (result == null || result.TrackNames.Count == 0)
            {
                SetStatus("Download the names first.", isProblem: true);
                return;
            }

            DialogResult = true;
        }

        private void SetStatus(string message, bool isProblem)
        {
            StatusText.Text = message;
            if (isProblem)
            {
                StatusText.SetResourceReference(TextBlock.ForegroundProperty, "MissingBrush");
                return;
            }

            StatusText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        }
    }
}

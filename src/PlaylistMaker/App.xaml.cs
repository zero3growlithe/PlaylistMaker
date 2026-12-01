using System.Windows;
using PlaylistMaker.Services;

namespace PlaylistMaker
{
    public partial class App : Application
    {
        /// <summary>Held for the whole process lifetime: dropping it would let a second copy start.</summary>
        private SingleInstanceGuard? singleInstance;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // Do this before any window exists: a second copy focuses the running window and disappears.
            singleInstance = new SingleInstanceGuard(@"Local\PlaylistMaker.SingleInstance");
            if (!singleInstance.IsFirstInstance)
            {
                SingleInstanceGuard.ActivateRunningInstance("PlaylistMaker");
                Shutdown();
                return;
            }

            DispatcherUnhandledException += (sender, args) =>
            {
                MessageBox.Show(
                    "Unexpected error:\n\n" + args.Exception.Message,
                    "Playlist Maker",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                args.Handled = true;
            };

            // Before the main window is built, so the first paint is already in the right theme instead of
            // flashing light and then turning dark.
            ThemeManager.Apply(ThemeManager.LoadSavedTheme());

            // No StartupUri in App.xaml: the window is created here, after the single instance check.
            PlaylistMaker.MainWindow window = new PlaylistMaker.MainWindow();
            MainWindow = window;
            window.Show();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            singleInstance?.Dispose();
            singleInstance = null;
            base.OnExit(e);
        }
    }
}

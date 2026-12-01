using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace PlaylistMaker.Services
{
    /// <summary>
    /// Keeps the app to one copy per user session. The first process takes a named mutex; every later one
    /// finds the window that is already open, brings it to the front and shuts itself down, so a double
    /// click on the shortcut never leaves two windows fighting over the same playlist files.
    /// </summary>
    public sealed class SingleInstanceGuard : IDisposable
    {
        private const int ShowRestore = 9;

        private Mutex? mutex;

        public SingleInstanceGuard(string mutexName)
        {
            // Never own the mutex: ownership is not needed, only its existence, and a second instance must
            // not block in the constructor waiting for the first one to release it.
            mutex = new Mutex(initiallyOwned: false, mutexName, out bool createdNew);
            IsFirstInstance = createdNew;
        }

        /// <summary>True for the copy that is allowed to open a window.</summary>
        public bool IsFirstInstance { get; }

        /// <summary>
        /// Restores and focuses the main window of the copy that is already running. Called from a process
        /// that is about to exit, so it may wait a moment for the window handle to appear.
        /// </summary>
        public static void ActivateRunningInstance(string processName)
        {
            Process currentProcess = Process.GetCurrentProcess();
            foreach (Process candidate in Process.GetProcessesByName(processName))
            {
                try
                {
                    if (candidate.Id == currentProcess.Id)
                    {
                        continue;
                    }

                    IntPtr handle = WaitForMainWindow(candidate);
                    if (handle == IntPtr.Zero)
                    {
                        continue;
                    }

                    if (IsIconic(handle))
                    {
                        ShowWindow(handle, ShowRestore);
                    }

                    SetForegroundWindow(handle);
                    return;
                }
                catch (InvalidOperationException)
                {
                    // the other process exited while it was being inspected - nothing to activate
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    // a process we are not allowed to poke at - try the next one
                }
                finally
                {
                    candidate.Dispose();
                }
            }
        }

        private static IntPtr WaitForMainWindow(Process process)
        {
            // A copy that is still starting up has no window handle yet, and one that is closing loses it.
            for (int attempt = 0; attempt < 30; attempt++)
            {
                process.Refresh();
                IntPtr handle = process.MainWindowHandle;
                if (handle != IntPtr.Zero)
                {
                    return handle;
                }

                Thread.Sleep(100);
            }

            return IntPtr.Zero;
        }

        public void Dispose()
        {
            mutex?.Dispose();
            mutex = null;
        }

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr windowHandle);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr windowHandle, int command);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr windowHandle);
    }
}

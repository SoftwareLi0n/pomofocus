using FocusPomodoro.Core.Services;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;

namespace FocusPomodoro;

public partial class App : Application
{
    private Mutex? _instanceMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FocusPomodoro");
        Directory.CreateDirectory(logDir);
        var startupLog = Path.Combine(logDir, "startup.log");
        File.AppendAllText(startupLog, $"[{DateTime.Now:HH:mm:ss}] OnStartup args: {string.Join(" ", e.Args)}\n");

        AppDomain.CurrentDomain.UnhandledException += (s, ev) =>
        {
            File.WriteAllText(Path.Combine(logDir, "crash.log"), ev.ExceptionObject.ToString());
        };
        DispatcherUnhandledException += (s, ev) =>
        {
            File.WriteAllText(Path.Combine(logDir, "crash.log"), ev.Exception.ToString());
        };

        Application.Current.SessionEnding += App_SessionEnding;

        if (e.Args.Length >= 2 && e.Args[0] == "--watchdog")
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            if (int.TryParse(e.Args[1], out int targetPid))
            {
                Task.Run(() => RunWatchdog(targetPid));
            }
            else
            {
                Shutdown();
            }
            return;
        }

        // Single instance check for the main app
#if DEBUG
        const string mutexName = "FocusPomodoro_Soldado_SingleInstance_Debug";
#else
        const string mutexName = "FocusPomodoro_Soldado_SingleInstance";
#endif
        _instanceMutex = new Mutex(true, mutexName, out bool createdNew);
        File.AppendAllText(startupLog, $"[{DateTime.Now:HH:mm:ss}] Mutex createdNew: {createdNew}\n");
        if (!createdNew)
        {
            File.AppendAllText(startupLog, $"[{DateTime.Now:HH:mm:ss}] Shutdown because mutex was not createdNew\n");
            Shutdown();
            return;
        }

        try
        {
            File.AppendAllText(startupLog, $"[{DateTime.Now:HH:mm:ss}] Creating MainWindow...\n");
            var mainWindow = new MainWindow();
            File.AppendAllText(startupLog, $"[{DateTime.Now:HH:mm:ss}] Showing MainWindow...\n");
            mainWindow.Show();
            File.AppendAllText(startupLog, $"[{DateTime.Now:HH:mm:ss}] MainWindow Shown!\n");
        }
        catch (Exception ex)
        {
            File.AppendAllText(startupLog, $"[{DateTime.Now:HH:mm:ss}] Catch startup error: {ex}\n");
            MessageBox.Show($"Error during startup: {ex.Message}\n\nStacktrace:\n{ex.StackTrace}", "Startup Error", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
        }
    }

    private void App_SessionEnding(object sender, SessionEndingCancelEventArgs e)
    {
        var stateService = new ServicioEstadoDrastico();
        var state = stateService.Load();
        
        if (state != null && state.LastUpdated > DateTime.Now.AddHours(-12))
        {
            e.Cancel = true;
        }
    }

    private void RunWatchdog(int targetPid)
    {
        bool createdNew;
        using var mutex = new Mutex(true, "SoldadoInternalWatchdog_" + targetPid, out createdNew);
        if (!createdNew)
        {
            Dispatcher.Invoke(() => Shutdown());
            return;
        }

        try
        {
            using var process = Process.GetProcessById(targetPid);
            process.WaitForExit();
        }
        catch (ArgumentException) { }

        var stateService = new ServicioEstadoDrastico();
        var state = stateService.Load();
        if (state != null)
        {
            var elapsed = (int)(DateTime.Now - state.LastUpdated).TotalSeconds;
            state.RemainingSeconds = Math.Max(0, state.RemainingSeconds - elapsed);
            stateService.Save(state);

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/c start \"\" \"{Environment.ProcessPath!}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
            }
            catch { }
        }

        Dispatcher.Invoke(() => Shutdown());
    }
}


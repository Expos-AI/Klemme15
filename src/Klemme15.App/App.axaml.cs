// Klemme15: open-source BMW diagnostics
// Copyright (C) 2026 Kindric Castro
//
// This program is free software: you can redistribute it and/or modify it under the terms of the GNU General
// Public License as published by the Free Software Foundation, either version 3 of the License, or (at your
// option) any later version. This program is distributed in the hope that it will be useful, but WITHOUT ANY
// WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
// General Public License for more details. You should have received a copy of the GNU General Public License
// along with this program. If not, see <https://www.gnu.org/licenses/>.
//
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Klemme15.App.Services;
using Klemme15.App.ViewModels;
using Klemme15.App.Views;
using Klemme15.Data;

namespace Klemme15.App;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        AccessibleNames.Install();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var settings = AppSettings.Load();
            Use(settings.Language);
            var splash = TryShowSplash();
            if (splash is null)
            {
                OpenMainWindow(desktop, settings, database: null);
            }
            else
            {
                // Closing the splash must not end the app; the main window takes over once it is up.
                desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                Dispatcher.UIThread.Post(async () => await StartWithSplashAsync(desktop, splash, settings));
            }
        }
        base.OnFrameworkInitializationCompleted();
    }

    // The splash is decoration: if it cannot be shown, the app starts exactly as it always did.
    private static SplashWindow? TryShowSplash()
    {
        try
        {
            var splash = new SplashWindow();
            splash.Show();
            return splash;
        }
        catch (Exception e)
        {
            Trace.TraceError($"Splash screen unavailable, starting without it: {e}");
            return null;
        }
    }

    private static async Task StartWithSplashAsync(IClassicDesktopStyleApplicationLifetime desktop, SplashWindow splash, AppSettings settings)
    {
        VehicleDatabase? database = null;
        var opened = false;
        try
        {
            await splash.RunAsync(async progress =>
            {
                // Each step is real work the app would otherwise do after opening; doing it here means the
                // Garage opens ready. A step that fails is left for the Garage to retry, as before.
                progress.Report((Tr.Get("main.splash.database"), 0.05));
                database = await Task.Run(() => VehicleDatabase.Load());

                SgbdFolder? found = null;
                var searched = false;
                var folder = settings.EcuFolder ?? settings.EdiabasPath;
                if (folder is null || EdiabasLocator.CountPrg(folder) == 0)
                {
                    progress.Report((Tr.Get("main.splash.bmwFiles"), 0.30));
                    try { found = await Task.Run(EdiabasLocator.Find); searched = true; }
                    catch (Exception e) { Trace.TraceError($"BMW file search failed: {e}"); }
                }

                progress.Report((Tr.Get("main.splash.faultTexts"), 0.55));
                OfficialStatus? official = null;
                try { official = await Task.Run(() => OfficialSetup.Apply(database, folder ?? found?.Path, autoDetect: !searched)); }
                catch (Exception e) { Trace.TraceError($"Fault text setup failed: {e}"); }

                progress.Report((Tr.Get("main.splash.ports"), 0.75));
                IReadOnlyList<Klemme15.Serial.PortInfo>? ports = null;
                try { ports = await Task.Run(Klemme15.Serial.PortDiscovery.List); }
                catch (Exception e) { Trace.TraceError($"Port listing failed: {e}"); }

                progress.Report((Tr.Get("main.splash.interface"), 0.90));
                await Task.Delay(40); // let the status line paint before the UI thread gets busy
                OpenMainWindow(desktop, settings, database, show: false,
                    new StartupInfo { Official = official, EdiabasSearched = searched, Ediabas = found, Ports = ports });
                opened = true;
            });
            desktop.MainWindow!.Show();
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
            splash.Close();
        }
        catch (Exception e)
        {
            // Never leave the user stuck on a splash: fall back to the plain start.
            Trace.TraceError($"Splash start failed, opening the main window directly: {e}");
            try { splash.Close(); } catch (Exception) { /* already closed */ }
            if (!opened) OpenMainWindow(desktop, settings, database);
            else desktop.MainWindow?.Show();
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
        }
    }

    private static MainViewModel? _shown;

    /// <summary>Unexpected errors go to the banner of the window that's open. Hooked up once, however often the window is built.</summary>
    private static void ReportErrorsTo(MainViewModel main)
    {
        if (_shown is null) Dispatcher.UIThread.UnhandledException += (_, e) => { e.Handled = true; _shown?.ShowProblem(e.Exception); };
        _shown = main;
    }

    /// <summary>
    /// Changes the language without a restart: the database is loaded again in the new language and a new window takes
    /// the old one's place, at the same size and position. False when nothing changed (see ConfirmLanguageSwitchAsync).
    /// </summary>
    internal static async Task<bool> SwitchLanguageAsync(IClassicDesktopStyleApplicationLifetime desktop, Window old, MainViewModel main, AppSettings settings)
    {
        if (!await main.ConfirmLanguageSwitchAsync()) return false;
        var before = Tr.Language;
        old.IsEnabled = false;
        try
        {
            main.Garage.RememberCar();
            await main.Session.DisconnectAsync();
            Use(settings.Language);
            var folder = settings.EcuFolder ?? settings.EdiabasPath;
            var (database, official, ports) = await Task.Run(() =>
            {
                var db = VehicleDatabase.Load();
                OfficialStatus? status = null;
                try { status = OfficialSetup.Apply(db, folder, autoDetect: true); }
                catch (Exception e) { Trace.TraceError($"Fault text setup failed: {e}"); }
                IReadOnlyList<Klemme15.Serial.PortInfo>? found = null;
                try { found = Klemme15.Serial.PortDiscovery.List(); }
                catch (Exception e) { Trace.TraceError($"Port listing failed: {e}"); }
                return (db, status, found);
            });
            OpenMainWindow(desktop, settings, database, show: false, new StartupInfo { Official = official, Ports = ports }, openFile: false);
        }
        catch (Exception)
        {
            // The old window is still there and still works, so it goes on in its own language.
            Use(before);
            AsyncCommand.DefaultError = main.ShowProblem;
            ReportErrorsTo(main);
            old.IsEnabled = true;
            throw;
        }
        var window = desktop.MainWindow!;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Position = old.Position;
        if (old.WindowState == WindowState.Normal) (window.Width, window.Height) = (old.ClientSize.Width, old.ClientSize.Height);
        else window.WindowState = old.WindowState;
        window.Show();
        old.Close();
        return true;
    }

    private static void Use(string? language)
    {
        Tr.Use(language);
        Klemme15.Data.DbText.Use(Tr.Language);
    }

    internal static void OpenMainWindow(IClassicDesktopStyleApplicationLifetime desktop, AppSettings settings, VehicleDatabase? database, bool show = true, StartupInfo? startup = null, bool openFile = true)
    {
        var window = new MainWindow();
        var main = new MainViewModel(new DialogService(window), settings, database, startup);
        // No error may close the app: commands and the UI thread report to a banner instead.
        AsyncCommand.DefaultError = main.ShowProblem;
        ReportErrorsTo(main);
        // Klemme15 closed because of an error last time: say where the details are, once.
        if (Klemme15.Core.CrashReport.Unseen(Klemme15.Core.CrashReport.DefaultFolder) is { } crash)
        {
            Klemme15.Core.CrashReport.MarkSeen(crash);
            main.ShowNotice(Tr.F("main.crashed", crash));
        }
        main.ApplyTheme();
        main.ShowNotices = () => new NoticesWindow().ShowDialog(window);
        main.CloseForUpdate = window.Close;
        main.Garage.SwitchLanguage = () => SwitchLanguageAsync(desktop, window, main, settings);
        window.DataContext = main;
        // A job still changing or driving something on the car is never cut off without asking.
        var closeConfirmed = false;
        var askingToClose = false;
        window.Closing += async (_, e) =>
        {
            if (!closeConfirmed && main.Session.JobRunning)
            {
                e.Cancel = true;
                if (askingToClose) return;
                askingToClose = true;
                try { closeConfirmed = await main.ConfirmCloseAsync(); }
                finally { askingToClose = false; }
                if (closeConfirmed) window.Close();
                return;
            }
            main.Shutdown();
        };
        desktop.MainWindow = window;
        // The first time (and after the notice changes): the short safety and legal notice, confirmed once.
        window.Opened += async (_, _) =>
        {
            if (settings.AcceptedNotice >= NoticeText.Version) return;
            if (await new WelcomeNoticeWindow().ShowDialog<bool>(window))
            {
                settings.AcceptedNotice = NoticeText.Version;
                settings.Save();
                main.NoticeAccepted();   // the one-time "check for updates on start?" question can show now
            }
            else desktop.Shutdown();
        };
        if (show) window.Show();
        // Started with a .k15 file (double-clicked, or "Open with Klemme15"): open it straight away. Only at the start,
        // not when the window is built again for another language.
        if (!openFile) return;
        if (desktop.Args?.Contains(SelfUpdate.DoneArg) == true) main.ShowUpdateResult(installed: true);
        if (desktop.Args?.Contains(SelfUpdate.FailedArg) == true) main.ShowUpdateResult(installed: false);
        _ = Task.Run(() => SelfUpdate.CleanUpAsync(Environment.ProcessPath));
        if (desktop.Args?.FirstOrDefault(a => a.EndsWith(Klemme15.Core.SnapshotFile.Extension, StringComparison.OrdinalIgnoreCase) && File.Exists(a)) is { } path)
            Dispatcher.UIThread.Post(async () =>
            {
                try { await main.Garage.OpenSnapshotAsync(await File.ReadAllBytesAsync(path)); }
                catch (IOException e) { main.Garage.Error = Tr.F("main.couldntOpen", Path.GetFileName(path), e.Message); }
            });
    }
}

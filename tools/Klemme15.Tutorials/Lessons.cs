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
using System.Globalization;
using System.Text;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Klemme15.App.Services;
using Klemme15.App.ViewModels;
using Klemme15.App.Views;
using Klemme15.Core;

namespace Klemme15.Tutorials;

/// <summary>Every lesson, in the order the page shows them. A lesson says a step, then does it.</summary>
public sealed class Lessons(MainWindow window, Func<Stage> stage)
{
    private MainViewModel vm = null!;
    private AppSettings settings = null!;
    private StageDialogs dialogs = null!;
    private readonly List<Process> _started = [];
    private Stage S => stage();

    /// <summary>A newly opened app for each lesson, so none depends on what another one did.</summary>
    public MainViewModel Fresh()
    {
        dialogs = new StageDialogs(stage);
        settings = new AppSettings { Theme = "Dark", Units = "Metric" };
        vm = new MainViewModel(dialogs, settings, null, new StartupInfo { EdiabasSearched = true, Ports = [new("COM3", "USB Serial Port (FTDI)", true)] });
        vm.ApplyTheme();
        return vm;
    }

    public void Finish()
    {
        foreach (var p in _started) { try { p.Kill(true); } catch (InvalidOperationException) { } p.Dispose(); }
        _started.Clear();
        vm.Live.Stop();
        if (vm.Session.IsConnected)
        {
            var closing = vm.Session.DisconnectAsync();
            S.Quietly(() => closing.IsCompleted, "the demo car disconnecting", 15000);
        }
    }

    private const string Start = "Getting started", Wrong = "Finding out what's wrong", Test = "Testing before you buy parts", Live = "Readings and live data", Log = "Looking at a recording",
        Sometimes = "Problems that come and go", Work = "Service functions", Code = "Coding comfort options", Share = "Sharing and getting help", Cable = "Used cars and special cases", Command = "Command line and phone dashboard";

    public List<Lesson> All() =>
    [
        new("install-windows", Start, "Install on Windows", "Download, unzip and open Klemme15 for the first time.", InstallWindows, "Drawings, not screenshots"),
        new("install-mac", Start, "Install on a Mac", "Move it to Applications and get past the first warning.", InstallMac, "Drawings, not screenshots"),
        new("install-linux", Start, "Install on Linux", "Unzip, make it executable and allow the cable's port.", InstallLinux, "Drawings, not screenshots"),
        new("demo-car", Start, "Try it without a car", "The demo cars let you press everything safely.", DemoCar),
        new("pick-your-car", Start, "Pick your car", "Search by year and model, or go by the chassis code.", PickYourCar),
        new("cable", Start, "Set up the cable", "Which way the switch goes, and where the plug is.", TheCable, "Drawing, not to scale"),
        new("connect", Start, "Connect to your car", "Choose the port, check the cable and connect.", Connect, "A demo car stands in for the real one"),
        new("cant-connect", Start, "When it won't connect", "The checks to go through, in order.", CantConnect, "A made-up connection problem"),
        new("settings", Start, "Units, language and theme", "Make it easy to read, also in the sun.", Settings),
        new("fault-database", Start, "Get BMW's own fault texts", "A free, optional download.", FaultDatabase, "Nothing is downloaded in this video"),
        new("bmw-files", Start, "Use your own BMW files", "EDIABAS mode, for owners who have ISTA or INPA.", BmwFiles, "Nothing is connected in this video"),
        new("update", Start, "Update Klemme15", "Check for a newer version and install it.", Update, "The newer version is made up"),

        new("quick-test", Wrong, "Run a quick test", "Ask every module in the car for its faults.", QuickTest),
        new("car-map", Wrong, "Find a module on the drawing", "What the dots mean, and what each module said.", CarMap),
        new("faults", Wrong, "Read your faults", "What to fix now, and what can wait.", Faults),
        new("troubleshoot", Wrong, "Follow a fault's steps", "From the code to the checks, one at a time.", Troubleshoot),
        new("check-a-part", Wrong, "Check a part with a multimeter", "Test the connector, ground or coil before you buy one.", CheckAPart),
        new("clear-faults", Wrong, "Clear faults", "One module or all of them, and what comes straight back.", ClearFaults),
        new("dash-messages", Wrong, "Understand a dash message", "Why the warning triangle is lit.", DashMessages),
        new("car-story", Wrong, "See the car's story", "Old warnings, with the mileage they came up at.", CarStory),
        new("your-cars", Wrong, "Your cars and their history", "What changes from one quick test to the next.", YourCars),
        new("other-modules", Wrong, "Find other modules", "Look for modules Klemme15 doesn't list.", OtherModules),
        new("save-report", Wrong, "Save a report", "A page to print or keep, or text for a forum.", SaveReport),

        new("symptom", Test, "Start from a symptom", "No code? Start with what the car does.", Symptom),
        new("guided-test", Test, "Run a guided test", "It says what to do and ends with a verdict.", GuidedTest),
        new("no-start", Test, "When it won't start", "Watch the battery and engine while you crank.", NoStart),
        new("chain", Test, "Follow a diagnostic chain", "A test that asks you questions on the way.", Chain),
        new("water-pump", Test, "Test the electric water pump", "Run the pump at different speeds and watch it.", WaterPump),
        new("guides", Test, "Read the how-to guides", "Where the modules are, fuses, wiring and more.", Guides),

        new("readings", Live, "Read a module's values", "Read them once, keep watching, or search.", Readings),
        new("live-data", Live, "Watch live data", "Engine values as they change.", LiveData),
        new("live-on-car", Live, "Live values on the drawing", "The important ones, right on the car.", LiveOnCar),
        new("add-value", Live, "Add any value", "Knock, VANOS, oil temperature and the rest.", AddValue),
        new("record-live", Live, "Record a drive", "Record, save and open it for a closer look.", RecordLive),
        new("presets", Live, "Save a set of values", "Tick once, load it next time.", Presets),
        new("formulas", Live, "Work out your own value", "Boost, air-fuel ratio or anything you can write.", Formulas),
        new("wideband", Live, "Log a wideband", "An AEM or Spartan controller on the same timeline.", Wideband, "No wideband is connected in this video"),
        new("record-map", Live, "Record your engine computer", "Help Klemme15 learn more values.", RecordMap),

        new("open-recording", Log, "Play back a recording", "Go through a drive after it happened.", OpenRecording, "Made-up drive"),
        new("compare-drives", Log, "Compare two drives", "Before and after a repair, on one graph.", CompareDrives, "Made-up drives"),
        new("healthy-baseline", Log, "Compare with a healthy engine", "See where your engine leaves the normal range.", HealthyBaseline, "Made-up drive"),
        new("scatter-map", Log, "Scatter plot and map", "See one value against another.", ScatterMap, "Made-up drive"),
        new("make-baseline", Log, "Share a healthy baseline", "Turn a good drive into something others can use.", MakeBaseline, "Made-up drive"),

        new("ghost-hunter", Sometimes, "Catch a problem that comes and goes", "Tick what you're chasing and drive.", GhostHunter),
        new("own-rule", Sometimes, "Make your own rule", "Say exactly what to watch for.", OwnRule),
        new("open-capture", Sometimes, "Open what it caught", "The time before and after it happened.", OpenCapture),
        new("battery-drain", Sometimes, "Find a battery drain", "Clues, days until it won't start, and the hunt.", BatteryDrain),

        new("service-due", Work, "See what's due for service", "How much of each interval is left.", ServiceDue),
        new("service-find", Work, "Find a service function", "Search 78 functions and read what one does.", ServiceFind),
        new("service-run", Work, "Run a service function", "Check, confirm, run and follow up.", ServiceRun),

        new("coding-backup", Code, "Back up a module's coding", "Do this before any coding tool touches the car.", CodingBackup),
        new("coding-restore", Code, "Compare and restore coding", "See what changed and put it back.", CodingRestore),
        new("quick-codes", Code, "Set up quick codes", "What a module needs before one-click options work.", QuickCodes),
        new("teach-coding", Code, "Teach it an option", "Klemme15 watches what another tool changes.", TeachCoding),
        new("coding-maps", Code, "Community coding maps", "Use a map someone shared for your exact module.", CodingMaps, "Nothing is downloaded in this video"),
        new("retrofit", Code, "Check a retrofit", "What a swapped or added part needs.", Retrofit),

        new("share-snapshot", Share, "Share your car as one file", "Everything a helper needs, without the VIN.", ShareSnapshot),
        new("open-snapshot", Share, "Open someone's snapshot", "Look around their car, read-only.", OpenSnapshot),
        new("compare-snapshots", Share, "Compare two snapshots", "What a repair changed.", CompareSnapshots),
        new("session-recording", Share, "Record and replay a session", "Go through the car again without the car.", SessionRecording),
        new("traffic-log", Share, "Save the log for a bug report", "What was sent and what came back.", TrafficLogLesson),

        new("buying-check", Cable, "Check a used car", "Does the mileage add up?", BuyingCheck),
        new("expert", Cable, "Run a BMW job yourself", "The Expert page, for people who know the job names.", Expert, "Greyed out here: it needs your own BMW files"),
        new("cut-off", Cable, "If a job is cut off", "What to do when the cable or laptop stops.", CutOff, "Made-up situation"),

        new("command-line", Command, "First steps on the command line", "The same tests without the window.", CommandLine, "Real output, demo car"),
        new("command-line-files", Command, "Snapshots and recordings by command", "Save, open and compare files.", CommandLineFiles, "Real output, demo car"),
        new("phone-dashboard", Command, "See the car on your phone", "Run Klemme15 without a window and open the dashboard.", PhoneDashboard, "Real dashboard, demo car"),
    ];

    // ------------------------------------------------------------ ways to get somewhere

    private void Demo(string model = "E9x-325i", bool scan = true)
    {
        vm.Garage.SelectModel(model);
        vm.Garage.OpenDemoCommand.Execute(null);
        S.Quietly(() => vm.Session.IsConnected && vm.CurrentPage == vm.Vehicle, "the demo car opening");
        if (!scan) return;
        vm.Vehicle.RunCommand.Execute(null);
        S.Quietly(() => vm.Vehicle.IsScanning, "the quick test starting");
        S.Quietly(() => !vm.Vehicle.IsScanning && vm.Vehicle.HasScan && vm.Session.BusyWith is null, "the quick test finishing");
        S.Idle(300);
    }

    /// <summary>Opens a page before the video starts.</summary>
    private void On(PageViewModel page) { vm.CurrentPage = page; S.Idle(400); }

    /// <summary>Opens a page by clicking it in the sidebar.</summary>
    private void Go(PageViewModel page)
    {
        if (!S.Started) S.Step($"Open {page.Title} in the sidebar.");
        S.LookAll();
        S.Pick(page);
        S.Until(() => vm.CurrentPage == page, "the page opening");
        S.Run(500);
    }

    private static byte[] Bytes(string s) => Encoding.UTF8.GetBytes(s);

    private static string Drive(int seed = 3, double trim = 0, double temp = 0)
    {
        var rng = new Random(seed);
        var csv = new StringBuilder("time,\"Engine speed (rpm)\",\"Coolant temperature (°C)\",\"Short-term fuel trim bank 1 (%)\",\"Engine load (%)\"\n");
        for (var i = 0; i < 240; i++)
        {
            var t = i * 0.25;
            var rpm = 800 + 2600 * Math.Max(0, Math.Sin(t / 9.0)) + rng.Next(-40, 40);
            csv.AppendLine(FormattableString.Invariant($"{t:0.00},{rpm:0},{82 + temp + t * 0.15:0.0},{trim + Math.Sin(t / 2.5) * 2 + rng.NextDouble() - 0.5:0.0},{18 + rpm / 90.0:0}"));
        }
        return csv.ToString();
    }

    private static string LeanDrive(double atIdle = 13)
    {
        var rng = new Random(15);
        var csv = new StringBuilder("time,\"Engine speed (rpm)\",\"Coolant temperature (°C)\",\"Short-term fuel trim bank 1 (%)\",\"Long-term fuel trim bank 1 (%)\",\"Engine load (%)\"\n");
        for (var i = 0; i < 400; i++)
        {
            var rpm = i < 120 ? 760 + rng.Next(-20, 20) : 900 + (i - 120) * 14 + rng.Next(-60, 60);
            var lean = Math.Max(0, atIdle - (rpm - 760) / 120.0);
            csv.AppendLine(FormattableString.Invariant($"{i * 0.25:0.00},{rpm},91,{lean * 0.3 + rng.NextDouble() * 3 - 1.5:0.0},{lean * 0.7 + 1:0.0},{18 + rpm / 220.0:0}"));
        }
        return csv.ToString();
    }

    private Slides.Terminal Terminal()
    {
        var t = new Slides.Terminal();
        S.Slide(t);
        return t;
    }

    // ------------------------------------------------------------ getting started

    private void InstallWindows()
    {
        S.Slide(Slides.Window("Klemme15 releases on GitHub", "github.com/Expos-AI/Klemme15/releases\n\nKlemme15-v…-win-x64.zip", "Klemme15-v…-win-x64.zip"));
        S.Step("Open the releases page and download the file that ends in win-x64.zip.");
        S.Press("Klemme15-v…-win-x64.zip");
        S.Slide(Slides.Window("Downloads", "Right-click the zip, choose Extract All, and pick a folder you'll find again.\n\nThere's no installer.", "Extract"));
        S.Step("Unzip it: right-click the file and choose Extract All.");
        S.Press("Extract");
        S.Slide(Slides.Window("Klemme15", "Klemme15.exe\ncli", "Klemme15.exe"));
        S.Step("Open the folder and double-click Klemme15.");
        S.Press("Klemme15.exe");
        S.Slide(Slides.Window("Windows protected your PC", "Klemme15 isn't signed with a paid Microsoft certificate yet, so Windows asks once.", "More info", "Don't run"));
        S.Step("If a blue box says Windows protected your PC, click More info.");
        S.Press("More info");
        S.Slide(Slides.Window("Windows protected your PC", "App: Klemme15.exe\nPublisher: Unknown publisher", "Run anyway", "Don't run"));
        S.Step("Then click Run anyway. Windows asks this only once per download.");
        S.Press("Run anyway");
        S.Slide(null);
        S.Step("Klemme15 opens in the Garage. No cable yet? Press Open demo car and look around.");
        S.Hover(S.Find<Button>(b => ReferenceEquals(b.Command, vm.Garage.OpenDemoCommand))!);
    }

    private void InstallMac()
    {
        S.Slide(Slides.Window("Klemme15 releases on GitHub", "Apple chip (M1 or later): the file that ends in osx-arm64.zip\n\nIntel chip: the file that ends in osx-x64.zip", "osx-arm64.zip", "osx-x64.zip"));
        S.Step("Download the file for your Mac: osx-arm64 for an Apple chip, osx-x64 for Intel.");
        S.Press("osx-arm64.zip");
        S.Slide(Slides.Window("Finder", "Open the zip, then drag Klemme15.app into the Applications folder.", "Klemme15.app"));
        S.Step("Unzip it, drag Klemme15 to Applications and double-click it.");
        S.Press("Klemme15.app");
        S.Slide(Slides.Window("macOS can't check this app", "Klemme15 isn't signed with a paid Apple certificate yet, so macOS asks once.", "Done"));
        S.Step("macOS says it can't check the app. Click Done.");
        S.Press("Done");
        S.Slide(Slides.Window("System Settings, Privacy & Security", "Scroll down to Klemme15.", "Open Anyway"));
        S.Step("Open System Settings, then Privacy & Security. Scroll down and click Open Anyway next to Klemme15.");
        S.Press("Open Anyway");
        S.Slide(null);
        S.Step("Klemme15 opens in the Garage. On macOS 14 or older you can also right-click the app and choose Open.");
    }

    private void InstallLinux()
    {
        var t = Terminal();
        S.Step("Download the file that ends in linux-x64.zip and unzip it.");
        t.Type(S, "unzip Klemme15-v*-linux-x64.zip");
        S.Step("If it doesn't start, make it executable. Do that inside the unzipped folder.");
        t.Type(S, "chmod +x Klemme15");
        t.Type(S, "./Klemme15");
        S.Step("If Klemme15 says Linux won't let it open the port, add yourself to the serial port group.");
        t.Type(S, "sudo usermod -aG dialout $USER");
        S.Step("That's the group on Ubuntu, Debian and Fedora. On Arch it's called uucp.");
        S.Step("Log out and back in, then connect.");
    }

    private void DemoCar()
    {
        vm.Garage.SelectModel("E46-330i");
        S.Idle(200);
        S.Step("In the Garage, pick any model.");
        S.Hover(S.Find<ListBoxItem>(i => i.DataContext is VehicleModel { Id: "E46-330i" })!);
        S.Step("Press Open demo car. Nothing is sent to a real car.");
        S.Press("Open demo car");
        S.Until(() => vm.CurrentPage == vm.Vehicle, "the demo car");
        S.Step("Press Run quick test, as you would with your own car.");
        S.Press("Run quick test");
        S.Speed = 2;
        S.Until(() => !vm.Vehicle.IsScanning && vm.Vehicle.HasScan, "the result");
        S.Speed = 1;
        S.Step("The demo car has faults to find. Look at every page and press what you like.");
        Go(vm.Faults);
        S.Step("To stop, go back to the Garage and press Disconnect.");
        Go(vm.Garage);
        S.Click(S.Find<Button>(b => ReferenceEquals(b.Command, vm.Garage.DisconnectCommand))!);
        S.Until(() => !vm.Session.IsConnected, "the demo car closing");
    }

    private void PickYourCar()
    {
        S.Step("Type the year and model in the search box.");
        S.Type("Find your car*", "2011 328i");
        S.Until(() => vm.Garage.SearchResults.Count > 0, "a search result");
        S.Step("Click the one that matches your car.");
        S.Pick(vm.Garage.SearchResults[0]);
        S.LookAll();
        S.Step("Know the chassis code? Click its family instead. It's on the sticker in the door jamb.");
        S.Pick(vm.Garage.Families.First(f => f.Family.Id == "E46"));
        S.Step("Then pick the model.");
        S.Pick(vm.Garage.Models.First(m => m.Id == "E46-325i"));
        S.Step("The page shows the engine, the drive and the model years, so you can check it's the right one.");
    }

    private void TheCable()
    {
        var c = new Slides.Cable();
        S.Slide(c);
        c.Say("K+DCAN USB cable, with a switch and an FTDI chip");
        S.Step("You need a K+DCAN USB cable with a switch and an FTDI chip.");
        S.Step("For an E46, E39, E53, E38, E36, Z4 E85 or E86, or an X3 E83 up to 2006, set the switch to K-line.");
        c.Say("E46, E39, E53, E38, E36, Z4 E85/E86, X3 E83 (to 2006)");
        c.Switch(S, kline: true);
        S.Step("K-line connects pins 7 and 8. Without that only the engine and gearbox answer.");
        S.Step("For the E90 family and newer, set it to D-CAN.");
        c.Say("E90 family and newer");
        c.Switch(S, kline: false);
        S.Step("A 2006 or early 2007 car can need the other position. If nothing answers, try it once.");
        S.Step("Plug the cable into the port under the dashboard.");
        c.Say("Into the port under the dashboard");
        c.Light(plug: true);
        S.Step("Then into the laptop, straight into a USB port rather than through a hub.");
        c.Say("Straight into the laptop");
        c.Light(laptop: true, wire: true, plug: true);
        S.Step("Turn the key to position 2, engine off. With a start button, press it without the brake. The dash lights should be on.");
        c.Say("Ignition on, engine off");
        S.Step("To move the switch later, unplug the cable first, then plug it back in.");
        c.Say("Unplug before you move the switch");
    }

    private void ShowCableFindings()
    {
        vm.Garage.CableFindings.Clear();
        foreach (var f in CableCheck.Assess(new CableFacts { Port = "COM3", Os = HostOs.Windows, VendorId = "0403", ProductId = "6001", Serial = "AB0CDEF1", LatencyMs = 16, PortFree = true }))
            vm.Garage.CableFindings.Add(new CableFindingViewModel(f));
    }

    private void Connect()
    {
        vm.Garage.SelectModel("E9x-325i");
        S.Idle(200);
        S.Step("Cable in, ignition on, and your car picked in the Garage.");
        S.Step("Press Connect to my car.");
        S.Press("Connect to my car");
        S.LookAt("Connect the K+DCAN cable");
        S.Step("Pick the cable's port. Not in the list? Press Refresh after plugging it in.");
        S.Hover(S.Find<ComboBox>(b => ReferenceEquals(b.ItemsSource, vm.Garage.Ports))!);
        S.Step("Press Check cable. It looks at the cable only, not the car.");
        S.Hover(S.Find<Button>(b => ReferenceEquals(b.Command, vm.Garage.CheckCableCommand))!);
        ShowCableFindings();
        S.Run(400);
        S.Step("Fix what it flags. Here the latency is 16 ms, and 1 ms is better. The cable guide shows where to set it.");
        S.Step("Press Connect.");
        // There's no cable here, so pressing Connect for real would say so. The demo car connects in its place.
        S.Hover(S.Find<Button>(b => ReferenceEquals(b.Command, vm.Garage.ConnectCarCommand))!);
        vm.Garage.OpenDemoCommand.Execute(null);
        S.LookAll();
        S.Until(() => vm.Session.IsConnected && vm.CurrentPage == vm.Vehicle, "the connection");
        S.Step("The top right corner shows you're connected. Now run a quick test.");
    }

    private void CantConnect()
    {
        vm.Garage.SelectModel("E9x-325i");
        vm.Garage.ShowCable = true;
        vm.Garage.Error = "No answer from the car on this port.";
        S.Idle(300);
        S.Step("When the car doesn't answer, Klemme15 shows what to check, in order.");
        S.LookAt("Can't connect?*");
        S.Step("Ignition first: the dash lights should be on.");
        S.Step("Then the switch on the cable. Unplug it before you move it.");
        S.Step("Press Check cable. It says if another program has the port or the cable is a clone.");
        S.Step("Close INPA, ISTA and NCS Expert. Only one program can use the cable.");
        S.Step("Still nothing? The cable guide goes through every case.");
        S.Hover(S.Find<Button>(b => ReferenceEquals(b.Command, vm.Garage.OpenCableGuideCommand))!);
    }

    private void Settings()
    {
        S.Step("Units and language are at the bottom of the car list in the Garage.");
        S.Step("Pick miles and °F, or km and °C.");
        S.Press("miles, °F");
        S.Step("Pick a language: English, German, Bulgarian or Russian. Klemme15 changes over when it restarts.");
        S.Hover(S.Find<ComboBox>(b => ReferenceEquals(b.ItemsSource, vm.Garage.LanguageOptions))!);
        S.LookAll();
        S.Step("The half-circle at the bottom left changes the theme. One click for light.");
        var theme = S.Find<Button>(b => ReferenceEquals(b.Command, vm.ToggleThemeCommand))!;
        S.Click(theme);
        S.Step("Another for garage mode: high contrast, for reading a laptop in daylight.");
        S.Click(theme);
        S.Step("And another for dark again.");
        S.Click(theme);
        S.Step("Everything is remembered for next time.");
    }

    private void FaultDatabase()
    {
        vm.Garage.SelectModel("E9x-325i");
        S.Idle(200);
        S.Step("Klemme15 has its own explanations. This adds BMW's own text for your exact modules.");
        S.Step("In the Garage, press Download fault database.");
        S.Click(S.Find<Button>(b => ReferenceEquals(b.Command, vm.Garage.DownloadFaultDataCommand))!);
        S.Until(() => S.DialogOpen, "the notice");
        S.Step("Read where the data comes from. It's a separate free project, not part of Klemme15.");
        S.Step("Press Download it. It's downloaded once and works offline after that.");
        S.Hover(S.Find<Button>(b => (b.Content as string) == "Download it")!);
        S.Press("Cancel");
        S.Step("Then run the quick test again to see the new texts.");
        S.Step("Add engine readings is a separate download. It adds engine values on newer cars.");
        S.Hover(S.Find<Button>(b => ReferenceEquals(b.Command, vm.Garage.DownloadReadingsCommand))!);
    }

    private void BmwFiles()
    {
        vm.Garage.SelectModel("E9x-325i");
        vm.Garage.ShowCable = true;
        S.Idle(200);
        S.Step("This is optional. If you have ISTA, INPA or EDIABAS, Klemme15 can use its files. It never includes them.");
        S.LookAt("Connect the K+DCAN cable");
        S.Step("On Windows it looks for them by itself. On a Mac or Linux, copy the Ecu folder over first.");
        S.Step("Tick Use my own BMW files.");
        S.Press("Use my own BMW files*");
        S.Step("If it didn't find them, press Browse and pick the Ecu folder, the one with the .prg files.");
        S.Press("Browse");
        S.Until(() => S.DialogOpen, "the folder window");
        S.Run(1200);
        S.Press("Cancel");
        S.Step("Then connect as usual.");
        S.Step("This gives you every module's readings and most of the service functions.");
    }

    private void Update()
    {
        var folder = Directory.CreateTempSubdirectory("klemme15-tutorial-update-").FullName;
        try
        {
            vm.ProgramPath = System.IO.Path.Combine(folder, OperatingSystem.IsWindows() ? "Klemme15.exe" : "Klemme15");
            File.WriteAllText(vm.ProgramPath, "");
            var done = new TaskCompletionSource<Klemme15.Data.StagedUpdate>();
            IProgress<double>? bar = null;
            vm.DownloadUpdate = (_, _, progress, _) => { bar = progress; return done.Task; };
            S.Step("The arrow at the bottom left checks for a newer version.");
            S.Hover(S.Find<Button>(b => ReferenceEquals(b.Command, vm.CheckUpdatesCommand))!);
            vm.ShowAvailableUpdate(Klemme15.Data.UpdateCheck.FromJson("{\"tag\": \"v9.9.9\"}", new Version(0, 0, 1))!);
            S.Run(300);
            S.Step("On Windows and Linux, press Update now.");
            S.Press("Update now");
            S.Until(() => bar is not null, "the download starting");
            for (var p = 0; p <= 10; p++) { bar!.Report(p / 10.0); S.Run(160); }
            S.Step("Klemme15 downloads it and checks that the file is the right one.");
            var fresh = Directory.CreateDirectory(System.IO.Path.Combine(folder, ".klemme15-update", "new")).FullName;
            done.SetResult(new(System.IO.Path.Combine(fresh, "Klemme15"), File.Create(System.IO.Path.Combine(folder, ".klemme15-update", "in-use"))));
            S.Until(() => vm.UpdateReady, "the update being ready");
            S.Step("Press Restart now, and the new version opens.");
            S.Hover(S.Find<Button>(b => (b.Content as string) == "Restart now")!);
            S.Step("On a Mac, press Download, unzip it and replace the old app.");
            S.Step("Your settings, cars and history are kept.");
            vm.DismissUpdateCommand.Execute(null);
        }
        finally { try { Directory.Delete(folder, recursive: true); } catch (IOException) { } }
    }

    // ------------------------------------------------------------ finding out what's wrong

    private void QuickTest()
    {
        Demo("E9x-335i", scan: false);
        S.Step("Connected, ignition on, engine off. You're on the Vehicle page.");
        S.Step("Press Run quick test. It only reads: nothing is changed on the car.");
        S.Press("Run quick test");
        S.Until(() => vm.Vehicle.IsScanning, "the test starting");
        S.Step("Klemme15 asks every module for its faults. They light up as they answer.");
        S.Speed = 1.5;
        S.Until(() => !vm.Vehicle.IsScanning && vm.Vehicle.HasScan, "the result");
        S.Speed = 1;
        S.Step("Done. The top line says how many modules answered, how many faults there are and the battery voltage.");
        S.Step("No answer usually means the car doesn't have that extra. Not every car has every module.");
        S.Step("For what the faults mean, open Faults.");
        Go(vm.Faults);
    }

    private void CarMap()
    {
        Demo("E9x-335i");
        S.Step("Each dot is a module, about where it sits in the car. The legend explains the colours.");
        S.Step("Click a dot to see that module.");
        S.Pick(vm.Vehicle.Markers.First(m => !m.IsFaultSource));
        S.Run(500);
        S.Step("Its address, part number and faults show on the right.");
        S.Step("Some dots mark the part a fault points to. Click one to see that fault.");
        S.Pick(vm.Vehicle.Markers.First(m => m.IsFaultSource));
        S.Run(500);
        S.Step("Press All faults to go back to the whole list.");
        S.Press("All faults");
    }

    private void Faults()
    {
        Demo("E9x-335i");
        On(vm.Faults);
        S.Step("The Faults page sorts what the car stored, so you know where to start.");
        S.Step("Fix now comes first. Check it is worth a look. Background can usually wait.");
        var fault = vm.Faults.Groups.SelectMany(g => g.Faults).First(f => f.HasTip);
        S.Step("Click a fault to open it.");
        var row = S.Find<Button>(b => ReferenceEquals(b.Command, fault.ToggleExpandCommand))!;
        S.Click(row);
        S.Look(S.Card(row));
        S.Step("You get what it means, a tip, and where to look.");
        if (fault.CanShowOnCar)
        {
            S.Step("Show on car takes you to its place on the drawing.");
            S.Press("Show on car", fault);
            S.LookAll();
            S.Until(() => vm.CurrentPage == vm.Vehicle, "the drawing");
            Go(vm.Faults);
        }
        S.LookAll();
        S.Step("When several faults share one cause, like a weak battery, Klemme15 says so near the top.");
        S.Step("Open all opens every fault at once.");
        S.Press("Open all");
    }

    private void Troubleshoot()
    {
        Demo("E46-330i");
        On(vm.Faults);
        var fault = vm.Faults.Groups.SelectMany(g => g.Faults).First(f => f.HasGuide);
        var row = S.Find<Button>(b => ReferenceEquals(b.Command, fault.ToggleExpandCommand))!;
        S.Step("Open a fault.");
        S.Click(row);
        S.Look(S.Card(row));
        S.Step("If there are steps for it, press Troubleshoot.");
        S.Press("Troubleshoot", fault);
        S.Look(S.Card(row));
        S.Step("Go through the steps in order, from the easy checks to the bigger jobs. If there are safety notes, read them first.");
        S.Step("Show readings opens the values a step talks about.");
        S.Step("Hide steps closes them again.");
        S.Press("Hide steps", fault);
        S.LookAll();
    }

    private void CheckAPart()
    {
        (string Model, FaultItemViewModel Fault)? found = null;
        foreach (var model in new[] { "E9x-335i", "E46-330i", "E9x-325i", "E60-535i" })
        {
            Demo(model);
            On(vm.Faults);
            if (vm.Faults.Groups.SelectMany(g => g.Faults).FirstOrDefault(f => f.HasCheck) is { } f) { found = (model, f); break; }
        }
        var fault = found?.Fault ?? throw new InvalidOperationException("no demo car has a fault with a multimeter check");
        var row = S.Find<Button>(b => ReferenceEquals(b.Command, fault.ToggleExpandCommand))!;
        S.Step("Open a fault that names a part, a sensor or a wire.");
        S.Click(row);
        S.Look(S.Card(row));
        S.Step("Press How to check it.");
        S.Press("How to check it", fault);
        S.Look(S.Card(row));
        S.Step("It lists what to measure or swap to see if the part is really bad.");
        S.Step("Do this before you order anything. The wiring is often the problem.");
        if (fault.CanFindPart)
        {
            S.Step("If it is the part, Find this part opens a search in your browser.");
            S.Press("Find this part", fault);
            S.Run(1200);
            if (S.DialogOpen) S.Press("OK");
        }
    }

    private void ClearFaults()
    {
        Demo("E9x-335i");
        On(vm.Faults);
        S.Step("Before you clear anything, save a report or a snapshot. Clearing removes the clues.");
        var group = vm.Faults.Groups.First(g => g.Faults.Count > 0);
        S.Step("To clear one module, press Clear fault memory next to it.");
        S.Press("Clear fault memory", group);
        S.Step("Then Clear. Keep leaves everything as it was.");
        S.Press("Clear", group);
        S.Until(() => vm.Session.BusyWith is null, "the clearing");
        S.Run(600);
        S.Step("Klemme15 reads the module again straight away. A fault that comes right back is marked active now: it still has a cause.");
        S.Step("For the whole car, press Clear all faults on the Vehicle page.");
        Go(vm.Vehicle);
        S.Press("Clear all faults");
        S.Step("Confirm with Clear all.");
        S.Press("Clear all");
        S.Speed = 2;
        S.Until(() => vm.Session.BusyWith is null, "clearing every module", 60000);
        S.Speed = 1;
        S.Step("What's left after this is what to work on.");
    }

    private void DashMessages()
    {
        foreach (var model in new[] { "E9x-335i", "E9x-325i", "E60-535i", "E70-30i" })
        {
            Demo(model);
            if (vm.Vehicle.DashMessages.Any(m => m.HasMore)) break;
        }
        var message = vm.Vehicle.DashMessages.First(m => m.HasMore);
        S.Step("Dash messages are on the Vehicle page after a quick test. They can explain a warning when no module has a fault.");
        var more = S.Find<ToggleButton>(t => t.Name == "ccMore" && ReferenceEquals(t.DataContext, message))!;
        S.Look(S.Card(more));
        S.Step("Red is serious, yellow needs attention, and advisory is for information.");
        S.Step("Click the message to see what it means and what to do.");
        S.Click(more);
        S.Look(S.Card(more));
        S.Step("Messages without a red or yellow dot are older ones the car remembers, with the mileage.");
    }

    private void CarStory()
    {
        Demo("E60-535i");
        On(vm.Faults);
        S.Step("The car remembers its last few dozen warnings, with the mileage.");
        var toggle = S.Find<Button>(b => (b.Content as string) == vm.Faults.StoryToggleText)!;
        S.ScrollTo(toggle);
        if (!vm.Faults.StoryOpen)
        {
            S.Step("On the Faults page, scroll down and press Show.");
            S.Click(toggle);
        }
        else S.Step("Scroll down the Faults page to find them.");
        S.Look(S.Card(toggle));
        S.Step("The newest is at the top. Each one says what happened, in plain words.");
        S.ScrollBy(420, 3000);
        S.Step("Many systems complaining at the same mileage is usually one voltage dip, not many faults.");
    }

    private void YourCars()
    {
        Demo("E9x-325i");
        On(vm.Faults);
        S.Step("Every quick test leaves a small record on your computer. No VIN, and it's never uploaded.");
        if (vm.Faults.HasTrends)
        {
            S.Step("On the Faults page, trends show what's slowly changing, like a battery that rests lower each week.");
            S.ScrollTo(S.Find<ItemsControl>(i => ReferenceEquals(i.ItemsSource, vm.Faults.Trends))!);
        }
        // A made-up car with three quick tests, because demo cars aren't kept.
        foreach (var (weeks, volts, check) in new[] { (9, 12.6, 2), (5, 12.5, 1), (1, 12.5, 1) })
            vm.Session.History.Add(new HealthSnapshot { Time = DateTimeOffset.Now.AddDays(-7 * weeks), CarKey = "tutorial", ModelId = "E46-330i", ModelName = "E46 330i", Km = 182_400 - weeks * 310, Voltage = volts, CheckIt = check });
        vm.Session.ForgetCar("nobody");   // has the page read the list again
        Go(vm.Garage);
        S.Step("Your own cars are listed in the Garage under Your cars. This one is made up, because demo cars aren't kept.");
        S.LookAt("Your cars");
        S.Step("Select picks that car's model next time.");
        S.Press("Select");
        S.Step("Forget deletes its history from this computer. It asks first.");
        S.Press("Forget");
        S.Press("Delete");
        S.Until(() => !vm.Garage.HasCars, "the car's history being deleted");
    }

    private void OtherModules()
    {
        Demo("E9x-335i");
        S.Step("Your car might have a module Klemme15 doesn't list. Run a quick test first.");
        S.Step("Then press Find other modules.");
        S.Press("Find other modules");
        S.Step("It asks every other address whether anyone is there. It only reads.");
        S.Speed = 6;
        S.Until(() => vm.Session.BusyWith is null && vm.Vehicle.Discovery is { } d && !d.Contains(" of ", StringComparison.Ordinal), "the search", 120000);
        S.Speed = 1;
        S.Step("The result shows on the right. Found something new? Tell us in an issue, so it can be added.");
    }

    private void SaveReport()
    {
        Demo("E9x-335i");
        S.Step("After a quick test, the Vehicle page can save a report.");
        S.Step("HTML opens in any browser and prints well.");
        S.Press("HTML");
        S.Until(() => S.DialogOpen, "the save window");
        S.Run(900);
        S.Press("Save");
        S.Step("Markdown is plain text with headings. JSON is for other programs.");
        S.Hover(S.Find<Button>(b => (b.Content as string) == "Markdown")!);
        S.Step("Copy for a forum post copies a short summary without the VIN. Paste it into your post.");
        S.Press("Copy for a forum post");
        S.Run(500);
    }

    // ------------------------------------------------------------ tests

    private void Symptom()
    {
        Demo("E46-330i");
        Go(vm.Tests);
        S.Step("On the Tests page, pick what the car does. Here: rough idle.");
        S.Pick(vm.Tests.Symptoms.First(x => x.Symptom.Id == "rough-idle"));
        S.Step("If the car stored faults that fit, they come first.");
        S.Step("Then what to do, in order, with the cheap and easy checks first.");
        S.Step("The button on each step opens it for you.");
    }

    private void GuidedTest()
    {
        Demo("E8x-135i");
        On(vm.Tests);
        S.Step("Pick a test on the left. This one checks a rough idle and the air conditioning.");
        S.Pick(vm.Tests.Tests.First(t => t.Info.Id == "idle-ac"));
        S.Step("Read what it needs before you start: warm engine, in P or neutral, handbrake on.");
        S.Step("Run the engine outside or somewhere well ventilated. Press Start.");
        vm.Tests.Speed = 3;
        S.Press("Start");
        S.Step("Do what it says, and watch the graph. This part is sped up.");
        S.Speed = 2;
        S.Until(() => vm.Tests.HasResult && !vm.Tests.IsRunning, "the verdict", 120000);
        S.Speed = 1;
        S.Step("At the end it says what it found and where to look.");
        if (S.Find<ItemsControl>(i => ReferenceEquals(i.ItemsSource, vm.Tests.Findings)) is { } findings) { S.ScrollTo(findings); S.Look(findings); }
        S.Step("It also says if the test has been confirmed on a car like yours. If not, check another way before you buy a part.");
        S.LookAll();
    }

    private void NoStart()
    {
        Demo("E9x-325i");
        On(vm.Tests);
        S.Step("Ignition on. Pick Why won't it start? on the Tests page.");
        S.Pick(vm.Tests.Tests.First(t => t.Info.Id == "no-start"));
        S.Step("Press Start. This test only reads.");
        vm.Tests.Speed = 3;
        S.Press("Start");
        S.Step("When it asks, turn the key to start, or press the button with the brake.");
        S.Speed = 2;
        S.Until(() => vm.Tests.HasResult && !vm.Tests.IsRunning, "the verdict", 120000);
        S.Speed = 1;
        S.Step("It checks the battery while cranking, the engine speed signal and the faults that can stop a start.");
        S.ScrollBy(300, 1500);
        S.Step("The verdict says where to look next.");
    }

    private void Chain()
    {
        Demo("E46-325i");
        On(vm.Tests);
        S.Step("Diagnostic chains are on the Tests page, below the tests. This one hunts a vacuum leak.");
        vm.Tests.SelectById("vacuum-leak-hunter");
        S.Run(500);
        S.Step("Check what it needs, then press Start.");
        vm.Tests.Speed = 8;
        S.Press("Start");
        S.Speed = 3;
        S.Until(() => vm.Tests.IsAsking, "the question", 120000);
        S.Speed = 1;
        S.Step("It measures, then asks you something only you can see or hear.");
        S.Step("Answer it. The next step depends on your answer.");
        S.Pick(vm.Tests.Choices[0]);
        S.Speed = 3;
        S.Until(() => vm.Tests.HasResult && !vm.Tests.IsRunning, "the verdict", 120000);
        S.Speed = 1;
        S.Step("At the end you get the likely cause and how to confirm it.");
        S.ScrollBy(500, 2000);
        S.Step("When a fault has a matching chain, there's a Run the chain button on that fault too.");
    }

    private void WaterPump()
    {
        Demo("E9x-335i");
        On(vm.Tests);
        S.Step("Pick the water pump sweep. It drives the pump, so it's marked experimental.");
        S.Pick(vm.Tests.Tests.First(t => t.Info.Id == "water-pump-sweep"));
        S.Step("Engine off, ignition on, cooling system full. Never run the pump dry.");
        S.Step("Press Start and listen for the pump.");
        vm.Tests.Speed = 10;
        S.Press("Start");
        S.Run(500);
        if (S.DialogOpen)
        {
            S.Step("Tests that drive a part ask first. Confirm when you're ready.");
            S.Press("Start the test");
        }
        S.Speed = 2;
        S.Until(() => vm.Tests.HasResult && !vm.Tests.IsRunning, "the verdict", 120000);
        S.Speed = 1;
        S.Step("The graph shows the speed that was asked for and the speed the pump reached. They should follow each other.");
        S.Step("There's also a bleed assistant for after you've opened the cooling system.");
    }

    private void Guides()
    {
        Demo("E9x-325i", scan: false);
        On(vm.Tests);
        S.Step("How-to guides are at the bottom of the list on the Tests page.");
        var guide = vm.Tests.Guides.First(g => g.Guide.Id == "where-is-it");
        S.Pick(guide);
        S.Step("This one says where the modules are in an E90.");
        S.ScrollBy(500, 2600);
        S.Step("Others cover fuses and grounds, battery drain, door and trunk wiring, and the footwell module.");
        S.Pick(vm.Tests.Guides.First(g => g.Guide.Id == "fuses-and-power"));
        S.Step("They work without a connection to a real car.");
    }

    // ------------------------------------------------------------ readings and live data

    private void Readings()
    {
        Demo("E9x-335i");
        Go(vm.Readings);
        S.Until(() => vm.Readings.Groups.Count > 0, "the readings");
        S.Step("Readings are the values a module knows about itself. Pick the module on the left.");
        S.Step("Press Read all.");
        S.Press("Read all");
        S.Until(() => vm.Readings.Groups.SelectMany(g => g.Items).All(i => i.HasValues || i.HasError), "every reading");
        S.Step("Looking for one thing? Search for it.");
        S.Type("Search readings", "vanos");
        S.Run(500);
        S.Step("Tick Watch to keep reading a value, or press Read to read it once more.");
        S.Press("Watch");
        S.Run(1200);
        S.Step("Add to Live data puts a value on the Live data page, where you can graph and record it.");
        S.Press("Add to Live data");
        S.Step("What's listed depends on the module and on what you've added: engine readings from the Garage, or your own BMW files.");
    }

    private void LiveData()
    {
        Demo("E9x-335i");
        Go(vm.Live);
        S.Step("Tick the values you want at the top. Fewer values update faster.");
        var chip = vm.Live.Parameters.First(p => !p.IsSelected);
        S.Click(S.Find<ToggleButton>(t => ReferenceEquals(t.DataContext, chip))!);
        S.Step("Press Start.");
        S.Press("Start");
        S.Run(2500);
        S.Step("Each value has its own graph, with the lowest and highest so far.");
        S.Run(1500);
        S.Step("A line under some values says what a healthy car shows, where there's a published figure.");
        S.Step("Press Stop when you're done. Other pages have to wait while live data is running.");
        S.Press("Stop");
    }

    private void LiveOnCar()
    {
        Demo("E9x-335i");
        S.Step("On the Vehicle page, press Show live values. This is for cars that use D-CAN.");
        S.Press("Show live values");
        S.Until(() => vm.Vehicle.Topology.Tiles.Any(t => t.HasValue), "the values");
        S.Step("Coolant, engine speed, battery and others show on the drawing.");
        S.Run(2500);
        S.Step("The line below says how long ago they were updated.");
        S.Step("Press Hide live values to stop.");
        S.Press("Hide live values");
        S.Until(() => vm.Session.BusyWith is null, "live values stopping");
    }

    private void AddValue()
    {
        Demo("E9x-335i");
        On(vm.Live);
        S.Step("The engine computer knows far more than the standard values. Type what you're after.");
        S.Type("Add a value*", "VANOS", 110);
        S.Until(() => vm.Live.Found.Count > 0, "a match");
        S.Step("Press Add next to the one you want.");
        var first = vm.Live.Found[0];
        S.Press("Add", first);
        S.Until(() => first.IsAdded, "the value being added");
        S.Step("It joins the others, already ticked. Press Start to see it move.");
        S.Press("Start");
        S.Run(1500);
        S.ScrollBy(700, 1200);
        S.Run(1200);
        S.Step("It stays for next time. Press Remove to take it off.");
        S.Step("On a real D-CAN car, press Add engine readings in the Garage once, so Klemme15 knows what yours offers.");
        vm.Live.Stop();
    }

    private void RecordLive()
    {
        Demo("E9x-335i");
        On(vm.Live);
        S.Step("Start live data, then press Record.");
        S.Press("Start");
        S.Run(500);
        S.Press("Record");
        S.Step("Drive with someone else holding the laptop, or leave it alone until you've parked.");
        S.Run(2500);
        S.Step("Press Stop at the end.");
        S.Press("Stop");
        S.Step("Save recording keeps it as a CSV file, which also opens in a spreadsheet.");
        S.Press("Save recording");
        S.Until(() => S.DialogOpen, "the save window");
        S.Run(900);
        S.Press("Save");
        S.Step("Analyse opens it as graphs.");
        S.Click(S.Find<Button>(b => ReferenceEquals(b.Command, vm.Live.AnalyseCommand))!);
        S.Until(() => vm.CurrentPage == vm.Analyse && vm.Analyse.HasData, "the Analyse page");
        S.Step("If Klemme15 closes while recording, it offers the recording back next time.");
    }

    private Expander OpenTools()
    {
        var tools = S.Find<Expander>()!;
        S.ScrollTo(tools);
        S.Click(S.Find<ToggleButton>(t => t.GetVisualAncestors().Contains(tools))!);
        S.Until(() => tools.IsExpanded, "the panel opening");
        S.Run(400);
        return tools;
    }

    private void Presets()
    {
        Demo("E9x-335i");
        On(vm.Live);
        S.Step("Tick the values you want to use together.");
        S.Click(S.Find<ToggleButton>(t => ReferenceEquals(t.DataContext, vm.Live.Parameters.First(p => !p.IsSelected)))!);
        S.Step("Open Presets, formulas and a wideband.");
        var tools = OpenTools();
        S.Look(tools);
        S.Step("Type a name and press Save ticked values.");
        S.Type("Name, like N52 VANOS", "Warm idle");
        S.Press("Save ticked values");
        S.Until(() => vm.Live.PresetNames.Contains("Warm idle"), "the preset");
        S.Step("Next time, pick it from Load a preset and the same values are ticked.");
        S.Hover(S.Find<ComboBox>(c => ReferenceEquals(c.ItemsSource, vm.Live.PresetNames))!);
        S.Step("Values this car doesn't have are left out, and Klemme15 says how many.");
    }

    private void Formulas()
    {
        Demo("E9x-335i");
        On(vm.Live);
        S.Step("A formula works out a value from others, and it's graphed and recorded like the rest.");
        var tools = OpenTools();
        S.Look(tools);
        S.Step("Give it a name and a unit.");
        S.Type("Name, like Boost", "Revs in thousands");
        S.Type("Unit", "x1000");
        S.Step("Write the formula. Put each value's name in braces, exactly as the page shows it.");
        var name = vm.Live.Parameters.First(p => p.Parameter.Id == "rpm").Name;
        var box = S.Find<TextBox>(t => t.Watermark?.ToString()?.StartsWith("{Intake", StringComparison.Ordinal) == true)!;
        S.Type(box, "round({" + name + "} / 1000, 1)", 60);
        S.Step("Press Add formula.");
        S.Press("Add formula");
        S.Until(() => vm.Live.Parameters.Any(p => p.Name == "Revs in thousands"), "the formula");
        S.LookAll();
        S.Step("Press Start, and it updates with the others. Values are always in the car's own units, like °C and kPa.");
        S.ScrollBy(-3000, 500);
        S.Press("Start");
        S.Run(1200);
        S.ScrollBy(900, 1200);
        S.Run(1200);
        vm.Live.Stop();
    }

    private void Wideband()
    {
        Demo("E9x-335i");
        On(vm.Live);
        S.Step("A wideband controller plugs into its own USB or serial port, not into the car's cable.");
        S.Step("Open Presets, formulas and a wideband on the Live data page.");
        var tools = OpenTools();
        S.Look(tools);
        S.Step("Pick the wideband's port. Press Refresh if it isn't listed.");
        S.Hover(S.Find<ComboBox>(c => ReferenceEquals(c.ItemsSource, vm.Live.WidebandPorts))!);
        S.Step("AEM X-Series gauges work with the settings as they are.");
        S.Step("For a 14Point7 Spartan 3, type G in the Send first box.");
        S.Type("Send first*", "G");
        S.Step("Press Connect wideband. Lambda and air-fuel ratio join the values, ticked.");
        S.Hover(S.Find<Button>(b => (b.Content as string) == "Connect wideband")!);
        S.Step("This hasn't been tried with a real controller yet. If you do, tell us how it went.");
    }

    private void RecordMap()
    {
        Demo("E9x-335i");
        On(vm.Readings);
        S.Quietly(() => vm.Readings.Groups.Count > 0 && vm.Session.BusyWith is null, "the readings");
        S.Step("This records what your engine computer answers as it warms up, so its values can be found for everyone.");
        S.Step("On the Readings page of a D-CAN car, press Record for a new map.");
        S.Press("Record for a new map");
        S.Step("Start with a cold engine, outside or somewhere well ventilated. Ignition on, engine off.");
        S.Step("Press Start recording. It only sends read requests.");
        vm.Readings.Recorder.Length = TimeSpan.FromSeconds(8);
        S.Press("Start recording");
        S.Until(() => vm.Readings.Recorder.IsRecording, "the recording", 60000);
        S.Step("When it says it's recording, start the engine and let it idle for 15 minutes. Stay with the car. The demo takes a few seconds.");
        S.Until(() => vm.Readings.Recorder.IsDone, "the end", 60000);
        S.Step("Save the file, or share it on GitHub. With a real car there's a button for that. An answer that spells out the VIN is left out.");
        S.Hover(S.Find<Button>(b => ReferenceEquals(b.Command, vm.Readings.Recorder.SaveCommand))!);
    }

    // ------------------------------------------------------------ recordings

    private void OpenRecording()
    {
        On(vm.Analyse);
        dialogs.ToOpen.Enqueue(("drive.csv", Bytes(Drive())));
        S.Step("On the Analyse page, press Open a datalog. This works without a car.");
        S.Press("Open a datalog...");
        S.Until(() => S.DialogOpen, "the open window");
        S.Step("Pick a recording you saved on the Live data page.");
        S.Press("Open");
        S.Run(500);
        S.Step("Press Play. Every value moves as it did on the drive.");
        S.Press("Play");
        S.Run(3000);
        S.Step("The button next to it changes the speed. Drag the slider to jump.");
        S.Click(S.Find<Button>(b => ReferenceEquals(b.Command, vm.Analyse.CycleSpeedCommand))!);
        S.Run(1500);
        S.Press("Pause");
        vm.Analyse.Position = vm.Analyse.MaxPosition / 2;
        S.Step("Over time shows up to four values on one graph. Tick the ones you want.");
        var chart = S.Find<Klemme15.App.Controls.TimeChart>()!;
        S.ScrollTo(S.Card(chart));
        S.Look(S.Card(chart));
        S.Step("Scroll to zoom in, drag to move along and double-click to see it all. Click to read every value at that moment.");
        for (var s = 5.0; s <= 40; s += 1.5) { vm.Analyse.CursorSeconds = s; S.Run(70); }
    }

    private void LoadDrive(string csv) { On(vm.Analyse); vm.Analyse.Load(DataLog.Parse(csv), "a made-up drive"); S.Idle(300); }

    private void CompareDrives()
    {
        LoadDrive(Drive());
        S.Step("Open the first drive on the Analyse page.");
        var chart = S.Find<Klemme15.App.Controls.TimeChart>()!;
        S.ScrollTo(S.Card(chart));
        dialogs.ToOpen.Enqueue(("after-repair.csv", Bytes(Drive(8, 3, 6))));
        S.Step("Press Compare with another recording.");
        S.Press("Compare with another recording...");
        S.Until(() => S.DialogOpen, "the open window");
        S.Step("Pick the second drive.");
        S.Press("Open");
        S.Until(() => vm.Analyse.HasCompare, "the comparison");
        S.Look(S.Card(chart));
        S.Step("The second drive is dashed. Both start at zero, so the same kind of drive compares best.");
        for (var s = 5.0; s <= 40; s += 1.5) { vm.Analyse.CursorSeconds = s; S.Run(60); }
        S.LookAll();
        S.Step("Press Stop comparing to remove it.");
        S.Press("Stop comparing");
    }

    private void HealthyBaseline()
    {
        LoadDrive(LeanDrive());
        var baseline = vm.Analyse.Baselines.First(b => b.Curve?.Y == "stft1+ltft1");
        S.Step("Open a recording that has engine speed and fuel trims in it.");
        var combo = S.Find<ComboBox>(c => ReferenceEquals(c.ItemsSource, vm.Analyse.Baselines))!;
        S.ScrollTo(S.Card(combo));
        S.Step("Under Compare with a healthy baseline, pick one that fits your engine.");
        S.Choose(c => ReferenceEquals(c.ItemsSource, vm.Analyse.Baselines), baseline);
        S.Look(S.Card(combo));
        S.Step("The band is the healthy range. The dots are your engine.");
        S.Step("Here the dots are above the band at idle and inside it higher up. That's typical of a small vacuum leak.");
        S.Step("The line of text says the same in words.");
    }

    private void ScatterMap()
    {
        LoadDrive(LeanDrive());
        S.Step("The scatter plot shows one value against another. Pick what goes up and what goes across.");
        var plot = S.Find<Klemme15.App.Controls.ScatterPlot>()!;
        S.ScrollTo(S.Card(plot));
        var trim = vm.Analyse.Channels.First(c => c.ToString()!.Contains("Short-term", StringComparison.Ordinal) || c.Label.Contains("Short-term", StringComparison.Ordinal));
        S.Choose(c => ReferenceEquals(c.ItemsSource, vm.Analyse.Channels) && Equals(c.SelectedItem, vm.Analyse.ScatterY), trim);
        S.Look(S.Card(plot));
        S.Step("Each dot is one moment of the drive. A shape or a slope tells you more than one number.");
        S.LookAll();
        var map = S.Find<Klemme15.App.Controls.BinMap>()!;
        S.ScrollTo(S.Card(map));
        S.Look(S.Card(map));
        S.Step("The map next to it averages a value across two others, like a tuning table.");
        S.Step("Look for one area that stands out. It tells you when the problem happens.");
    }

    private void MakeBaseline()
    {
        LoadDrive(LeanDrive(atIdle: 0));   // a healthy engine
        S.Step("Has your car got a healthy engine? A recording of a warm drive can help others compare.");
        var make = S.Find<Button>(b => (b.Content as string) == "Make a baseline from this log")!;
        S.ScrollTo(make);
        S.Step("Press Make a baseline from this log. It's kept on your computer, for your own comparisons.");
        S.Hover(make);
        S.Step("To share it, type your engine, like N52B30.");
        S.Type("Engine, e.g. N52B30", "N52B30");
        S.Step("Then press Share as a healthy baseline. It checks the drive is good enough first and says what's missing.");
        S.Press("Share as a healthy baseline...");
        S.Until(() => S.DialogOpen || vm.Analyse.BaselineStatus.Length > 0, "an answer");
        S.Run(800);
        if (S.DialogOpen) CloseDialog();
        else S.LookAt(vm.Analyse.BaselineStatus);
        S.Step("You save the file and attach it to a form on GitHub yourself. It has no VIN.");
    }

    private void CloseDialog() { if (S.Find<Button>(b => (b.Content as string) == "Cancel") is not null) S.Press("Cancel"); else S.Press("OK"); }

    // ------------------------------------------------------------ problems that come and go

    private void GhostHunter()
    {
        Demo("E39-540i");
        Go(vm.Ghost);
        S.Until(() => vm.Ghost.Signals.Count > 0 && vm.Ghost.Rules.Any(r => r.IsAvailable), "the rules", 60000);
        S.Step("Some problems are never there when you look. The Ghost Hunter watches while you drive.");
        S.Step("Tick what you're chasing. Each one says how to catch it.");
        var rule = vm.Ghost.Rules.First(r => r.IsAvailable && !r.IsArmed);
        S.Click(S.Find<CheckBox>(c => ReferenceEquals(c.DataContext, rule))!);
        S.Step("Press Start watching, then drive the way the problem usually shows up. Nothing to tap while driving.");
        S.ScrollBy(-3000, 300);
        S.Press("Start watching");
        S.Until(() => vm.Ghost.IsWatching, "watching");
        S.Run(1500);
        S.Step("Right now says what each rule is waiting for.");
        S.LookAt("Right now");
        S.Run(1500);
        S.LookAll();
        S.Step("When it happens, the time before and after is saved by itself. Press Stop when you've parked.");
        S.Press("Stop");
        S.Until(() => !vm.Ghost.IsWatching, "stopping");
    }

    private void BuildRule()
    {
        vm.Ghost.NewConditions[0].Signal = vm.Ghost.Signals.First(x => x.Id == "rpm");
        vm.Ghost.NewConditions[0].Operator = TriggerViewModel.Operators[0];
    }

    private void OwnRule()
    {
        Demo("E39-540i");
        On(vm.Ghost);
        S.Quietly(() => vm.Ghost.Signals.Count > 0, "the values to watch");
        S.Step("Scroll down on the Ghost Hunter page to Make your own rule.");
        S.LookAt("Make your own rule");
        S.Step("Give it a name. Or start from a template and change the numbers.");
        S.Type("Name, e.g. Stumble when warm", "Revving above 2,000 rpm");
        S.Step("Pick the value, and above or below. This one is engine speed, above.");
        BuildRule();
        S.Run(500);
        S.Step("Type the number, and for how many seconds it has to last.");
        S.Type(S.Find<TextBox>(t => (t.Watermark?.ToString()) == "value")!, "2000");
        S.Type(S.Find<TextBox>(t => (t.Watermark?.ToString()) == "s")!, "1");
        S.Step("Add a condition if more than one thing has to happen at once.");
        S.Hover(S.Find<Button>(b => (b.Content as string) == "Add a condition")!);
        S.Step("Press Save rule. It's in the list, ready to watch for.");
        S.Press("Save rule");
        S.Run(400);
        if (vm.Ghost.HasBuilderError) throw new InvalidOperationException(vm.Ghost.BuilderError);
        S.LookAll();
        S.ScrollBy(-3000, 800);
    }

    private void OpenCapture()
    {
        Demo("E39-540i");
        On(vm.Ghost);
        S.Quietly(() => vm.Ghost.Signals.Count > 0, "the values to watch");
        vm.Ghost.NewTitle = "Revving above 2,000 rpm";
        BuildRule();
        vm.Ghost.NewConditions[0].Threshold = "2000"; vm.Ghost.NewConditions[0].Hold = "1";
        vm.Ghost.Before = "5"; vm.Ghost.After = "3";
        vm.Ghost.SaveRuleCommand.Execute(null);
        vm.Ghost.StartCommand.Execute(null);
        S.Quietly(() => vm.Ghost.HasCaptures, "a capture", 120000);
        vm.Ghost.StopCommand.Execute(null);
        S.Quietly(() => !vm.Ghost.IsWatching && vm.Session.BusyWith is null, "stopping");
        S.Step("What was caught is listed under Captures, with the time it happened.");
        S.LookAt("Captures");
        S.Step("Press Open.");
        S.Press("Open", vm.Ghost.Captures[0]);
        S.LookAll();
        S.Until(() => vm.Session.IsSnapshot, "the capture opening");
        S.Step("It opens like a snapshot: the car's modules and faults at that moment.");
        Go(vm.Analyse);
        S.Step("Analyse shows what the engine did just before and just after.");
        S.Run(1000);
        S.Step("Press Close snapshot to go back. A capture is a .k15 file without the VIN, so you can share it.");
        S.Press("Close snapshot");
    }

    private void BatteryDrain()
    {
        Demo("E84-28i");
        Go(vm.Faults);
        S.Step("On the Faults page, press Battery going flat?");
        S.Press("Battery going flat?");
        S.Step("Klemme15 lists what the car itself recorded about its battery.");
        S.LookAt("Battery drain finder");
        S.Step("If you've measured the parked current, type it in. Wait until the car is asleep first.");
        S.Type("e.g. 85", "85");
        S.Step("It works out how long until the car won't start.");
        S.Run(800);
        S.LookAll();
        S.Step("Find the circuit walks you through it, fuse by fuse. Tick each step as you go.");
        S.ScrollTo(S.Find<Avalonia.Controls.TextBlock>(t => t.Text == "Find the circuit")!);
        S.Run(600);
    }

    // ------------------------------------------------------------ service

    private void ServiceDue()
    {
        Demo("E9x-325i");
        Go(vm.Service);
        S.Step("Press What's due for service?");
        S.Press("What's due for service?");
        S.Until(() => vm.Service.DueItems.Count > 0, "the list");
        S.Step("The most urgent comes first, with the distance or date that's left.");
        S.Step("It only reads. On a real car it needs your own BMW files, and a car that keeps a service list, like the E90 family.");
        S.Step("Did the job? Look for the reset under service functions.");
        S.Press("Close");
    }

    private void ServiceFind()
    {
        Demo("E9x-325i");
        On(vm.Service);
        S.Step("The Service page has 78 functions: resets, calibrations, learning and part tests.");
        S.Step("Search for what you're doing.");
        S.Type("Search (oil*", "oil");
        S.Run(500);
        S.Step("Click one to read what it does and when to use it.");
        var item = vm.Service.Groups.SelectMany(g => g.Items).First();
        S.Pick(item);
        S.Step("Before you start lists what has to be true first. Read it all.");
        S.ScrollBy(300, 1500);
        S.Step("Only my car hides what doesn't fit yours. Untick it to see everything, with the reason a function isn't available.");
        S.Type("Search (oil*", "battery");
        S.Press("Only my car");
        S.Run(500);
    }

    private void ServiceRun()
    {
        Demo("E9x-325i");
        On(vm.Service);
        S.Step("Pick the function. This one registers a new battery.");
        var item = vm.Service.Groups.SelectMany(g => g.Items).First(i => i.Function.Id == "battery-registration");
        S.Pick(item);
        S.Step("A function marked experimental needs the switch at the bottom left. Turn it on.");
        S.Click(S.Find<ToggleSwitch>()!);
        S.Until(() => vm.Service.Experimental, "the switch");
        S.Step("Connect a battery charger if you can. Then press Check the car.");
        S.Press("1. Check the car");
        S.Until(() => vm.Service.HasChecks, "the checks");
        S.Step("Fix anything marked NO. Then tick each box, but only when it's true.");
        foreach (var c in vm.Service.Checks.Where(c => c.Unknown).ToList()) S.Press("I've checked this myself", c);
        foreach (var c in vm.Service.Confirms.ToList()) S.Click(S.Find<CheckBox>(b => ReferenceEquals(b.DataContext, c))!);
        S.Step("Press Run. Don't touch the key or the cable until it's done.");
        S.Press("2. Run");
        S.Until(() => vm.Service.HasResult, "the result", 60000);
        S.Step("The module's answer shows here. If it refuses, Klemme15 says why.");
        S.Step("Follow the steps under Afterwards.");
    }

    // ------------------------------------------------------------ coding

    private CodingModuleItem Footwell() => vm.Coding.Modules.First(m => m.Ecu.Id.EndsWith(".FRM", StringComparison.Ordinal));

    private void CodingBackup()
    {
        Demo("E9x-325i");
        Go(vm.Coding);
        S.Step("Coding is on D-CAN cars. Pick the module on the left. This is the footwell module.");
        S.Pick(Footwell());
        S.Step("Press Back up now. It reads the coding and changes nothing.");
        S.Press("Back up now");
        S.Until(() => vm.Coding.HasBackups && vm.Session.BusyWith is null, "the backup");
        S.LookAt("1. Back up");
        S.Step("The backup is listed with its date and kept on your computer.");
        S.Step("Do this for each module before you use any coding tool, not only Klemme15.");
        S.Step("A backup can hold the VIN, so don't post it in public.");
        S.LookAll();
    }

    private void CodingRestore()
    {
        Demo("E9x-325i");
        On(vm.Coding);
        Footwell().SelectCommand.Execute(null);
        vm.Coding.BackupCommand.Execute(null);
        S.Quietly(() => vm.Coding.HasBackups && vm.Coding.Backups[0].CompareCommand.CanExecute(null), "the backup");
        S.Step("Pick the module. Its backups are listed under Back up.");
        S.LookAt("1. Back up");
        S.Step("Compare with car shows what's different now.");
        S.Press("Compare with car", vm.Coding.Backups[0]);
        S.Until(() => vm.Coding.HasDiff && vm.Session.BusyWith is null, "the comparison");
        S.Run(400);
        S.Step("Restore puts the backup back. It's experimental, so it needs experimental functions switched on, on the Service page.");
        S.Hover(S.Find<Button>(b => (b.Content as string) == "Restore")!);
        S.Step("Keep the battery above 12.5 V with a charger. The FRM3 footwell module needs 13.0 V.");
        S.Step("Klemme15 saves another backup first, writes, then reads everything back to check it.");
        S.Step("Restore from a file does the same with a backup saved somewhere else.");
        S.LookAll();
    }

    private void QuickCodes()
    {
        Demo("E9x-325i");
        On(vm.Coding);
        S.Step("Quick codes switch comfort options with one click, like LED bulb warnings or folding mirrors.");
        S.Pick(Footwell());
        S.Step("Press Read coding. Klemme15 looks for a map of your exact module.");
        S.Press("Read coding");
        S.Until(() => vm.Session.BusyWith is null && S.Find<Button>(b => ReferenceEquals(b.Command, vm.Coding.ReadCommand))!.IsEffectivelyEnabled, "the coding");
        S.Run(500);
        S.LookAll();
        S.Step("If there's a map, it says Quick codes are ready. If not, the checklist shows how to get one.");
        S.ScrollBy(-3000, 800);
        S.Step("There are three ways: a map someone shared, your own NCS Expert reading, or teaching Klemme15 with another tool.");
        S.Step("Then press Apply all on a preset, or turn on one option.");
        S.ScrollBy(900, 2600);
        S.Step("Every change is backed up first and read back after. If anything is off, the original is put back.");
        S.Step("The step-by-step guide has it all in writing.");
    }

    private void TeachCoding()
    {
        Demo("E9x-325i");
        On(vm.Coding);
        Footwell().SelectCommand.Execute(null);
        S.Idle(300);
        S.Step("Use another coding tool already? Klemme15 can learn an option from it.");
        S.LookAt("Teach Klemme15 from another coding tool");
        S.Step("Pick the option you're going to change, and if you'll switch it on or off.");
        S.Choose(c => c.PlaceholderText == "Which option will you change?", vm.Coding.LearnOptions.Cast<object>().First());
        S.Press("I'll switch it on");
        S.Step("Press Read before.");
        S.Press("1. Read before");
        S.Until(() => vm.Coding.LearnAfterCommand.CanExecute(null) && vm.Coding.LearnStatus.Length > 0, "the first reading");
        S.Run(400);
        S.Step("Disconnect, change only that one option with your other tool, then connect again.");
        S.Step("Press Read after. Klemme15 compares the two readings and finds the bits that changed. Nothing changed on the demo car, and it says so.");
        var first = vm.Coding.LearnStatus;
        S.Press("2. Read after");
        S.Until(() => vm.Session.BusyWith is null && vm.Coding.LearnStatus != first && !vm.Coding.LearnStatus.Contains("Looking for", StringComparison.Ordinal), "the second reading");
        S.Run(800);
        S.Step("When it found the change, press Save. The option works here from then on, on this exact module.");
        S.Hover(S.Find<Button>(b => (b.Content as string) == "3. Save")!);
        S.LookAll();
    }

    private void CodingMaps()
    {
        Demo("E9x-325i");
        On(vm.Coding);
        Footwell().SelectCommand.Execute(null);
        S.Idle(300);
        S.Step("A coding map says where an option sits on one exact module.");
        var get = S.Find<Button>(b => (b.Content as string) == "Get the latest community maps")!;
        S.ScrollTo(get);
        S.Look(S.Card(get));
        S.Step("Get the latest community maps downloads the ones owners have shared. It shows what's new and asks before using them.");
        S.Hover(get);
        S.Step("Import a map file opens one somebody sent you.");
        S.Hover(S.Find<Button>(b => (b.Content as string) == "Import a map file...")!);
        S.Step("Fits your car marks the ones for your modules. The rest are never used on your car.");
        S.Step("The library is new, so there may be nothing for your module yet. Once you've set yours up, Share this map lets you add it.");
        S.LookAll();
    }

    private void Retrofit()
    {
        Demo("E9x-325i");
        On(vm.Coding);
        S.Step("Swapped a module or fitted parts from another car? Scroll down on the Coding page to the retrofit checker.");
        S.LookAt("Retrofit checker");
        S.Step("Pick what you fitted.");
        S.Pick(vm.Coding.RetrofitOptions.First());
        S.Run(400);
        S.LookAll();
        S.Step("It says what the job usually needs and what Klemme15 can do.");
        S.Step("Press Check my car to see how the modules look now.");
        S.Press("Check my car");
        S.Until(() => vm.Session.BusyWith is null, "the check", 60000);
        S.Run(800);
        S.Step("For steps Klemme15 doesn't do, like changing the vehicle order, it names the tool that does.");
    }

    // ------------------------------------------------------------ sharing

    private void ShareSnapshot()
    {
        Demo("E89-35i");
        Go(vm.Faults);
        S.Step("Run a quick test first, and any tests that matter. Then press Share snapshot.");
        S.Press("Share snapshot");
        S.LookAt("Share a snapshot of your car");
        S.Step("Write what's wrong and what you've tried. Whoever opens it sees this first.");
        S.Type(S.Find<TextBox>(t => t.DataContext is SnapshotShareViewModel)!, "Rough idle when warm. Already replaced the oil filler cap.", 35);
        S.Step("Tick what to include. The VIN is always taken out.");
        S.Step("Press Save snapshot.");
        S.Press("Save snapshot...");
        S.Until(() => S.DialogOpen, "the save window");
        S.Run(900);
        S.Press("Save");
        S.Run(500);
        S.Step("Attach the .k15 file to a forum post or a GitHub issue. It opens in Klemme15, or in a browser with the viewer on the website.");
        S.Step("The fingerprint shows the file wasn't changed. Post it next to the file.");
    }

    private byte[] Snapshot(string note) => SnapshotFile.Write(vm.Session.BuildSnapshot(note, true, true, true, false, "tutorials"));

    private void OpenSnapshot()
    {
        Demo("E89-35i");
        var file = Snapshot("Rough idle when warm. Already replaced the oil filler cap.");
        vm.Garage.DisconnectCommand.Execute(null);
        S.Quietly(() => !vm.Session.IsConnected, "disconnecting");
        On(vm.Garage);
        dialogs.ToOpen.Enqueue(("rough-idle.k15", file));
        S.Step("In the Garage, press Open a snapshot. You don't need a cable.");
        S.Press("Open a snapshot...");
        S.Until(() => S.DialogOpen, "the open window");
        S.Step("Pick the .k15 file someone sent you.");
        S.Press("Open");
        S.Until(() => vm.Session.IsSnapshot, "the snapshot");
        S.Step("The banner shows the owner's note. Now look around as if you were at their car.");
        Go(vm.Faults);
        S.Step("Faults, modules, tests and recorded live data are all there, read-only.");
        Go(vm.Vehicle);
        S.Step("Press Close snapshot when you're done.");
        S.Press("Close snapshot");
        S.Until(() => !vm.Session.IsSnapshot, "closing");
    }

    private void CompareSnapshots()
    {
        Demo("E9x-335i");
        var before = Snapshot("Before the repair");
        vm.Vehicle.AskClearAllCommand.Execute(null);
        vm.Vehicle.ClearAllCommand.Execute(null);
        S.Idle(300);
        S.Quietly(() => vm.Session.BusyWith is null, "clearing");
        vm.Vehicle.RunCommand.Execute(null);
        S.Idle(300);
        S.Quietly(() => !vm.Vehicle.IsScanning && vm.Session.BusyWith is null, "the second test");
        var after = Snapshot("After the repair");
        vm.Garage.DisconnectCommand.Execute(null);
        S.Quietly(() => !vm.Session.IsConnected, "disconnecting");
        On(vm.Garage);
        dialogs.ToOpen.Enqueue(("before.k15", before));
        dialogs.ToOpen.Enqueue(("after.k15", after));
        S.Step("Save one snapshot before a repair and one after. Then press Compare two snapshots.");
        S.Press("Compare two snapshots...");
        S.Until(() => S.DialogOpen, "the first window");
        S.Step("Pick the earlier one first.");
        S.Press("Open");
        S.Until(() => S.DialogOpen, "the second window");
        S.Step("Then the later one.");
        S.Press("Open");
        S.Run(700);
        S.Step("Save the comparison, then open the file in your browser.");
        S.Until(() => S.DialogOpen, "the save window");
        S.Press("Save");
        S.Until(() => dialogs.Saved is not null, "the comparison");
        var html = System.IO.Path.Combine(Cli.Folder, "comparison.html");
        File.WriteAllBytes(html, dialogs.Saved!.Value.Data);
        S.Slide(Slides.Picture(Photograph(new Uri(html).AbsoluteUri, "comparison.png", 1000, 760)));
        S.Step("It lists the faults that are gone, new or still there, and modules or dash messages that changed.");
    }

    private void SessionRecording()
    {
        Cli.Run("scan --demo --vehicle E46 --model 330i --record session.k15log");
        var file = File.ReadAllBytes(System.IO.Path.Combine(Cli.Folder, "session.k15log"));
        vm.Garage.SelectModel("E46-330i");
        vm.Garage.ShowCable = true;
        S.Idle(200);
        S.Step("A session recording keeps everything Klemme15 asked and the car answered.");
        S.LookAt("Connect the K+DCAN cable");
        S.Step("Before you connect, tick Record my sessions. Every connection is then saved on your computer.");
        S.Press("Record my sessions*");
        S.LookAll();
        dialogs.ToOpen.Enqueue(("session.k15log", file));
        S.Step("Later, press Play back a recording and pick the file.");
        S.Press("Play back a recording...");
        S.Until(() => S.DialogOpen, "the open window");
        S.Press("Open");
        S.Until(() => vm.Session.IsConnected && vm.CurrentPage == vm.Vehicle, "the playback", 60000);
        S.Step("Now use Klemme15 as if the car were connected. It answers what it answered that day.");
        S.Press("Run quick test");
        S.Speed = 3;
        S.Until(() => !vm.Vehicle.IsScanning && vm.Vehicle.HasScan, "the result", 90000);
        S.Speed = 1;
        S.Step("A recording contains the VIN. Send it only to people you trust. For a forum, share a snapshot.");
    }

    private void TrafficLogLesson()
    {
        Demo("E9x-325i");
        Go(vm.Log);
        S.Step("The Log page shows every request and every answer.");
        S.Run(1000);
        S.Step("If something doesn't work, do it once more, then come straight here.");
        S.Step("Press Save log. The VIN is taken out.");
        S.Press("Save log...");
        S.Until(() => S.DialogOpen, "the save window");
        S.Run(900);
        S.Press("Save");
        S.Step("Attach the file to an issue on GitHub, with your model and what you were doing.");
        S.Step("Pause holds the list still while you read it.");
        S.Click(S.Find<ToggleButton>(t => (t.Content as string) == "Pause")!);
    }

    // ------------------------------------------------------------ special cases

    private void BuyingCheck()
    {
        Demo("E70-30i");
        Go(vm.Faults);
        S.Step("Ask to plug in when you look at a used car. Run a quick test, then press Buying this car?");
        S.Press("Buying this car?");
        var purchase = vm.Faults.Purchase!;
        S.Step("Type what the odometer says.");
        S.Type("Odometer reading", "72000", 110);
        S.Step("Press Read the mileage from every module. Several modules keep their own count.");
        S.Press("Read the mileage from every module");
        S.Until(() => purchase.HasMileage, "the mileage");
        S.Step("If the odometer was wound back or the cluster was swapped, the figures don't add up, and it says so.");
        S.Look(S.Card(S.Find<TextBox>(t => t.Watermark?.ToString() == "Odometer reading")!));
        S.Step("It also flags safety faults, and fault memories that were cleared just before you came.");
        S.LookAll();
        S.ScrollBy(500, 2400);
        S.Step("Save the buyer's report to keep it or show the seller.");
        S.Hover(S.Find<Button>(b => (b.Content as string) == "Save buyer's report...")!);
    }

    private void Expert()
    {
        Demo("E9x-325i");
        Go(vm.Expert);
        S.Step("This page runs any BMW job by name. On a real car it needs your own BMW files.");
        S.Step("Type the module's file, like D_0012 for the engine computer, and press List jobs.");
        S.Hover(S.Find<Button>(b => (b.Content as string) == "List jobs")!);
        S.Step("Pick a job, add arguments if it needs them, and press Run job.");
        S.Hover(S.Find<Button>(b => (b.Content as string) == "Run job")!);
        S.Step("The results are listed below. Add to Live data graphs a number from them.");
        S.Step("A job that changes something asks first. Flashing, keys and mileage changes are never run.");
        S.Step("If you don't know what a job does, don't run it.");
    }

    private void CutOff()
    {
        Demo("E9x-325i");
        vm.Session.Journal.Begin(new RunningOperation
        {
            Kind = OperationKind.ServiceFunction, Title = "Learn the Valvetronic end stops", ModuleId = "E9x.DME",
            ModuleName = "engine computer (DME)", Started = DateTimeOffset.Now.AddMinutes(-3),
        });
        vm.Session.OperationCutOff();
        S.Idle(200);
        S.Step("If the cable comes out or the laptop dies during a job, don't panic.");
        S.Step("Plug back in and open Klemme15. It says which job was cut off and what to do.");
        S.Step("Do what it says. Connect a battery charger if you can.");
        S.Step("When that's done, press Dismiss.");
        S.Press("Dismiss");
        S.Step("To avoid it: charger on, laptop plugged in, and don't touch the cable during a job.");
    }

    // ------------------------------------------------------------ command line

    private void CommandLine()
    {
        var t = Terminal();
        S.Step("The klemme15 command is in the cli folder of every download. Try it on a demo car first.");
        S.Step("scan is the quick test. Name the car after it, as shown here.");
        t.Klemme15(S, "scan --demo --vehicle E46 --model 330i", lines: 40);
        S.Step("With a real car, leave out demo and name the cable's port instead.");
        t.Type(S, "klemme15 scan --vehicle E46 --port COM3");
        S.Step("test runs a guided test. This one checks the idle, and ends with the same verdict as the app.");
        t.Klemme15(S, "test idle-ac --demo --vehicle E9x --model 325i", lines: 60);
        S.Step("Every command and option is in the help.");
        t.Klemme15(S, "--help", lines: 28);
        S.Step("A command you mistype stops there. Nothing is sent to the car.");
    }

    private void CommandLineFiles()
    {
        var t = Terminal();
        S.Step("Add snapshot and a file name to a scan to save a file others can open.");
        t.Klemme15(S, "scan --demo --vehicle E9x --model 335i --snapshot before.k15 --note \"Low on power\"", lines: 4, skip: 26);
        S.Step("open shows a snapshot, yours or somebody else's.");
        t.Klemme15(S, "open before.k15", lines: 16);
        // The second snapshot: the same car after its faults were cleared.
        Demo("E9x-335i");
        vm.Vehicle.AskClearAllCommand.Execute(null);
        vm.Vehicle.ClearAllCommand.Execute(null);
        S.Idle(300);
        S.Quietly(() => vm.Session.BusyWith is null, "clearing");
        File.WriteAllBytes(System.IO.Path.Combine(Cli.Folder, "after.k15"), Snapshot("After the repair"));
        S.Step("diff compares two snapshots, the earlier one first.");
        t.Klemme15(S, "diff before.k15 after.k15", lines: 18);
        S.Step("record keeps the whole session, and replay plays it back without the car. A recording contains the VIN.");
        t.Klemme15(S, "scan --demo --vehicle E46 --model 330i --record drive.k15log", lines: 3, skip: 26);
        t.Klemme15(S, "scan --replay drive.k15log", lines: 10);
    }

    private void PhoneDashboard()
    {
        const int port = 8137;
        var server = Process.Start(Cli.Command($"serve --demo --vehicle E9x --model 335i --http {port} --interval 0.5"))!;
        _started.Add(server);
        var first = new List<string>();
        server.OutputDataReceived += (_, e) => { if (e.Data is { } l) lock (first) first.Add(l); };
        server.BeginOutputReadLine();
        server.ErrorDataReceived += (_, _) => { };
        server.BeginErrorReadLine();
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        S.Quietly(() =>
        {
            try { return http.GetStringAsync($"http://localhost:{port}/live.json").GetAwaiter().GetResult().Contains("coolant", StringComparison.Ordinal); }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return false; }
        }, "the dashboard's server", 30000);
        var page = Photograph($"http://localhost:{port}/", "dashboard.png");
        string[] said;
        lock (first) said = first.Take(14).Select(l => l.Replace($"{port}", "8080")).ToArray();
        var t = Terminal();
        S.Step("Run serve on a laptop or a Raspberry Pi that's plugged into the car. This one uses the demo car.");
        t.Type(S, "klemme15 serve --demo --vehicle E9x --model 335i");
        t.Print(S, said);
        S.Step("On Windows, other devices need permission first. Klemme15 shows the command that allows it.");
        S.Step("Connect the phone to the same network. In its browser, open the computer's address with :8080 at the end.");
        S.Slide(Slides.Picture(page));
        S.Step("The dashboard shows big gauges, a tile for every value, and the engine's faults on their own tab.");
        S.Step("It only reads. In the phone's menu, Add to Home Screen makes it open like an app.");
        S.Step("It has no password, so use it only on a network you trust.");
        S.Step("Stop it when you park. Reading keeps the car awake and drains the battery.");
    }

    /// <summary>A picture of a web page at a phone's size, taken with the browser on this computer.</summary>
    private static string Photograph(string url, string name, int width = 500, int height = 900)
    {
        string[] places = [Environment.GetEnvironmentVariable("KLEMME15_BROWSER") ?? "", "/usr/bin/google-chrome", "/usr/bin/chromium", @"C:\Program Files\Google\Chrome\Application\chrome.exe", @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"];
        var browser = places.FirstOrDefault(File.Exists) ?? throw new FileNotFoundException("no Chrome, Chromium or Edge to photograph the page with");
        var file = System.IO.Path.Combine(Cli.Folder, name);
        var profile = Directory.CreateDirectory(System.IO.Path.Combine(Cli.Folder, "browser")).FullName;
        using var p = Process.Start(new ProcessStartInfo(browser, $"--headless=new --no-sandbox --hide-scrollbars --user-data-dir=\"{profile}\" --window-size={width},{height} --force-device-scale-factor=2 --timeout=6000 --screenshot=\"{file}\" {url}") { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true })!;
        if (!p.WaitForExit(40000)) p.Kill(true);
        return File.Exists(file) ? file : throw new InvalidOperationException("the browser didn't take the picture");
    }
}

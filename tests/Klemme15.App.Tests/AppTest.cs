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

using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Headless;
using Klemme15.App.Services;
using Klemme15.App.ViewModels;
using Klemme15.Core;
using Klemme15.Data;

// The app keeps its language, units and folder in one place each, so its tests run one after another.
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]

namespace Klemme15.App.Tests;

/// <summary>Runs a test on the app's UI thread, with everything it saves in a throwaway folder.</summary>
public abstract class AppTest
{
    private static readonly VehicleDatabase Database = VehicleDatabase.Load();
    private static readonly HeadlessUnitTestSession Ui = HeadlessUnitTestSession.StartNew(typeof(AppTest));

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .With(Klemme15.App.Services.AppFonts.Options);

    /// <summary>Before anything else runs: no test may ever write in the real settings folder.</summary>
    [ModuleInitializer]
    internal static void UseThrowawayFolder() => NewFolder();

    private static string NewFolder()
    {
        var folder = Directory.CreateTempSubdirectory("klemme15-app-tests-").FullName;
        AppFolder.Use(folder);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { Directory.Delete(folder, recursive: true); } catch (Exception) { } };
        return folder;
    }

    protected AppTest()
    {
        NewFolder();
        DisplayUnits.System = UnitSystem.Metric;
        Tr.Use("en");
    }

    protected static Task OnUi(Func<Task> test) =>
        Ui.Dispatch(async () => { await test(); return true; }, CancellationToken.None);

    protected static async Task Until(Func<bool> condition, string what)
    {
        for (var i = 0; i < 1000; i++)
        {
            if (condition()) return;
            await Task.Delay(10);
        }
        Assert.Fail($"Still waiting after 10 seconds: {what}");
    }

    protected static VehicleFamily E9x => Database.FindVehicle("E9x")!;
    protected static VehicleModel Model => E9x.Models[0];

    /// <summary>
    /// The fault texts count as looked up already, as after the splash screen. Otherwise each window loads them in the background
    /// into the database all tests share, and can replace what a test put there while it runs.
    /// </summary>
    protected static MainViewModel Main(FakeDialogs? dialogs = null, AppSettings? settings = null) =>
        new(dialogs ?? new FakeDialogs(), settings ?? new AppSettings { Units = "Metric" }, Database, new StartupInfo { Official = new(null, null, null), Ports = [], EdiabasSearched = true });

    protected static async Task<FakeCar> Connect(MainViewModel main, FakeCar? car = null)
    {
        car ??= new FakeCar();
        main.Session.CreateBackend = (_, _, _, _) => car;
        await main.Session.ConnectAsync(new ConnectionSettings { VehicleId = E9x.Id, ModelId = Model.Id, Port = "COM99" }, E9x, Model, CancellationToken.None);
        await Task.Delay(20);
        return car;
    }
}

/// <summary>A car that answers what the test tells it to, with nothing plugged in.</summary>
public class FakeCar : IDiagnosticBackend, IConnectionWatch
{
    public static readonly LiveParameter Rpm = new() { Id = "rpm", Name = "Engine speed", Unit = "rpm", Source = "obd:0C" };
    public static readonly LiveParameter Coolant = new() { Id = "coolant", Name = "Coolant", Unit = "°C", Source = "obd:05" };
    public static readonly LiveParameter Voltage = new() { Id = "voltage", Name = "Battery voltage", Unit = "V", Source = "obd:42" };

    public Dictionary<string, double> Values { get; } = new() { ["rpm"] = 700, ["coolant"] = 90, ["voltage"] = 12.6 };

    /// <summary>When set, live values wait for it (a slow answer).</summary>
    public TaskCompletionSource? HoldLive { get; set; }
    public int LiveReads { get; private set; }
    public Func<EcuDefinition, IReadOnlyList<Fault>> Faults { get; set; } = _ => [];
    public Func<EcuDefinition, Task<EcuIdentity?>> Identify { get; set; } = e => Task.FromResult<EcuIdentity?>(e.IsEngine ? new EcuIdentity() : null);

    public event Action<string>? ConnectionLost;
    public void Unplug() => ConnectionLost?.Invoke("The cable was unplugged");

    public string Name => "Scripted car";
    public BackendCapabilities Capabilities => BackendCapabilities.Identify | BackendCapabilities.ReadFaults | BackendCapabilities.ClearFaults | BackendCapabilities.LiveData;
    public bool? IgnitionOn => true;
    public Task ConnectAsync(CancellationToken ct = default) => Task.CompletedTask;
    public Task<string?> ReadVinAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);
    public Task<EcuIdentity?> IdentifyAsync(EcuDefinition ecu, CancellationToken ct = default) => Identify(ecu);
    public Task<IReadOnlyList<Fault>> ReadFaultsAsync(EcuDefinition ecu, CancellationToken ct = default) => Task.FromResult(Faults(ecu));
    public Task ClearFaultsAsync(EcuDefinition ecu, CancellationToken ct = default) => Task.CompletedTask;
    /// <summary>Values the engine computer turns out not to have: offered until it has been asked once.</summary>
    public HashSet<string> NotReported { get; } = [];
    public IReadOnlyList<LiveParameter> GetLiveParameters(EcuDefinition ecu) =>
        [.. new[] { Rpm, Coolant, Voltage }.Where(p => LiveReads == 0 || !NotReported.Contains(p.Id))];

    public async Task<IReadOnlyList<LiveValue>> ReadLiveAsync(EcuDefinition ecu, IReadOnlyList<LiveParameter> parameters, CancellationToken ct = default)
    {
        LiveReads++;
        if (HoldLive is { } hold) await hold.Task;
        return parameters.Select(p => new LiveValue(p, Values.TryGetValue(p.Id, out var v) ? v : null, null, DateTimeOffset.Now)).ToList();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

public sealed class FakeDialogs : IDialogService
{
    public string? Saved { get; private set; }
    public OpenedText? Opens { get; set; }

    public Task<bool> SaveTextAsync(string title, string suggestedName, string extension, string content) { Saved = content; return Task.FromResult(true); }
    public Task<string?> PickFolderAsync(string title) => Task.FromResult<string?>(null);
    public async Task<string?> OpenTextAsync(string title, string description, IReadOnlyList<string> patterns) => (await OpenTextFileAsync(title, description, patterns))?.Text;
    public Task<OpenedText?> OpenTextFileAsync(string title, string description, IReadOnlyList<string> patterns) => Task.FromResult(Opens);
    public string? Opened { get; private set; }
    public Task OpenUrlAsync(string url) { Opened = url; return Task.CompletedTask; }
    public Task ShowAboutAsync(string version) => Task.CompletedTask;
    public bool Answer { get; set; } = true;
    public int Questions { get; private set; }
    public Task<bool> ConfirmAsync(string title, string message, string confirm) { Questions++; return Task.FromResult(Answer); }
    public Task<bool> CopyTextAsync(string text) => Task.FromResult(true);
    public Task<string?> SaveBytesAsync(string title, string suggestedName, string extension, string description, byte[] content) => Task.FromResult<string?>(suggestedName);
    public Task<(byte[] Data, string Name)?> OpenBytesAsync(string title, string description, IReadOnlyList<string> patterns) => Task.FromResult<(byte[] Data, string Name)?>(null);
}

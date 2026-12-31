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

using System.Collections.Specialized;
using System.Globalization;
using Klemme15.App.Services;
using Klemme15.App.ViewModels;
using Klemme15.Core;

namespace Klemme15.App.Tests;

public class PageTests : AppTest
{
    // ---------------------------------------------------------------- settings

    [Fact]
    public Task OnAnE46TheEngineIsAskedBeforeTheBatteryIsRead() => OnUi(async () =>
    {
        // The battery comes over OBD-II, whose slow wake-up used to be cut off halfway before every quick test (issue #52).
        var main = Main();
        main.Garage.SelectModel("E46-330i");
        main.Garage.OpenDemoCommand.Execute(null);
        await Until(() => main.Session.IsConnected && main.Session.BusyWith is null, "the demo car");
        main.Vehicle.RunCommand.Execute(null);
        await Until(() => main.Vehicle.HasScan && !main.Vehicle.IsScanning && main.Session.BusyWith is null, "the quick test");
        Assert.NotNull(main.Session.LastScan!.BatteryVoltage);
        var log = main.Session.Log.Export();
        Assert.InRange(log.IndexOf("TX 12 04 00 16", StringComparison.Ordinal), 0, log.IndexOf("Line 10400", StringComparison.Ordinal));
    });

    [Fact]
    public void TheMainFolderOfABmwProgramLeadsToItsEcuFolder()
    {
        var root = Directory.CreateTempSubdirectory("k15-ecu").FullName;
        try
        {
            var ecu = Directory.CreateDirectory(Path.Combine(root, "EDIABAS", "Ecu")).FullName;
            Assert.Equal(root, EdiabasLocator.EcuFolderIn(root));   // nothing in it yet
            File.WriteAllText(Path.Combine(ecu, "D_MOTOR.prg"), "");
            Assert.Equal(ecu, EdiabasLocator.EcuFolderIn(root));
            Assert.Equal(ecu, EdiabasLocator.EcuFolderIn(ecu));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void SettingsSurviveADamagedFile()
    {
        var settings = new AppSettings { Theme = "Light" };
        settings.LiveFormulas.Add(new AppSettings.LiveFormula { Name = "AFR", Unit = "", Expression = "1" });
        settings.Save();
        settings.Save();
        var file = AppFolder.In("settings.json");
        File.WriteAllText(file, File.ReadAllText(file)[..60]);   // the computer lost power halfway through writing it

        var loaded = AppSettings.Load();
        Assert.Equal("Light", loaded.Theme);
        Assert.Single(loaded.LiveFormulas);
    }

    [Fact]
    public Task SettingsWithEntriesLeftHalfEmptyStillOpenTheLivePage() => OnUi(async () =>
    {
        Directory.CreateDirectory(AppFolder.In());
        File.WriteAllText(AppFolder.In("settings.json"), """
            { "LiveFormulas": [{ "Name": "AFR", "Expression": null }],
              "LiveFavorites": [{ "Id": "x", "Name": "x", "Source": null }],
              "LivePresets": [{ "Name": null }, { "Name": "Idle", "Sources": null }] }
            """);
        var main = Main(settings: AppSettings.Load());
        await Connect(main);
        Assert.Equal(3, main.Live.Parameters.Count);
        foreach (var name in main.Live.PresetNames) main.Live.Preset = name;
    });

    [Fact]
    public Task AValueTheEngineComputerDoesNotHaveLeavesTheList() => OnUi(async () =>
    {
        var main = Main();
        var car = new FakeCar();
        car.NotReported.Add("voltage");
        car.Values.Remove("voltage");   // not reported, so it stays empty
        car.Values.Remove("coolant");   // empty for now, but the car does have it
        await Connect(main, car);
        Assert.Equal(3, main.Live.Parameters.Count);
        main.Live.StartCommand.Execute(null);
        await Until(() => main.Live.Parameters.Count == 2, "the empty value to leave the list");
        Assert.Equal(["rpm", "coolant"], main.Live.Parameters.Select(p => p.Parameter.Id));
        main.Live.Stop();
        await Until(() => !main.Live.IsRunning, "live data to stop");
    });

    // ---------------------------------------------------------------- traffic log

    [Fact]
    public Task ASavedTrafficLogHasNoVin() => OnUi(async () =>
    {
        var dialogs = new FakeDialogs();
        var main = Main(dialogs);
        const string vin = "WBAVB13586PT12345";   // made up
        main.Session.Log.Add(TrafficDirection.Rx, [0x5A, 0x90, .. System.Text.Encoding.ASCII.GetBytes(vin)]);
        main.Session.Log.Note($"VIN {vin}");
        main.Log.SaveCommand.Execute(null);
        await Until(() => dialogs.Saved is not null, "the log to be saved");
        Assert.Contains("[VIN removed]", dialogs.Saved);
        Assert.DoesNotContain(vin, dialogs.Saved);
        Assert.DoesNotContain("57 42 41 56 42", dialogs.Saved);
    });

    // ---------------------------------------------------------------- live data

    [Fact]
    public Task ARecordingCarriesOnWithNewValuesAfterReconnecting() => OnUi(async () =>
    {
        var dialogs = new FakeDialogs();
        var main = Main(dialogs);
        var first = await Connect(main);
        main.Live.RecordCommand.Execute(null);
        main.Live.StartCommand.Execute(null);
        await Until(() => first.LiveReads > 3, "the first values");
        first.Unplug();
        await Until(() => !main.Live.IsRunning && !main.Session.IsConnected, "live data to stop");

        var second = new FakeCar { Values = { ["rpm"] = 2345 } };
        await Connect(main, second);
        main.Live.StartCommand.Execute(null);
        await Until(() => second.LiveReads > 3, "values after reconnecting");
        main.Live.Stop();
        await Until(() => !main.Live.IsRunning, "live data to stop");
        main.Live.SaveRecordingCommand.Execute(null);
        await Until(() => dialogs.Saved is not null, "the file");

        // A saved recording can still be looked at, until a new one starts.
        await Until(() => !main.Live.IsRecording, "the recording to be saved");
        main.Live.AnalyseCommand.Execute(null);
        Assert.Same(main.Analyse, main.CurrentPage);
        Assert.True(main.Analyse.HasData);

        var rpm = DataLog.Parse(dialogs.Saved!).Channel("Engine speed")!;
        Assert.Equal(700, rpm.Samples[0]);
        Assert.Equal(2345, rpm.Samples[^1]);
    });

    [Fact]
    public Task SwitchingUnitsConvertsValuesAlreadyOnTheLivePage() => OnUi(async () =>
    {
        var main = Main();
        var car = await Connect(main);
        main.Live.StartCommand.Execute(null);
        await Until(() => car.LiveReads > 3, "values");
        main.Live.Stop();
        await Until(() => !main.Live.IsRunning, "live data to stop");
        var coolant = main.Live.Parameters.Single(p => p.Parameter.Id == "coolant");
        Assert.Equal("90", coolant.Value);
        var told = new List<string?>();
        coolant.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        main.Garage.UsUnits = true;

        Assert.Equal("194", coolant.Value);
        Assert.Equal("°F", coolant.Unit);
        Assert.All(coolant.Points, p => Assert.Equal(194, p, 3));
        Assert.Contains("194", coolant.Range);
        Assert.Contains(nameof(coolant.Unit), told);
    });

    // ---------------------------------------------------------------- after the cable comes off

    [Fact]
    public Task ALateBatteryReadingIsntShownForACarThatsGone() => OnUi(async () =>
    {
        var main = Main();
        var car = new FakeCar { HoldLive = new TaskCompletionSource(), Values = { ["voltage"] = 11.2 } };
        await Connect(main, car);
        main.Vehicle.RunCommand.Execute(null);
        await Until(() => car.LiveReads > 0, "the battery check");
        car.Unplug();
        await Until(() => !main.Session.IsConnected, "the disconnect");
        car.HoldLive.SetResult();
        await Until(() => !main.Vehicle.IsScanning, "the quick test to stop");

        Assert.Null(main.Session.Voltage);
        Assert.Null(main.Vehicle.Warning);
    });

    [Fact]
    public Task AFaultsPageErrorGoesWithTheCarItWasAbout() => OnUi(async () =>
    {
        var main = Main();
        await Connect(main);
        main.Faults.Error = "Engine computer didn't answer";
        await Connect(main);
        Assert.Null(main.Faults.Error);
    });

    [Fact]
    public Task TheCablesPortIsFreeAgainAfterDisconnecting() => OnUi(async () =>
    {
        var main = Main();
        await Connect(main);
        Assert.Equal("COM99", main.Session.Port);
        await main.Session.DisconnectAsync();
        Assert.Null(main.Session.Port);
    });

    [Fact]
    public Task ACableLostWhileConnectingDoesntOpenTheCarPage() => OnUi(async () =>
    {
        var main = Main();
        var answer = new TaskCompletionSource<EcuIdentity?>();
        var asked = false;
        var car = new FakeCar { Identify = _ => { asked = true; return answer.Task; } };
        main.Session.CreateBackend = (_, _, _, _) => car;
        main.Garage.NetworkAddress = "tcp://127.0.0.1:9";
        main.Garage.ConnectCarCommand.Execute(null);
        await Until(() => asked, "the engine computer to be asked");
        car.Unplug();
        await Until(() => !main.Session.IsConnected, "the disconnect");
        answer.SetResult(null);
        await Until(() => main.Garage.ConnectCarCommand.CanExecute(null), "connecting to end");

        Assert.Same(main.Garage, main.CurrentPage);
        Assert.True(main.Garage.HasError);
    });

    // ---------------------------------------------------------------- garage

    [Fact]
    public Task RefreshingPortsDoesntBringBackAClearedNetworkAddress() => OnUi(() =>
    {
        var main = Main(settings: new AppSettings { Port = "tcp://192.168.4.1:35000" });
        Assert.True(main.Garage.UsesNetwork);
        main.Garage.NetworkAddress = "";
        main.Garage.RefreshPortsCommand.Execute(null);
        Assert.False(main.Garage.UsesNetwork);
        return Task.CompletedTask;
    });

    // ---------------------------------------------------------------- readings

    [Fact]
    public Task ReadAllStopsWhenAnotherModuleIsPicked() => OnUi(async () =>
    {
        var main = Main();
        await main.Session.ConnectAsync(new ConnectionSettings { VehicleId = E9x.Id, ModelId = Model.Id, Demo = true }, E9x, Model, CancellationToken.None);
        main.Readings.OnShown();
        await Until(() => main.Readings.ReadAllCommand.CanExecute(null), "the list of readings");
        var other = main.Readings.Modules.First(m => !m.IsSelected);
        main.Readings.ReadAllCommand.Execute(null);
        Assert.Equal("Readings", main.Session.BusyWith);
        other.SelectCommand!.Execute(null);
        await Until(() => main.Session.BusyWith is null, "the cable to be let go");
        await Until(() => !main.Readings.IsLoading, "the other module's list");
        await Task.Delay(100);

        Assert.Equal(other.Name, main.Readings.ModuleTitle);
        Assert.DoesNotContain("Stopped", main.Readings.Status);
        Assert.DoesNotContain("Read ", main.Readings.Status);
    });

    // ---------------------------------------------------------------- Ghost Hunter

    [Fact]
    public Task CheckingWhatTheCarReportsKeepsTheConditionsBeingWritten() => OnUi(async () =>
    {
        var main = Main();
        await Connect(main);
        main.Ghost.ProbeCommand.Execute(null);
        await Until(() => main.Ghost.Signals.Count == 3, "the values");
        var row = main.Ghost.NewConditions[0];
        // What a combo box does: it lets go of its choice when the list is emptied.
        main.Ghost.Signals.CollectionChanged += (_, e) => { if (e.Action == NotifyCollectionChangedAction.Reset) row.Signal = null; };
        row.Signal = main.Ghost.Signals.Single(s => s.Id == "coolant");
        row.Threshold = "105";

        main.Ghost.ProbeCommand.Execute(null);
        await Until(() => main.Ghost.ProbeCommand.CanExecute(null), "the check");
        Assert.Equal("coolant", row.Signal?.Id);
    });

    [Theory]
    [InlineData("en-US", "1500", 1500)]
    [InlineData("en-US", "1,500", 1500)]
    [InlineData("en-US", "11.5", 11.5)]
    [InlineData("en-US", "11,5", 11.5)]
    [InlineData("en-US", "0,975", 0.975)]
    [InlineData("en-US", "1.025", 1.025)]
    [InlineData("de-DE", "1.500", 1500)]
    [InlineData("de-DE", "1.500,5", 1500.5)]
    [InlineData("de-DE", "11,5", 11.5)]
    [InlineData("de-DE", "11.5", 11.5)]
    [InlineData("de-DE", "1,025", 1.025)]
    [InlineData("de-DE", "0.975", 0.975)]
    [InlineData("de-DE", "-3,5", -3.5)]
    public void NumbersAreReadTheWayTheyAreWrittenHere(string culture, string typed, double expected)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        try
        {
            Assert.True(TriggerViewModel.TryNumber(typed, out var value));
            Assert.Equal(expected, value, 6);
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    // ---------------------------------------------------------------- tests page

    [Fact]
    public Task ASymptomPlanShowsWhatTheQuickTestFound() => OnUi(async () =>
    {
        var main = Main();
        await main.Session.ConnectAsync(new ConnectionSettings { VehicleId = E9x.Id, ModelId = Model.Id, Demo = true }, E9x, Model, CancellationToken.None);
        main.Vehicle.RunCommand.Execute(null);
        await Until(() => main.Vehicle is { HasScan: true, IsScanning: false }, "the quick test");
        var scan = main.Session.LastScan!;
        var item = main.Tests.Symptoms.First(s => { s.SelectCommand!.Execute(null); return main.Tests.Plan!.HasReported; });

        main.Session.PublishScan(null);
        item.SelectCommand!.Execute(null);
        Assert.False(main.Tests.Plan!.HasReported);
        main.Session.PublishScan(scan);   // the plan's first step: run the quick test, then come back
        Assert.True(main.Tests.Plan!.HasReported);
        Assert.True(item.IsSelected);
    });

    [Fact]
    public Task ConnectingDoesntCloseTheGuideBeingRead() => OnUi(async () =>
    {
        var main = Main();
        main.Tests.Guides[0].SelectCommand!.Execute(null);
        await Connect(main);
        Assert.True(main.Tests.ShowingGuide);
        Assert.Equal(main.Tests.Guides[0].Title, main.Tests.Guide!.Title);
    });

    [Fact]
    public Task ARunningTestStopsWhenTheCableComesOff() => OnUi(async () =>
    {
        var main = Main();
        var car = await Connect(main);
        main.Tests.StartCommand.Execute(null);
        await Until(() => car.LiveReads > 2, "the test to measure");
        car.Unplug();
        await Until(() => !main.Session.IsConnected, "the disconnect");
        await Until(() => !main.Tests.IsRunning, "the test to stop");
    });

    // ---------------------------------------------------------------- closing the app

    [Fact]
    public Task ClosingTheAppSavesTheCaptureThatWasRunning() => OnUi(async () =>
    {
        var main = Main();
        await Connect(main);
        main.Session.PublishScan(new VehicleScanResult { Started = DateTimeOffset.Now, Backend = "Scripted car", Ecus = [] });
        main.Ghost.ProbeCommand.Execute(null);
        await Until(() => main.Ghost.Signals.Count == 3, "the values");
        var row = main.Ghost.NewConditions[0];
        row.Signal = main.Ghost.Signals.Single(s => s.Id == "coolant");
        row.Threshold = "80";
        row.Hold = "0";
        main.Ghost.SaveRuleCommand.Execute(null);
        Assert.Equal("", main.Ghost.BuilderError);
        main.Ghost.StartCommand.Execute(null);
        await Until(() => main.Ghost.HasBanner, "the rule to fire");

        main.Shutdown();   // the program ends right after this
        Assert.Single(Directory.GetFiles(TriggerViewModel.CapturesFolder, "*.k15"));
    });

    // ---------------------------------------------------------------- telling us how it went

    [Fact]
    public Task TellingUsHowItWentFillsInTheFormWithoutTheVin() => OnUi(async () =>
    {
        var dialogs = new FakeDialogs();
        var main = Main(dialogs);
        await Connect(main, new FakeCar());
        Assert.False(main.Vehicle.CanTellUs);   // nothing to tell before a quick test
        var engine = E9x.Modules.First(m => m.IsEngine);
        var other = E9x.Modules.First(m => !m.IsEngine);
        const string vin = "WBA00000000000000";
        main.Session.PublishScan(new VehicleScanResult
        {
            Started = DateTimeOffset.Now, Backend = "test", Vin = vin, Chassis = "E90", Elapsed = TimeSpan.FromSeconds(12),
            Ecus =
            [
                new EcuScanResult { Ecu = engine, Status = EcuScanStatus.Faults, Identity = new EcuIdentity { PartNumber = "7565300", Raw = new Dictionary<string, string> { ["vin"] = vin } }, Faults = [new Fault { EcuId = engine.Id, Code = "2A82", Source = FaultSource.Bmw }] },
                new EcuScanResult { Ecu = other, Status = EcuScanStatus.NoResponse },
            ],
        });
        await Until(() => main.Vehicle.CanTellUs, "the button");
        main.Vehicle.TellUsCommand.Execute(null);
        await Until(() => dialogs.Opened is not null, "the form");
        var form = Uri.UnescapeDataString(dialogs.Opened!);
        Assert.Contains("template=beta-report.yml", form);
        Assert.Contains("1 of 2 modules answered in 12 s.", form);
        Assert.Contains($"Entries stored: {engine.Name} 1", form);
        Assert.Contains("part 7565300", form);
        Assert.Contains("EDIABAS mode off", form);
        Assert.DoesNotContain(vin, form);
        Assert.DoesNotContain(vin[^7..], form);
        Assert.DoesNotContain("2A82", form);
    });

    // ---------------------------------------------------------------- opening files

    [Theory]
    [InlineData("utf-8")]
    [InlineData("utf-16")]
    [InlineData("iso-8859-1")]
    public void AFilesTextReadsRightWhateverWroteIt(string encoding)
    {
        const string text = "time,\"Kühlmittel (°C)\"\n0,90\n";
        var e = System.Text.Encoding.GetEncoding(encoding);
        Assert.Equal(text, OpenedText.Decode([.. encoding == "utf-16" ? e.GetPreamble() : [], .. e.GetBytes(text)]));
    }
}

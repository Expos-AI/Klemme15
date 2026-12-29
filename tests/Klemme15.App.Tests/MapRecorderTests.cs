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

using Klemme15.App.ViewModels;
using Klemme15.Core;

namespace Klemme15.App.Tests;

public class MapRecorderTests : AppTest
{
    /// <summary>The E91 318i of issue #41: an MEV9N46L that says so with its variant index.</summary>
    private sealed class Mev9Car : FakeCar, IRawRequests
    {
        public List<byte[]> Sent { get; } = [];
        public bool Silent { get; set; }
        public Mev9Car() => Identify = e => Task.FromResult<EcuIdentity?>(e.IsEngine
            ? new EcuIdentity { PartNumber = "7565300", Raw = new Dictionary<string, string> { ["variantIndex"] = "11" } } : null);

        public Task<byte[]?> RequestAsync(EcuDefinition ecu, byte[] request, CancellationToken ct = default)
        {
            Sent.Add(request);
            return Task.FromResult<byte[]?>(Silent ? null : Convert.ToHexString(request) switch
            {
                "2155" => [0x61, 0x55, 0x55],
                "2150" => [0x61, 0x50, 0x10, 0xF7],
                "2151" => [0x61, 0x51, 0x6D],
                _ => [0x7F, request[0], 0x12],
            });
        }
    }

    /// <summary>In place of the fault database an owner downloads: knows which index is whose.</summary>
    private sealed class Versions : IOfficialFaultSource
    {
        public string Name => "test";
        public bool HasVariant(string variant) => variant is "mev9n46l" or "mev17n46";
        public OfficialEntry? Lookup(string variant, int code) => null;
        public IReadOnlyCollection<string> EnginesOf(string variant) => [];
        public IReadOnlyCollection<string> PartNumbersOf(string variant) => [];
        public IReadOnlyCollection<int> IndexesOf(string variant) => variant == "mev9n46l" ? [0x11] : [1];
    }

    private static async Task WithVersions(MainViewModel main, Func<Task> test)
    {
        var before = main.Session.Database.OfficialSources.ToList();
        main.Session.Database.SetOfficialSources([new Versions()]);
        try { await test(); }
        finally { main.Session.Database.SetOfficialSources(before); }
    }

    [Fact]
    public Task AnEngineComputerWithAMapShowsItsValuesByItself() => OnUi(async () =>
    {
        var main = Main();
        await WithVersions(main, async () =>
        {
            await Connect(main, new Mev9Car());
            await Until(() => main.Readings.Groups.Count > 0, "the mapped readings");
            Assert.True(main.Readings.ShowsModule);
            Assert.Contains("MEV9N46L", main.Readings.VariantText);
            var group = Assert.Single(main.Readings.Groups);
            Assert.Contains("experimental", group.Name);
            Assert.All(group.Items, i => Assert.Contains("E91 318i", i.Note));

            main.Readings.ReadAllCommand.Execute(null);
            await Until(() => group.Items.All(i => i.HasValues), "the values");
            var coolant = group.Items.Single(i => i.Title == "Coolant temperature").Values.Single();
            Assert.Equal(15.75, coolant.Value.Number);

            // Added to Live data and read there.
            coolant.PinCommand.Execute(null);
            await Until(() => main.Session.BusyWith is null, "the cable");
            main.Live.OnShown();
            Assert.Null(main.Session.Measurements);   // the guided tests still have no BMW values here
        });
    });

    [Fact]
    public Task WithoutTheVersionNothingIsGuessed() => OnUi(async () =>
    {
        var main = Main();
        await Connect(main, new Mev9Car());   // no fault database: the module's version can't be settled
        main.Readings.OnShown();
        Assert.False(main.Readings.Available);
        Assert.True(main.Readings.ShowsUnavailable);
        Assert.True(main.Readings.Recorder.IsOffered);
    });

    [Fact]
    public Task ARecordingIsKeptSavedAndShared() => OnUi(async () =>
    {
        var dialogs = new FakeDialogs();
        var main = Main(dialogs);
        var car = await Connect(main, new Mev9Car()) as Mev9Car;
        var recorder = main.Readings.Recorder;
        recorder.OpenCommand.Execute(null);
        Assert.True(recorder.IsOpen);
        Assert.False(main.Readings.ShowsUnavailable);
        recorder.Length = TimeSpan.FromSeconds(30);
        recorder.StartCommand.Execute(null);
        Assert.Equal(MapRecorderViewModel.BusId, main.Session.BusyWith);
        Assert.False(main.Readings.ReadAllCommand.CanExecute(null));   // nothing else talks to the car meanwhile
        await Until(() => recorder.IsRecording && recorder.Now.Length > 0, "the first round");
        main.CurrentPage = main.Garage;                                // it goes on when another page is opened
        Assert.True(recorder.IsRunning);
        Assert.True(main.HasCableBusy);
        Assert.Single(Directory.GetFiles(MapRecorderViewModel.Folder));

        recorder.StopCommand.Execute(null);
        await Until(() => recorder.IsDone, "the end");
        Assert.Null(main.Session.BusyWith);
        Assert.True(recorder.CanShare);
        recorder.ShareCommand.Execute(null);
        await Until(() => dialogs.Opened is not null, "the form");
        Assert.StartsWith("# Klemme15 ", dialogs.Saved);
        Assert.Contains("615555", dialogs.Saved);
        Assert.Contains("template=engine-recording.yml", dialogs.Opened);
        Assert.Contains("7565300", dialogs.Opened);
        Assert.Empty(Directory.GetFiles(MapRecorderViewModel.Folder));  // the safety copy goes once it's saved
        Assert.All(car!.Sent, r => Assert.Equal(0x21, r[0]));
    });

    [Fact]
    public Task ARecordingThatWasNeverSavedIsOfferedBack() => OnUi(async () =>
    {
        var dialogs = new FakeDialogs();
        Directory.CreateDirectory(MapRecorderViewModel.Folder);
        var file = Path.Combine(MapRecorderViewModel.Folder, "unsaved-explore-E9x-DME-20260101-0700.csv");
        File.WriteAllText(file, "# from yesterday");
        var main = Main(dialogs);
        await Connect(main, new Mev9Car());
        var recorder = main.Readings.Recorder;
        recorder.OpenCommand.Execute(null);
        Assert.True(recorder.HasLeftover);
        recorder.SaveLeftoverCommand.Execute(null);
        await Until(() => !recorder.HasLeftover, "saving it");
        Assert.Equal("# from yesterday", dialogs.Saved);
        Assert.False(File.Exists(file));
    });

    [Fact]
    public Task ADemoRecordingCanBeTriedButNotShared() => OnUi(async () =>
    {
        var main = Main();
        await main.Session.ConnectAsync(new ConnectionSettings { VehicleId = E9x.Id, ModelId = Model.Id, Demo = true }, E9x, Model, CancellationToken.None);
        var recorder = main.Readings.Recorder;
        recorder.OpenCommand.Execute(null);
        recorder.Length = TimeSpan.FromSeconds(1);
        recorder.StartCommand.Execute(null);
        await Until(() => recorder.IsDone, "the demo recording");
        Assert.True(recorder.HasRecording);
        Assert.False(recorder.CanShare);
        Assert.False(Directory.Exists(MapRecorderViewModel.Folder));
    });

    [Fact]
    public Task UnpluggingEndsItAndKeepsWhatWasRecorded() => OnUi(async () =>
    {
        var main = Main();
        var car = await Connect(main, new Mev9Car());
        var recorder = main.Readings.Recorder;
        recorder.OpenCommand.Execute(null);
        recorder.StartCommand.Execute(null);
        await Until(() => recorder.IsRecording && recorder.Now.Length > 0, "the first round");
        car.Unplug();
        await Until(() => !recorder.IsRunning, "the end");
        Assert.True(recorder.HasRecording);
        Assert.Null(main.Session.BusyWith);
        Assert.False(recorder.CanStart);
    });
}

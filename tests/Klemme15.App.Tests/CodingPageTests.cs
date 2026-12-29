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
using Klemme15.App.Views;
using Klemme15.Core;

namespace Klemme15.App.Tests;

/// <summary>The Coding page in the real window: its drop-downs write back to the page, which a test without them misses.</summary>
public class CodingPageTests : AppTest
{
    private static async Task DemoCar(MainViewModel main)
    {
        main.Garage.SelectModel("E9x-325i");
        main.Garage.OpenDemoCommand.Execute(null);
        await Until(() => main.Session.IsConnected && main.Session.BusyWith is null, "the demo car");
        main.Vehicle.RunCommand.Execute(null);
        await Until(() => main.Vehicle.HasScan && !main.Vehicle.IsScanning && main.Session.BusyWith is null, "the quick test");
    }

    [Fact]
    public Task TheReadingMadeBeforeAChangeOutlastsReconnecting() => OnUi(async () =>
    {
        var main = Main();
        var window = new MainWindow { DataContext = main };
        window.Show();
        await DemoCar(main);
        main.CurrentPage = main.Coding;
        main.Coding.Modules.First(m => m.Ecu.Id.EndsWith(".FRM", StringComparison.Ordinal)).SelectCommand.Execute(null);
        await Task.Delay(50);
        var option = main.Coding.LearnOptions[0];
        main.Coding.LearnOption = option;
        main.Coding.LearnTurnedOn = false;
        Assert.False(main.Coding.LearnAfterCommand.CanExecute(null));

        main.Coding.LearnBeforeCommand.Execute(null);
        await Until(() => main.Coding.LearnAfterCommand.CanExecute(null), "Read after to be offered");
        Assert.Contains("switch it off", main.Coding.LearnStatus);

        // Only one program can use the cable: the owner disconnects, uses the other tool and connects again.
        await main.Session.DisconnectAsync();
        await Task.Delay(50);
        Assert.False(main.Coding.LearnAfterCommand.CanExecute(null));
        await DemoCar(main);
        main.Coding.Modules.First(m => m.Ecu.Id.EndsWith(".FRM", StringComparison.Ordinal)).SelectCommand.Execute(null);
        await Task.Delay(50);
        Assert.Same(option, main.Coding.LearnOption);
        Assert.True(main.Coding.LearnTurnedOff);
        Assert.True(main.Coding.LearnAfterCommand.CanExecute(null));

        main.Coding.LearnAfterCommand.Execute(null);
        await Until(() => main.Session.BusyWith is null && !main.Coding.LearnStatus.Contains("Looking for", StringComparison.Ordinal), "the second reading");
        Assert.False(main.Coding.LearnSaveCommand.CanExecute(null));   // the demo car's coding didn't change, so there's nothing to learn

        // Another option starts over.
        main.Coding.LearnOption = main.Coding.LearnOptions[1];
        Assert.False(main.Coding.LearnAfterCommand.CanExecute(null));
        window.Close();
    });

    /// <summary>Reports the last address and answers right after it, on the UI thread, as the real connection does.</summary>
    private sealed class AskedCar : FakeCar, IModuleDiscovery
    {
        public async Task<IReadOnlyList<DiscoveredModule>> DiscoverAsync(IReadOnlyList<byte> addresses, IProgress<int>? progress = null, CancellationToken ct = default)
        {
            await Task.Delay(1, ct);
            progress?.Report(addresses.Count);
            return [];
        }
    }

    [Fact]
    public Task FindOtherModulesEndsWithItsResult() => OnUi(async () =>
    {
        var main = Main();
        await Connect(main, new AskedCar());
        main.Vehicle.DiscoverCommand.Execute(null);
        await Until(() => main.Session.BusyWith is null && main.Vehicle.DiscoverCommand.CanExecute(null), "the search");
        await Task.Delay(50);   // a late progress message would arrive now
        Assert.Equal(Klemme15.App.Services.Tr.Get("vehicle.discover.none"), main.Vehicle.Discovery);
    });

    [Fact]
    public Task ProgressIsNeverShownAfterTheResultItLeadsUpTo() => OnUi(async () =>
    {
        var text = "";
        IProgress<int> progress = new UiProgress<int>(n => text = $"{n} of 2");
        progress.Report(2);
        text = "Done";
        await Task.Delay(20);
        Assert.Equal("Done", text);
    });
}

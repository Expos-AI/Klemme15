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

using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Klemme15.App.Services;
using Klemme15.App.ViewModels;
using Klemme15.App.Views;
using Klemme15.Core;
using Klemme15.Data;
using Xunit;

namespace Klemme15.App.Tests;

/// <summary>Changing the language while the app runs.</summary>
public class LanguageTests : AppTest
{
    private static void Pick(MainViewModel main, string code) =>
        main.Garage.Language = main.Garage.LanguageOptions.Single(o => o.Code == code);

    private static void BackToEnglish() { Tr.Use("en"); DbText.Use("en"); }

    [Fact]
    public Task ANewWindowInTheNewLanguageTakesTheOldOnesPlace() => OnUi(async () =>
    {
        var settings = new AppSettings { Units = "Metric", Language = "en", AcceptedNotice = NoticeText.Version, CheckUpdatesOnStart = false };
        using var desktop = new ClassicDesktopStyleApplicationLifetime();
        try
        {
            App.OpenMainWindow(desktop, settings, database: null);
            var first = desktop.MainWindow!;
            first.Width = 1111;
            first.Height = 777;
            await Task.Delay(50);
            var closed = false;
            first.Closed += (_, _) => closed = true;

            foreach (var code in new[] { "de", "en", "de" })
            {
                var old = desktop.MainWindow!;
                Pick((MainViewModel)old.DataContext!, code);
                await Until(() => desktop.MainWindow != old && !old.IsVisible, $"the window in {code}");
                Assert.Equal(code, Tr.Language);
                Assert.Equal(code, DbText.Language);
            }

            var window = desktop.MainWindow!;
            var main = (MainViewModel)window.DataContext!;
            Assert.True(closed);
            Assert.True(window.IsVisible);
            Assert.Equal((1111, 777), ((int)window.ClientSize.Width, (int)window.ClientSize.Height));
            Assert.Same(main.Garage, main.CurrentPage);
            Assert.Equal("de", main.Garage.Language!.Code);
            Assert.False(main.Garage.HasLanguageNote);
            Assert.Equal("Kein Auto verbunden", main.CarTitle);
            window.Close();
        }
        finally { BackToEnglish(); }
    });

    [Fact]
    public Task AConnectedCarIsOnlyDisconnectedAfterAsking() => OnUi(async () =>
    {
        var dialogs = new FakeDialogs { Answer = false };
        var main = Main(dialogs);
        main.Garage.SwitchLanguage = main.ConfirmLanguageSwitchAsync;
        await Connect(main);
        Pick(main, "de");
        await Until(() => dialogs.Questions == 1, "the question");
        Assert.True(main.Session.IsConnected);
        Assert.True(main.Garage.HasLanguageNote);   // "the next time it starts"
        Assert.Equal("de", main.Settings.Language);

        dialogs.Answer = true;
        Assert.True(await main.ConfirmLanguageSwitchAsync());
    });

    [Fact]
    public Task AJobUsingTheCableIsNeverCutOffForIt() => OnUi(async () =>
    {
        var dialogs = new FakeDialogs();
        var main = Main(dialogs);
        await Connect(main);
        using (main.Session.ClaimBus("The quick test"))
            Assert.False(await main.ConfirmLanguageSwitchAsync());
        Assert.Equal(0, dialogs.Questions);
        Assert.True(main.Session.IsConnected);
    });

    [Fact]
    public Task WithNothingToLoseItDoesntAsk() => OnUi(async () =>
    {
        var dialogs = new FakeDialogs();
        Assert.True(await Main(dialogs).ConfirmLanguageSwitchAsync());
        Assert.Equal(0, dialogs.Questions);
    });

    [Fact]
    public void NormalValuesFollowTheLanguage()
    {
        try
        {
            DbText.Use("en");
            var english = NormalValues.For(FakeCar.Coolant, "N52")[0].When;
            DbText.Use("de");
            Assert.NotEqual(english, NormalValues.For(FakeCar.Coolant, "N52")[0].When);
        }
        finally { BackToEnglish(); }
    }
}

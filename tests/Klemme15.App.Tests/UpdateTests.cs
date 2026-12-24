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

using Klemme15.App.Services;
using Klemme15.App.ViewModels;
using Klemme15.Data;
using Xunit;

namespace Klemme15.App.Tests;

/// <summary>The banner that offers a new version, downloads it and restarts into it.</summary>
public class UpdateTests : AppTest
{
    private static readonly AvailableUpdate Newer = UpdateCheck.FromJson("{\"tag\": \"v99.0.0\"}", new Version(0, 1, 0))!;

    private static string Folder()
    {
        var folder = Directory.CreateTempSubdirectory("klemme15-update-app-").FullName;
        File.WriteAllText(Path.Combine(folder, OperatingSystem.IsWindows() ? "Klemme15.exe" : "Klemme15"), "old");
        return folder;
    }

    /// <summary>A downloaded update whose program can't be started, so no test ever starts one.</summary>
    private static StagedUpdate Staged(string folder)
    {
        var fresh = Directory.CreateDirectory(Path.Combine(folder, ".klemme15-update", "new")).FullName;
        return new StagedUpdate(Path.Combine(fresh, "missing-program"), new FileStream(Path.Combine(folder, ".klemme15-update", "in-use"), FileMode.Create));
    }

    private static MainViewModel Offered(string folder, FakeDialogs? dialogs = null)
    {
        var main = Main(dialogs);
        main.ProgramPath = Directory.GetFiles(folder).Single();
        main.ShowAvailableUpdate(Newer);
        return main;
    }

    [Fact]
    public Task NothingIsDownloadedUntilUpdateNowIsPressedAndCancelStopsIt() => OnUi(async () =>
    {
        var folder = Folder();
        var main = Offered(folder);
        var asked = 0;
        main.DownloadUpdate = async (_, where, _, ct) => { asked++; Assert.Equal(folder, where); await Task.Delay(Timeout.Infinite, ct); throw new InvalidOperationException(); };
        await Task.Delay(50);
        Assert.Equal(0, asked);
        Assert.Equal(!OperatingSystem.IsMacOS(), main.CanInstallUpdate);
        Assert.Equal(OperatingSystem.IsMacOS(), main.OnlyDownload);

        main.InstallUpdateCommand.Execute(null);
        await Until(() => asked == 1, "the download");
        Assert.True(main.IsUpdating);
        Assert.False(main.HasUpdate);
        main.CancelUpdateCommand.Execute(null);
        await Until(() => !main.IsUpdating && main.HasUpdate, "the offer to come back");
        Assert.False(main.UpdateReady);
        Assert.Contains("v99.0.0", main.UpdateMessage);
        Directory.Delete(folder, recursive: true);
    });

    [Fact]
    public Task AConnectedCarIsOnlyDisconnectedAfterAskingAndABusyOneNever() => OnUi(async () =>
    {
        var folder = Folder();
        var dialogs = new FakeDialogs { Answer = false };
        var main = Offered(folder, dialogs);
        main.DownloadUpdate = (_, where, _, _) => Task.FromResult(Staged(where));
        var closed = 0;
        main.CloseForUpdate = () => closed++;
        await Connect(main);
        main.InstallUpdateCommand.Execute(null);
        await Until(() => main.UpdateReady, "the download");

        main.RestartForUpdateCommand.Execute(null);
        await Until(() => dialogs.Questions == 1, "the question");
        await Task.Delay(50);
        Assert.True(main.Session.IsConnected);
        Assert.True(main.UpdateReady);

        // Yes this time, but the new program can't be started: this version stays open and says so.
        dialogs.Answer = true;
        main.RestartForUpdateCommand.Execute(null);
        await Until(() => !main.UpdateReady, "the failed start");
        Assert.Equal(Tr.Get("main.updateFailed"), main.UpdateMessage);
        Assert.True(main.OnlyDownload);
        Assert.Equal(0, closed);
        Assert.False(Directory.Exists(Path.Combine(folder, ".klemme15-update")));
        Directory.Delete(folder, recursive: true);
    });

    [Theory]
    [InlineData(UpdateProblem.Download, "main.updateNoDownload", true)]
    [InlineData(UpdateProblem.Checksum, "main.updateBadFile", false)]
    [InlineData(UpdateProblem.Folder, "main.updateNoFolder", false)]
    public Task AProblemIsExplainedAndTheBrowserDownloadStays(UpdateProblem problem, string message, bool again) => OnUi(async () =>
    {
        var folder = Folder();
        var main = Offered(folder);
        main.DownloadUpdate = (_, _, _, _) => throw new UpdateException(problem);
        main.InstallUpdateCommand.Execute(null);
        await Until(() => main.UpdateMessage == Tr.Get(message), "the message");
        Assert.True(main.HasUpdate);
        Assert.Equal(again && !OperatingSystem.IsMacOS(), main.CanInstallUpdate);
        Directory.Delete(folder, recursive: true);
    });

    [Fact]
    public Task ClosingThrowsAwayADownloadThatWasntUsed() => OnUi(async () =>
    {
        var folder = Folder();
        var main = Offered(folder);
        main.DownloadUpdate = (_, where, _, _) => Task.FromResult(Staged(where));
        main.InstallUpdateCommand.Execute(null);
        await Until(() => main.UpdateReady, "the download");
        main.Shutdown();
        Assert.False(Directory.Exists(Path.Combine(folder, ".klemme15-update")));
        Directory.Delete(folder, recursive: true);
    });
}

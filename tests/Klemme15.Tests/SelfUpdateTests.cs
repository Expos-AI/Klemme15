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

using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using Klemme15.Data;
using Xunit;

namespace Klemme15.Tests;

/// <summary>Update now: a release is downloaded, checked and put in place of an unzipped one, or nothing changes at all.</summary>
public sealed class SelfUpdateTests : IDisposable
{
    private static readonly string Exe = OperatingSystem.IsWindows() ? "Klemme15.exe" : "Klemme15";
    private static readonly string Cli = Path.Combine("cli", OperatingSystem.IsWindows() ? "klemme15.exe" : "klemme15");
    private static readonly AvailableUpdate Update = UpdateCheck.FromJson("{\"tag\": \"v9.9.9\"}", new Version(0, 1, 0))!;
    private static readonly string ZipName = $"Klemme15-v9.9.9-{UpdateCheck.Rid}.zip";
    private const int NoProcess = int.MaxValue - 1;

    private readonly string _app = Directory.CreateTempSubdirectory("klemme15-update-").FullName;
    private string Work => Path.Combine(_app, ".klemme15-update");

    public SelfUpdateTests()
    {
        Directory.CreateDirectory(Path.Combine(_app, "cli"));
        Put(Exe, "old program");
        Put(Cli, "old tool");
        Put("EdiabasLib.config", "edited by hand");
        Put("my report.html", "mine");
    }

    public void Dispose() => Directory.Delete(_app, recursive: true);

    private void Put(string file, string text) => File.WriteAllText(Path.Combine(_app, file), text);
    private string Read(string file) => File.ReadAllText(Path.Combine(_app, file));

    private void AssertUntouched()
    {
        Assert.Equal("old program", Read(Exe));
        Assert.Equal("old tool", Read(Cli));
        Assert.Equal("edited by hand", Read("EdiabasLib.config"));
        Assert.Equal("mine", Read("my report.html"));
        Assert.Equal(4, Directory.GetFiles(_app, "*", SearchOption.AllDirectories).Count(f => !f.StartsWith(Work, StringComparison.Ordinal)));
    }

    private static byte[] Zip(params (string Name, string Text)[] extra)
    {
        var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, text) in new[] { (Exe, "new program"), (Cli.Replace('\\', '/'), "new tool"), ("EdiabasLib.config", "new config"), ("NEW.md", "new file") }
                         .Select(f => (Path.GetFileNameWithoutExtension(ZipName) + "/" + f.Item1, f.Item2)).Concat(extra))
            {
                var entry = zip.CreateEntry(name);
                entry.ExternalAttributes = Convert.ToInt32("100755", 8) << 16;
                using var writer = new StreamWriter(entry.Open());
                writer.Write(text);
            }
        return memory.ToArray();
    }

    private static string Sums(byte[] zip) => $"{new string('0', 64)}  other.zip\n{Convert.ToHexString(SHA256.HashData(zip)).ToLowerInvariant()}  {ZipName}\n";

    private sealed class Site(byte[]? zip, string sums) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var url = request.RequestUri!.ToString();
            Asked.Add(url);
            HttpContent? content = url.EndsWith("/SHA256SUMS.txt", StringComparison.Ordinal) ? new StringContent(sums)
                : url.EndsWith(".zip", StringComparison.Ordinal) && zip is not null ? new ByteArrayContent(zip) : null;
            return Task.FromResult(new HttpResponseMessage(content is null ? HttpStatusCode.NotFound : HttpStatusCode.OK) { Content = content });
        }
    }

    private Task<StagedUpdate> Download(byte[]? zip, string sums, CancellationToken ct = default) =>
        SelfUpdate.DownloadAsync(Update, _app, http: new HttpClient(new Site(zip, sums)), ct: ct);

    private (string Program, string Arg)? Finish(string exe, double seconds = 5)
    {
        (string, string)? started = null;
        SelfUpdate.Finish(exe, NoProcess, TimeSpan.FromSeconds(seconds), (program, arg) => started = (program, arg));
        return started;
    }

    [Fact]
    public async Task A_new_version_takes_the_old_ones_place_and_leaves_other_files_alone()
    {
        var zip = Zip();
        var site = new Site(zip, Sums(zip));
        var staged = await SelfUpdate.DownloadAsync(Update, _app, http: new HttpClient(site));
        Assert.Equal(["https://github.com/Expos-AI/Klemme15/releases/download/v9.9.9/SHA256SUMS.txt", Update.DownloadUrl], site.Asked);
        AssertUntouched();   // nothing is replaced while the old version runs

        // Another Klemme15 that starts now leaves the download alone.
        await SelfUpdate.CleanUpAsync(Path.Combine(_app, Exe), tries: 1);
        Assert.True(File.Exists(staged.Exe));

        var copy = Path.Combine(Work, "new", Exe);
        Assert.Equal(copy, staged.Exe);
        // What a closing Klemme15 leaves behind: the files, and no hold on them.
        var kept = Directory.CreateTempSubdirectory("klemme15-kept-").FullName;
        Directory.Delete(kept);
        Directory.Move(Path.Combine(Work, "new"), kept);
        staged.Dispose();
        Assert.False(Directory.Exists(Work));
        Directory.CreateDirectory(Work);
        Directory.Move(kept, Path.Combine(Work, "new"));

        Assert.Equal((Path.Combine(_app, Exe), SelfUpdate.DoneArg), Finish(copy));
        Assert.Equal("new program", Read(Exe));
        Assert.Equal("new tool", Read(Cli));
        Assert.Equal("new file", Read("NEW.md"));
        Assert.Equal("new config", Read("EdiabasLib.config"));
        Assert.Equal("edited by hand", Read("EdiabasLib.config.old"));
        Assert.Equal("mine", Read("my report.html"));
        Assert.Empty(Directory.GetFiles(_app, "*.new", SearchOption.AllDirectories));
        if (!OperatingSystem.IsWindows()) Assert.True(File.GetUnixFileMode(Path.Combine(_app, Exe)).HasFlag(UnixFileMode.UserExecute));

        await SelfUpdate.CleanUpAsync(Path.Combine(_app, Exe));
        Assert.False(Directory.Exists(Work));
    }

    [Fact]
    public async Task A_file_that_doesnt_match_the_release_is_never_used()
    {
        var zip = Zip();
        foreach (var sums in new[] { $"{new string('a', 64)}  {ZipName}\n", "", $"{new string('a', 64)}  other.zip\n", "<html>not found</html>" })
        {
            var e = await Assert.ThrowsAsync<UpdateException>(() => Download(zip, sums));
            Assert.Equal(UpdateProblem.Checksum, e.Problem);
            Assert.False(Directory.Exists(Work));
            AssertUntouched();
        }
    }

    [Fact]
    public async Task A_missing_download_or_a_cancelled_one_changes_nothing()
    {
        Assert.Equal(UpdateProblem.Download, (await Assert.ThrowsAsync<UpdateException>(() => Download(null, Sums(Zip())))).Problem);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Download(Zip(), Sums(Zip()), new CancellationToken(canceled: true)));
        Assert.False(Directory.Exists(Work));
        AssertUntouched();
    }

    [Fact]
    public async Task A_zip_can_only_unpack_into_the_update_folder()
    {
        var zip = Zip(("../../escaped.txt", "out"));
        await Assert.ThrowsAsync<UpdateException>(() => Download(zip, Sums(zip)));
        Assert.False(File.Exists(Path.Combine(_app, "escaped.txt")));
        AssertUntouched();
    }

    [Fact]
    public void A_file_in_use_puts_everything_back_and_starts_the_old_version()
    {
        Directory.CreateDirectory(Path.Combine(Work, "new", "cli"));
        foreach (var f in new[] { Exe, Cli, "NEW.md" }) File.WriteAllText(Path.Combine(Work, "new", f), "new");
        using (File.Open(Path.Combine(_app, Cli), FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal((Path.Combine(_app, Exe), SelfUpdate.FailedArg), Finish(Path.Combine(Work, "new", Exe), seconds: 0.5));
        AssertUntouched();
    }

    [Fact]
    public void A_file_that_cant_be_replaced_halfway_puts_the_others_back()
    {
        // NEW.md is a folder here, so its turn fails after the tool has already been replaced or is about to be.
        Directory.CreateDirectory(Path.Combine(_app, "zz.md"));
        File.WriteAllText(Path.Combine(_app, "zz.md", "keep.txt"), "mine too");
        Directory.CreateDirectory(Path.Combine(Work, "new", "cli"));
        foreach (var f in new[] { Exe, Cli, "zz.md", "NEW.md" }) File.WriteAllText(Path.Combine(Work, "new", f), "new");
        Assert.Equal((Path.Combine(_app, Exe), SelfUpdate.FailedArg), Finish(Path.Combine(Work, "new", Exe), seconds: 0.5));
        Assert.Equal("mine too", Read(Path.Combine("zz.md", "keep.txt")));
        Directory.Delete(Path.Combine(_app, "zz.md"), recursive: true);
        AssertUntouched();
    }

    [Fact]
    public void It_only_finishes_from_an_update_folder()
    {
        Assert.Null(Finish(Path.Combine(_app, Exe)));
        Assert.False(SelfUpdate.Finish(null, NoProcess));
        AssertUntouched();
    }

    [Fact]
    public void Only_an_unzipped_release_can_replace_itself()
    {
        Assert.Equal(!OperatingSystem.IsMacOS(), SelfUpdate.CanReplace(Path.Combine(_app, Exe)));
        Assert.False(SelfUpdate.CanReplace(null));
        Assert.False(SelfUpdate.CanReplace(Path.Combine(_app, "dotnet")));
        Assert.False(SelfUpdate.CanReplace(Path.Combine(_app, "missing", Exe)));

        foreach (var managed in new[] { Path.Combine("scoop", "apps", "klemme15", "current"), Path.Combine("WinGet", "Packages", "Expos-AI.Klemme15") })
        {
            var folder = Directory.CreateDirectory(Path.Combine(_app, managed)).FullName;
            Assert.False(SelfUpdate.CanReplace(Path.Combine(folder, Exe)));
        }
        Assert.True(SelfUpdate.IsScoop(Path.Combine(_app, "scoop", "apps", "klemme15", "current", Exe)));
        Assert.False(SelfUpdate.IsScoop(Path.Combine(_app, Exe)));

        Put("Klemme15.dll", "a developer's build");
        Assert.False(SelfUpdate.CanReplace(Path.Combine(_app, Exe)));
    }
}

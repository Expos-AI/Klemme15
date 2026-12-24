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
using System.IO.Compression;
using System.Security.Cryptography;

namespace Klemme15.Data;

/// <summary>Why an update wasn't installed. The app has a sentence for each.</summary>
public enum UpdateProblem
{
    /// <summary>GitHub couldn't be reached, or the download stopped.</summary>
    Download,
    /// <summary>The file isn't the one the release lists.</summary>
    Checksum,
    /// <summary>The app's folder can't be written to, or the disk is full.</summary>
    Folder,
}

public sealed class UpdateException(UpdateProblem problem, Exception? inner = null) : Exception(problem.ToString(), inner)
{
    public UpdateProblem Problem { get; } = problem;
}

/// <summary>A new version, downloaded, checked and unpacked next to the running one. Dispose removes it unless it was started.</summary>
public sealed class StagedUpdate(string exe, FileStream hold) : IDisposable
{
    /// <summary>The new version's program, in the update folder.</summary>
    public string Exe => exe;

    private bool _started;

    /// <summary>Starts the new version, which waits for this one to close and then takes its place.</summary>
    public void StartFinishing()
    {
        var start = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! };
        start.ArgumentList.Add(SelfUpdate.FinishArg);
        start.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        using var p = Process.Start(start) ?? throw new UpdateException(UpdateProblem.Folder);
        _started = true;
    }

    public void Dispose()
    {
        hold.Dispose();
        if (!_started) SelfUpdate.TryDelete(Path.GetDirectoryName(Path.GetDirectoryName(exe))!);
    }
}

/// <summary>
/// Replaces a portable Klemme15 folder with a newer release, only after the owner presses Update now. The release's zip
/// must match the SHA-256 published with it. A running program is never overwritten: the new version is unpacked into a
/// folder of its own, waits for the old one to close, and copies itself into place. Every file it replaces is copied
/// aside first and put back if anything goes wrong. Files that aren't part of the release are never touched.
/// </summary>
public static class SelfUpdate
{
    public const string FinishArg = "--finish-update";
    public const string DoneArg = "--updated";
    public const string FailedArg = "--update-failed";

    internal const string FolderName = ".klemme15-update";
    private const long MaxDownload = 1L << 30;

    private static string ExeName => OperatingSystem.IsWindows() ? "Klemme15.exe" : "Klemme15";

    /// <summary>
    /// True when the program at <paramref name="exe"/> is an unzipped release Klemme15 can replace: not a developer's
    /// build, not one a package manager looks after, not a Mac app, and in a folder that can be written to.
    /// </summary>
    public static bool CanReplace(string? exe)
    {
        if (OperatingSystem.IsMacOS() || exe is null || Path.GetFileName(exe) != ExeName) return false;
        var folder = Path.GetDirectoryName(exe)!;
        if (File.Exists(Path.Combine(folder, "Klemme15.dll")) || IsScoop(exe) || IsWinget(exe)) return false;
        try
        {
            using (File.Create(Path.Combine(folder, $".klemme15-{Guid.NewGuid():N}"), 1, FileOptions.DeleteOnClose)) { }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Installed with Scoop, which updates it with "scoop update klemme15".</summary>
    public static bool IsScoop(string? exe) => exe is not null && Path.GetDirectoryName(exe) is { } folder
        && (HasFolders(exe, "scoop", "apps") || File.Exists(Path.Combine(folder, "install.json")) && File.Exists(Path.Combine(folder, "manifest.json")));

    private static bool IsWinget(string exe) => HasFolders(exe, "WinGet", "Packages");

    private static bool HasFolders(string path, string first, string second)
    {
        var parts = path.Split('/', '\\');
        return parts.Zip(parts.Skip(1)).Any(p => p.First.Equals(first, StringComparison.OrdinalIgnoreCase) && p.Second.Equals(second, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Downloads the release, checks it and unpacks it into the update folder. Progress runs from 0 to 1.</summary>
    /// <exception cref="UpdateException">Nothing was changed; the reason is in it.</exception>
    public static async Task<StagedUpdate> DownloadAsync(AvailableUpdate update, string appFolder, IProgress<double>? progress = null,
        HttpClient? http = null, CancellationToken ct = default)
    {
        var work = Path.Combine(appFolder, FolderName);
        var name = Path.GetFileName(new Uri(update.DownloadUrl).LocalPath);
        using var own = http is null ? new HttpClient { Timeout = TimeSpan.FromMinutes(30) } : null;
        var client = http ?? own!;
        FileStream? hold = null;
        var finished = false;
        try
        {
            Directory.CreateDirectory(work);
            // Held as long as this Klemme15 runs, so another one starting up doesn't clear the folder away.
            hold = Hold(work);
            foreach (var leftover in Directory.GetDirectories(work)) Directory.Delete(leftover, recursive: true);

            var sums = await client.GetStringAsync(update.DownloadUrl[..^name.Length] + "SHA256SUMS.txt", ct).ConfigureAwait(false);
            var expected = sums.Split('\n').Select(l => l.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries))
                .FirstOrDefault(p => p.Length == 2 && p[1].TrimStart('*') == name && p[0].Length == 64)?[0] ?? throw new UpdateException(UpdateProblem.Checksum);

            await using var zip = new FileStream(Path.Combine(work, "download.zip"), FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1 << 16, FileOptions.DeleteOnClose);
            using (var response = await client.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                var total = response.Content.Headers.ContentLength;
                await using var body = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                var chunk = new byte[1 << 16];
                var percent = -1;
                while (true)
                {
                    int n;
                    // A connection that breaks here is a download problem; a disk that's full, below, is a folder problem.
                    try { n = await body.ReadAsync(chunk, ct).ConfigureAwait(false); }
                    catch (IOException e) { throw new UpdateException(UpdateProblem.Download, e); }
                    if (n == 0) break;
                    await zip.WriteAsync(chunk.AsMemory(0, n), ct).ConfigureAwait(false);
                    if (zip.Length > MaxDownload) throw new UpdateException(UpdateProblem.Checksum);
                    var now = total > 0 ? (int)(zip.Length * 100 / total.Value) : 0;
                    if (now > percent) { percent = now; progress?.Report(now / 100.0); }
                }
            }

            // Checked and unpacked from the same open file, so nothing can change it in between.
            zip.Position = 0;
            var actual = Convert.ToHexString(await SHA256.HashDataAsync(zip, ct).ConfigureAwait(false));
            if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase)) throw new UpdateException(UpdateProblem.Checksum);

            zip.Position = 0;
            var unpacked = Path.Combine(work, "unpacked");
            using (var archive = new ZipArchive(zip, ZipArchiveMode.Read, leaveOpen: true)) archive.ExtractToDirectory(unpacked);
            var fresh = Path.Combine(work, "new");
            Directory.Move(Path.Combine(unpacked, Path.GetFileNameWithoutExtension(name)), fresh);
            Directory.Delete(unpacked, recursive: true);
            var exe = Path.Combine(fresh, ExeName);
            if (!File.Exists(exe)) throw new UpdateException(UpdateProblem.Checksum);
            ct.ThrowIfCancellationRequested();
            finished = true;
            return new StagedUpdate(exe, hold);
        }
        catch (HttpRequestException e) { throw new UpdateException(UpdateProblem.Download, e); }
        catch (OperationCanceledException e) when (!ct.IsCancellationRequested) { throw new UpdateException(UpdateProblem.Download, e); }
        catch (InvalidDataException e) { throw new UpdateException(UpdateProblem.Checksum, e); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new UpdateException(UpdateProblem.Folder, e); }
        finally
        {
            if (!finished && hold is not null) { hold.Dispose(); TryDelete(work); }
        }
    }

    /// <summary>
    /// The new version's half of the update, run from the update folder: waits for the old one to close, takes its
    /// place and starts from there. Returns false when it isn't running from an update folder.
    /// </summary>
    public static bool Finish(string? exe, int oldProcess, TimeSpan? patience = null, Action<string, string>? start = null)
    {
        // Where to install comes from where this program is, never from the command line.
        if (exe is null || Path.GetDirectoryName(exe) is not { } fresh || Path.GetFileName(fresh) != "new"
            || Path.GetDirectoryName(fresh) is not { } work || Path.GetFileName(work) != FolderName || Path.GetDirectoryName(work) is not { } folder) return false;
        var wait = patience ?? TimeSpan.FromSeconds(30);
        var ok = false;
        try
        {
            if (Closed(oldProcess, wait))
            {
                using var hold = Retry(() => Hold(work), wait);
                ok = Replace(fresh, folder, Path.Combine(work, "old"), wait);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* nothing was replaced, or it was put back */ }
        (start ?? Start)(Path.Combine(folder, Path.GetFileName(exe)), ok ? DoneArg : FailedArg);
        return true;
    }

    /// <summary>Copies every file of the new version over the old one's. False, with the old files back, when one can't be.</summary>
    internal static bool Replace(string fresh, string folder, string old, TimeSpan patience)
    {
        // The program goes last: until then the old one still starts.
        var files = Directory.GetFiles(fresh, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(fresh, f))
            .OrderBy(f => f == ExeName).ToList();
        var replaced = new List<string>();
        try
        {
            // First everything that can fail without touching the old version: files in use, no permission, a full disk.
            foreach (var f in files)
            {
                var target = Path.Combine(folder, f);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (File.Exists(target))
                {
                    Retry(() => File.Open(target, FileMode.Open, FileAccess.ReadWrite, FileShare.None), patience).Dispose();
                    var copy = Path.Combine(old, f);
                    Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                    File.Copy(target, copy, overwrite: true);
                }
                File.Copy(Path.Combine(fresh, f), target + ".new", overwrite: true);
            }
            foreach (var f in files)
            {
                var target = Path.Combine(folder, f);
                // A settings file somebody edited by hand stays next to the new one.
                if (f.EndsWith(".config", StringComparison.OrdinalIgnoreCase) && File.Exists(target)
                    && !File.ReadAllBytes(target).AsSpan().SequenceEqual(File.ReadAllBytes(target + ".new")))
                    File.Copy(target, target + ".old", overwrite: true);
                Retry(() => { File.Move(target + ".new", target, overwrite: true); return true; }, patience);
                replaced.Add(f);
            }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            foreach (var f in replaced)
            {
                var copy = Path.Combine(old, f);
                try
                {
                    if (File.Exists(copy)) File.Copy(copy, Path.Combine(folder, f), overwrite: true);
                    else File.Delete(Path.Combine(folder, f));
                }
                catch (Exception x) when (x is IOException or UnauthorizedAccessException) { /* go on with the others */ }
            }
            foreach (var f in files)
                try { File.Delete(Path.Combine(folder, f) + ".new"); }
                catch (Exception x) when (x is IOException or UnauthorizedAccessException) { /* a leftover copy does no harm */ }
            return false;
        }
    }

    /// <summary>Clears away the update folder a finished or abandoned update left. Another Klemme15 still using it keeps it.</summary>
    public static async Task CleanUpAsync(string? exe, int tries = 20)
    {
        if (exe is null || Path.GetDirectoryName(exe) is not { } folder) return;
        var work = Path.Combine(folder, FolderName);
        for (var i = 0; i < tries && Directory.Exists(work); i++)
        {
            try
            {
                Hold(work).Dispose();
                Directory.Delete(work, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Task.Delay(500).ConfigureAwait(false); }
        }
    }

    internal static void TryDelete(string folder)
    {
        try { Directory.Delete(folder, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* the next start tries again */ }
    }

    private static FileStream Hold(string work) =>
        new(Path.Combine(work, "in-use"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);

    private static void Start(string exe, string arg)
    {
        using var p = Process.Start(new ProcessStartInfo(exe, arg) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! });
    }

    private static bool Closed(int process, TimeSpan patience)
    {
        try
        {
            using var p = Process.GetProcessById(process);
            return p.WaitForExit(patience);
        }
        catch (ArgumentException) { return true; }   // already gone
    }

    /// <summary>A virus scanner often holds a new or just closed program for a moment.</summary>
    private static T Retry<T>(Func<T> action, TimeSpan patience)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            try { return action(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && clock.Elapsed < patience) { Thread.Sleep(200); }
        }
    }
}

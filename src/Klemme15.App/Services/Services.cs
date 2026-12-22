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

using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Klemme15.Core;

namespace Klemme15.App.Services;

/// <summary>A text file the owner picked: its name (without the folder) and its contents.</summary>
public sealed record OpenedText(string Name, string Text)
{
    /// <summary>
    /// A file's text. Klemme15 and most tools write UTF-8; BMW's older tools write Latin-1. Anything that isn't valid
    /// UTF-8 is read as Latin-1, so "°C" and "ü" come out right from both.
    /// </summary>
    public static string Decode(byte[] data)
    {
        try
        {
            using var reader = new StreamReader(new MemoryStream(data), new System.Text.UTF8Encoding(false, throwOnInvalidBytes: true));
            return reader.ReadToEnd();
        }
        catch (System.Text.DecoderFallbackException) { return System.Text.Encoding.Latin1.GetString(data); }
    }
}

/// <summary>Writes a file so that a crash or a flat battery halfway never leaves a broken one.</summary>
public static class SafeFile
{
    public static string Backup(string path) => path + ".bak";

    /// <summary>Writes beside the file first, then swaps it in; the version before stays as the .bak.</summary>
    public static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var next = path + ".new";
        using (var stream = new FileStream(next, FileMode.Create, FileAccess.Write))
        {
            stream.Write(System.Text.Encoding.UTF8.GetBytes(text));
            stream.Flush(flushToDisk: true);
        }
        if (!File.Exists(path)) { File.Move(next, path); return; }
        try { File.Replace(next, path, Backup(path)); }
        catch (Exception e) when (e is IOException or PlatformNotSupportedException) { File.Move(next, path, overwrite: true); }
    }
}

public interface IDialogService
{
    /// <summary>Ask where to save and write the text. Returns false if the user cancelled.</summary>
    Task<bool> SaveTextAsync(string title, string suggestedName, string extension, string content);

    Task<string?> PickFolderAsync(string title);

    /// <summary>Asks for a file and returns its text, or null if the user cancelled.</summary>
    Task<string?> OpenTextAsync(string title, string description, IReadOnlyList<string> patterns);

    /// <summary>Like OpenTextAsync, but also gives the chosen file's name (to show which file is open).</summary>
    Task<OpenedText?> OpenTextFileAsync(string title, string description, IReadOnlyList<string> patterns);

    /// <summary>Opens a web page in the user's browser.</summary>
    Task OpenUrlAsync(string url);

    /// <summary>Shows the About dialog (version, links, license).</summary>
    Task ShowAboutAsync(string version);

    /// <summary>Asks a yes/no question with an explanation. Returns true only when the person confirms.</summary>
    Task<bool> ConfirmAsync(string title, string message, string confirm);

    /// <summary>Puts text on the clipboard. Returns false if that isn't possible here.</summary>
    Task<bool> CopyTextAsync(string text);

    /// <summary>Asks where to save and writes the bytes. Returns the chosen file name, or null if cancelled.</summary>
    Task<string?> SaveBytesAsync(string title, string suggestedName, string extension, string description, byte[] content);

    /// <summary>Asks for a file and returns its bytes and name, or null if cancelled.</summary>
    Task<(byte[] Data, string Name)?> OpenBytesAsync(string title, string description, IReadOnlyList<string> patterns);
}

public sealed class DialogService(Window owner) : IDialogService
{
    public async Task<bool> SaveTextAsync(string title, string suggestedName, string extension, string content)
    {
        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = extension,
            FileTypeChoices = [new FilePickerFileType(Tr.F("main.fileType", extension.ToUpperInvariant())) { Patterns = [$"*.{extension}"] }],
        });
        if (file is null) return false;
        await using var stream = await file.OpenWriteAsync();
        await using var writer = new StreamWriter(stream);
        await writer.WriteAsync(content);
        return true;
    }

    public async Task OpenUrlAsync(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http")
            await owner.Launcher.LaunchUriAsync(uri);
    }

    public async Task ShowAboutAsync(string version)
    {
        var dialog = new Views.AboutWindow { DataContext = new ViewModels.AboutViewModel(version, this) };
        await dialog.ShowDialog(owner);
    }

    public Task<bool> ConfirmAsync(string title, string message, string confirm) =>
        new Views.ConfirmWindow(title, message, confirm).ShowDialog<bool>(owner);

    public async Task<bool> CopyTextAsync(string text)
    {
        if (owner.Clipboard is not { } clipboard) return false;
        await clipboard.SetTextAsync(text);
        return true;
    }

    public async Task<string?> OpenTextAsync(string title, string description, IReadOnlyList<string> patterns) =>
        (await OpenTextFileAsync(title, description, patterns))?.Text;

    public async Task<OpenedText?> OpenTextFileAsync(string title, string description, IReadOnlyList<string> patterns)
    {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(description) { Patterns = patterns }],
        });
        if (files.Count == 0) return null;
        await using var stream = await files[0].OpenReadAsync();
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms);
        return new OpenedText(files[0].Name, OpenedText.Decode(ms.ToArray()));
    }

    public async Task<string?> SaveBytesAsync(string title, string suggestedName, string extension, string description, byte[] content)
    {
        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = extension,
            FileTypeChoices = [new FilePickerFileType(description) { Patterns = [$"*.{extension}"] }],
        });
        if (file is null) return null;
        await using var stream = await file.OpenWriteAsync();
        await stream.WriteAsync(content);
        return file.Name;
    }

    public async Task<(byte[] Data, string Name)?> OpenBytesAsync(string title, string description, IReadOnlyList<string> patterns)
    {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(description) { Patterns = patterns }],
        });
        if (files.Count == 0) return null;
        await using var stream = await files[0].OpenReadAsync();
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms);
        return (ms.ToArray(), files[0].Name);
    }

    public async Task<string?> PickFolderAsync(string title)
    {
        var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }
}

/// <summary>User settings, saved as JSON next to the user database overrides.</summary>
public sealed class AppSettings
{
    public string VehicleId { get; set; } = "E9x";
    public string? ModelId { get; set; }
    public string Theme { get; set; } = "Dark";
    public string? Port { get; set; }
    public bool UseDemo { get; set; }

    /// <summary>The version of the "Before you start" notice this person last confirmed (0: never).</summary>
    public int AcceptedNotice { get; set; }

    /// <summary>The person read and accepted the third-party notice for the bmw-unified-db download.</summary>
    public bool AcceptedFaultDataNotice { get; set; }
    public bool UseEdiabas { get; set; }

    /// <summary>The port is an ELM327 OBD adapter (EDIABAS mode, D-CAN cars).</summary>
    public bool Elm327 { get; set; }
    public string? EdiabasPath { get; set; }

    /// <summary>BMW Ecu folder to read official fault texts from (any OS). Null: use EdiabasPath or auto-detect.</summary>
    public string? EcuFolder { get; set; }
    public bool TrustDsr { get; set; }

    /// <summary>Record every session with a real car to a .k15log file, for playing back later.</summary>
    public bool RecordSessions { get; set; }

    /// <summary>Lets service functions that haven't been confirmed on a real car run. Off by default.</summary>
    public bool ExperimentalService { get; set; }

    /// <summary>The person closed the Garage's "Start here" steps.</summary>
    public bool HideStartHere { get; set; }

    /// <summary>"Metric" (km, °C) or "US" (miles, °F). Null: follow the computer's region.</summary>
    public string? Units { get; set; }

    /// <summary>The app's language ("en", "de"). Null: follow the computer's language, English if Klemme15 doesn't have it.</summary>
    public string? Language { get; set; }

    /// <summary>Check for a newer version when Klemme15 starts (null: not asked yet). Off until the person says yes.</summary>
    public bool? CheckUpdatesOnStart { get; set; }

    /// <summary>When Klemme15 last looked for a newer version (at most once a day on start).</summary>
    public DateTimeOffset? LastUpdateCheck { get; set; }

    /// <summary>A version the person chose to skip: its banner doesn't come back.</summary>
    public string? SkippedUpdate { get; set; }

    /// <summary>The user's NCS Expert data folder (e.g. C:\NCSEXPER\DATEN), for naming coding settings.</summary>
    public string? NcsFolder { get; set; }
    public List<FavoriteParameter> LiveFavorites { get; set; } = [];

    /// <summary>Named sets of live values ("N54 boost", "VANOS") the owner can load with one click.</summary>
    public List<LivePreset> LivePresets { get; set; } = [];

    /// <summary>The owner's own values worked out from others, like AFR from lambda.</summary>
    public List<LiveFormula> LiveFormulas { get; set; } = [];

    /// <summary>The wideband controller's port and settings, remembered between sessions. Null: none set up.</summary>
    public string? WidebandPort { get; set; }
    public int WidebandBaud { get; set; } = 9600;
    public string WidebandPoll { get; set; } = "";
    public string WidebandShows { get; set; } = "Detect";
    public double WidebandStoichiometric { get; set; } = 14.7;

    public sealed class LivePreset
    {
        public string Name { get; set; } = "";
        public List<string> Sources { get; set; } = [];
    }

    public sealed class LiveFormula
    {
        public string Name { get; set; } = "";
        public string Unit { get; set; } = "";
        public string Expression { get; set; } = "";
        public string Source => $"calc:{Name}";
        public LiveParameter ToParameter() => new() { Id = Source, Name = Name, Unit = Unit, Source = Source };
    }

    public sealed class FavoriteParameter
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Unit { get; set; } = "";
        public string Source { get; set; } = "";
        public LiveParameter ToParameter() => new() { Id = Id, Name = Name, Unit = Unit, Source = Source };
    }

    private static string FilePath =>
        AppFolder.In("settings.json");

    /// <summary>Folder used before the project was renamed from OpenHood.</summary>
    private static string LegacyFolder =>
        Path.Combine(AppFolder.Parent, "OpenHood");

    public static AppSettings Load()
    {
        MigrateFromOpenHood();
        if (!File.Exists(FilePath)) return new AppSettings();
        // A file that can't be read gives way to the version saved before it, so presets and formulas aren't lost.
        foreach (var file in new[] { FilePath, SafeFile.Backup(FilePath) })
            try
            {
                if (JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(file)) is { } loaded) return loaded.WithDefaults();
            }
            catch (Exception) { /* try the other one, then start fresh */ }
        return new AppSettings();
    }

    /// <summary>A hand-edited or damaged file can say null where a list or text belongs; those fall back to the defaults.</summary>
    private AppSettings WithDefaults()
    {
        var fresh = new AppSettings();
        LiveFavorites ??= [];
        LivePresets ??= [];
        LiveFormulas ??= [];
        LiveFavorites.RemoveAll(f => f?.Id is null || f.Name is null || f.Source is null);
        LivePresets.RemoveAll(p => p?.Name is null || p.Sources is null);
        LiveFormulas.RemoveAll(f => f?.Name is null || f.Expression is null);
        foreach (var f in LiveFavorites) f.Unit ??= "";
        foreach (var f in LiveFormulas) f.Unit ??= "";
        Theme ??= fresh.Theme;
        VehicleId ??= fresh.VehicleId;
        WidebandPoll ??= fresh.WidebandPoll;
        WidebandShows ??= fresh.WidebandShows;
        return this;
    }

    /// <summary>Carries settings and database overrides over from the old OpenHood folder, once.</summary>
    private static void MigrateFromOpenHood()
    {
        try
        {
            var newFolder = Path.GetDirectoryName(FilePath)!;
            if (Directory.Exists(newFolder) || !Directory.Exists(LegacyFolder)) return;
            foreach (var file in Directory.EnumerateFiles(LegacyFolder, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(newFolder, Path.GetRelativePath(LegacyFolder, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target, overwrite: false);
            }
        }
        catch (Exception) { /* a fresh start is fine */ }
    }

    public void Save()
    {
        try
        {
            SafeFile.Write(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception) { /* settings are a convenience */ }
    }
}

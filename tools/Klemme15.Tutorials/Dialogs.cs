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

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Klemme15.App.Services;

namespace Klemme15.Tutorials;

/// <summary>
/// What the app opens outside its own window: its yes/no questions, the computer's save and open windows, and web pages.
/// They're drawn over the page with the app's own words, wait for a click like the real ones, and touch no files.
/// </summary>
public sealed class StageDialogs(Func<Stage> stage) : IDialogService
{
    /// <summary>What the next "open a file" windows give the app, in order: a file name and what's in it.</summary>
    public Queue<(string Name, byte[] Data)> ToOpen { get; } = new();
    public (string Name, byte[] Data)? Saved { get; private set; }

    private static readonly IBrush Ink = Brush.Parse("#e6edf3"), Muted = Brush.Parse("#93a1af"), Face = Brush.Parse("#1a2530"), Line = Brush.Parse("#33475a");

    public static Border Box(string title, string text, params Control[] below)
    {
        var body = new StackPanel { Spacing = 16, Children = { Stage.Text(title, 22, Ink, FontWeight.SemiBold), Stage.Text(text, 15, Ink) } };
        foreach (var c in below) body.Children.Add(c);
        return new Border { Background = Face, BorderBrush = Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Padding = new Thickness(28), MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = body };
    }

    private Task<bool> Ask(string title, string text, string yes, string? no, string? small = null)
    {
        var answer = new TaskCompletionSource<bool>();
        Button Make(string label, bool value, bool accent)
        {
            var b = new Button { Content = label, MinWidth = 110 };
            if (accent) b.Classes.Add("accent");
            b.Click += (_, _) => { stage().Dialog(null); answer.TrySetResult(value); };
            return b;
        }
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Right };
        if (no is not null) buttons.Children.Add(Make(no, false, false));
        buttons.Children.Add(Make(yes, true, true));
        stage().Dialog(small is null ? Box(title, text, buttons) : Box(title, text, Stage.Text(small, 13, Muted), buttons));
        return answer.Task;
    }

    private const string Drawn = "Your computer's own window opens here and looks different.";

    private async Task<bool> Save(string title, string name, byte[] data)
    {
        if (!await Ask(title, "File name:  " + name, "Save", "Cancel", Drawn)) return false;
        Saved = (name, data);
        return true;
    }

    private async Task<(string Name, byte[] Data)?> Open(string title)
    {
        if (ToOpen.Count == 0) throw new InvalidOperationException("the lesson has no file for: " + title);
        var file = ToOpen.Dequeue();
        return await Ask(title, "File name:  " + file.Name, "Open", "Cancel", Drawn) ? file : null;
    }

    private static string Named(string name, string extension) => name.EndsWith("." + extension.TrimStart('.'), StringComparison.OrdinalIgnoreCase) ? name : name + "." + extension.TrimStart('.');

    public Task<bool> SaveTextAsync(string title, string suggestedName, string extension, string content) => Save(title, Named(suggestedName, extension), System.Text.Encoding.UTF8.GetBytes(content));
    public async Task<string?> SaveBytesAsync(string title, string suggestedName, string extension, string description, byte[] content) =>
        await Save(title, Named(suggestedName, extension), content) ? Named(suggestedName, extension) : null;
    public async Task<string?> OpenTextAsync(string title, string description, IReadOnlyList<string> patterns) => await Open(title) is { } f ? System.Text.Encoding.UTF8.GetString(f.Data) : null;
    public async Task<OpenedText?> OpenTextFileAsync(string title, string description, IReadOnlyList<string> patterns) => await Open(title) is { } f ? new OpenedText(f.Name, System.Text.Encoding.UTF8.GetString(f.Data)) : null;
    public async Task<(byte[] Data, string Name)?> OpenBytesAsync(string title, string description, IReadOnlyList<string> patterns) => await Open(title) is { } f ? (f.Data, f.Name) : null;
    public async Task<string?> PickFolderAsync(string title) { await Ask(title, "Pick the folder, then press Select.", "Select", "Cancel", Drawn); return null; }
    public Task<bool> ConfirmAsync(string title, string message, string confirm) => Ask(title, message, confirm, "Cancel");
    public Task<bool> CopyTextAsync(string text) => Task.FromResult(true);
    public async Task OpenUrlAsync(string url)
    {
        var shown = url.Split('?')[0];
        await Ask("Opens in your web browser", shown, "OK", null);
    }
    public Task ShowAboutAsync(string version) => Ask("Klemme15", version, "Close", null);
}

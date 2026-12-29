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
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using Klemme15.App;
using Klemme15.App.Services;
using Klemme15.App.ViewModels;
using Klemme15.App.Views;
using Klemme15.Tutorials;

// Records the video tutorials: dotnet run --project tools/Klemme15.Tutorials -- <folder> [--stills] [--only id,id] [--part 1/4]
// Each lesson becomes <id>.mp4 and <id>.json (its steps and when each one starts). --stills skips the videos (no ffmpeg
// needed) and saves one picture per step instead, to check a lesson quickly. --part splits the work between machines.
string? Option(string name) => Array.IndexOf(args, name) is >= 0 and var i && i + 1 < args.Length ? args[i + 1] : null;
var outDir = Path.GetFullPath(args.Length > 0 && !args[0].StartsWith("--", StringComparison.Ordinal) ? args[0] : "tutorials");
var stills = args.Contains("--stills");
var only = Option("--only")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();
var part = Option("--part")?.Split('/').Select(int.Parse).ToArray() ?? [1, 1];
Directory.CreateDirectory(outDir);

// Settings, history and backups go to a throwaway folder, never over the ones of whoever runs this.
var home = Directory.CreateTempSubdirectory("klemme15-tutorials-").FullName;
Klemme15.Core.AppFolder.Use(home);
Environment.SetEnvironmentVariable("KLEMME15_HOME", home);
Cli.Folder = Directory.CreateDirectory(Path.Combine(home, "work")).FullName;
Cli.Dll = Environment.GetEnvironmentVariable("KLEMME15_CLI") ?? FindCli();
AppDomain.CurrentDomain.ProcessExit += (_, _) =>
{
    try { Directory.Delete(home, recursive: true); } catch (Exception) { /* left in the temp folder */ }
};

AppBuilder.Configure<App>()
    .UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .With(AppFonts.Options)
    .SetupWithoutStarting();
AvaloniaSynchronizationContext.InstallIfNeeded();
Tr.Use("en");
Klemme15.Data.DbText.Use("en");

var window = new MainWindow();
Stage stage = null!;
var lessons = new Lessons(window, () => stage);
window.DataContext = lessons.Fresh();
stage = new Stage(window, outDir, stills);
window.Show();
stage.Idle(300);

var failed = new List<string>();
var all = lessons.All();
if (all.Select(l => l.Id).Distinct().Count() != all.Count) throw new InvalidOperationException("two lessons have the same id");
if (part[0] == 1) File.WriteAllLines(Path.Combine(outDir, "order.txt"), all.Select(l => l.Id));
var number = 0;
var done = 0;
foreach (var lesson in all)
{
    if (only is not null && !only.Contains(lesson.Id)) continue;
    if (number++ % part[1] != part[0] - 1) continue;
    var clock = Stopwatch.StartNew();
    window.DataContext = lessons.Fresh();
    stage.Begin(lesson);
    try { lesson.Play(); stage.End(); done++; Console.WriteLine($"  {lesson.Id} ({clock.Elapsed.TotalSeconds:0} s)"); }
    catch (Exception e)
    {
        failed.Add($"{lesson.Id}: {e.Message}");
        Console.WriteLine($"  {lesson.Id} FAILED: {e.Message}\n{string.Join('\n', (e.StackTrace ?? "").Split('\n').Where(l => l.Contains("Lessons")).Take(3))}");
        using (var shot = window.CaptureRenderedFrame()) shot?.Save(Path.Combine(outDir, lesson.Id + "-failed.png"));
        stage.Abandon();
    }
    lessons.Finish();
}
File.WriteAllLines(Path.Combine(outDir, $"failed-{part[0]}.txt"), failed);
Console.WriteLine(failed.Count == 0 ? $"{done} lesson(s) done." : $"{failed.Count} lesson(s) failed.");
return failed.Count == 0 ? 0 : 1;

static string FindCli()
{
    var configuration = AppContext.BaseDirectory.Contains($"{Path.DirectorySeparatorChar}Release{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ? "Release" : "Debug";
    for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        if (Path.Combine(d.FullName, "src", "Klemme15.Cli", "bin", configuration, "net10.0", "klemme15.dll") is var dll && File.Exists(dll)) return dll;
    throw new FileNotFoundException("Build src/Klemme15.Cli first: the command-line lessons run it.");
}

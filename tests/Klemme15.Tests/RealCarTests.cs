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

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Klemme15.Core;
using Xunit;

namespace Klemme15.Tests;

/// <summary>
/// Runs the guided tests on values recorded from real cars. Fixtures/real/cars.json lists each recording, the car and
/// what the tests must say about it. scripts/add-recording.py turns a tester's recording into one of these.
/// </summary>
public class RealCarTests
{
    private sealed record Car(string File, string About, string EngineComputer, Dictionary<string, double>? Set, Dictionary<string, string> Expect);

    private static string Folder([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "Fixtures", "real");

    private static List<Car> Cars() =>
        JsonSerializer.Deserialize<List<Car>>(File.ReadAllText(Path.Combine(Folder(), "cars.json")), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

    public static IEnumerable<object[]> Runs => Cars().SelectMany(c => c.Expect.Select(e => new object[] { c.File, e.Key, e.Value }));

    private sealed class Recording(IReadOnlyList<Dictionary<string, double>> rows, int start) : ISignalSource
    {
        private int _next = start;
        public Task<IReadOnlyDictionary<string, double>> ReadAsync(IReadOnlyCollection<string> signals, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<string, double>>(rows[_next++ % rows.Count].Where(kv => signals.Contains(kv.Key)).ToDictionary());
    }

    private static List<Dictionary<string, double>> Rows(Car car)
    {
        var lines = File.ReadAllLines(Path.Combine(Folder(), car.File)).Where(l => l.Length > 0).Select(l => l.Split(',')).ToList();
        return lines.Skip(1).Select(cells =>
        {
            var row = new Dictionary<string, double>();
            for (var i = 1; i < cells.Length; i++)
                if (cells[i].Length > 0) row[lines[0][i]] = double.Parse(cells[i], CultureInfo.InvariantCulture);
            foreach (var (k, v) in car.Set ?? []) row[k] = v;
            return row;
        }).ToList();
    }

    [Theory]
    [MemberData(nameof(Runs))]
    public async Task The_test_says_what_the_car_showed(string file, string test, string verdict)
    {
        var rows = Rows(Cars().Single(c => c.File == file));
        // From several places in the recording, so a verdict can't depend on where the test happened to start.
        foreach (var start in new[] { 0, rows.Count / 4, rows.Count / 2 })
        {
            var report = await GuidedTests.RunAsync(test, new Recording(rows, start), null, CancellationToken.None, 1e6);
            Assert.True(report.Verdict.ToString() == verdict, $"{file}, {test} from row {start}: {report.Verdict} ({string.Join("; ", report.Findings.Select(f => f.Title))})");
        }
    }

    [Fact]
    public void Recordings_are_listed_and_hold_nothing_but_numbers()
    {
        var files = Directory.GetFiles(Folder(), "*.csv").Select(Path.GetFileName).Order().ToList();
        Assert.Equal(files, Cars().Select(c => c.File).Order());
        foreach (var file in files)
        {
            var lines = File.ReadAllLines(Path.Combine(Folder(), file!));
            Assert.Matches("^seconds(,[a-z0-9_]{2,16})+$", lines[0]);
            Assert.All(lines.Skip(1), l => Assert.Matches(@"^[-0-9.,]*$", l));
        }
        // No VIN in the list either: 17 letters and digits in a row.
        Assert.DoesNotMatch(new Regex(@"\b[A-HJ-NPR-Z0-9]{17}\b"), File.ReadAllText(Path.Combine(Folder(), "cars.json")));
    }
}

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

using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Klemme15.Core;
using Klemme15.Data;
using Xunit;

namespace Klemme15.Tests;

/// <summary>Klemme15.Core's own sentences (guided tests, results, quick test conclusions) in the app's other languages.</summary>
[Collection("DbLanguage")]
public class CoreTextTests
{
    private static string Root([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    /// <summary>Every text the source passes to CoreText.T, F or Key, as it's looked up ($"{rpm:0} rpm" is "{0:0} rpm").</summary>
    internal static IReadOnlyList<string> TextsIn(string source)
    {
        var found = new List<string>();
        foreach (Match call in Regex.Matches(source, @"CoreText\.(?:[TF]|Key|Inline)\(\s*(\$?)"""))
        {
            var interpolated = call.Groups[1].Length > 0;
            var key = new StringBuilder();
            var holes = 0;
            for (var i = call.Index + call.Length; source[i] != '"'; i++)
            {
                if (source[i] == '\\') { key.Append(Regex.Unescape(source.Substring(i, 2))); i++; }
                else if (interpolated && source[i] == '{')
                {
                    var (end, format) = Hole(source, i + 1);
                    key.Append('{').Append(holes++).Append(format).Append('}');
                    i = end;
                }
                else key.Append(source[i]);
            }
            found.Add(key.ToString());
        }
        return found.Distinct().ToList();
    }

    /// <summary>The closing brace of an interpolation hole, and its ":format" if it has one.</summary>
    private static (int End, string Format) Hole(string s, int i)
    {
        int depth = 0, format = -1;
        for (; ; i++)
        {
            if (s[i] == '"')
            {
                var interpolated = s[i - 1] == '$';
                for (i++; s[i] != '"'; i++)
                    if (s[i] == '\\') i++;
                    else if (interpolated && s[i] == '{') i = Hole(s, i + 1).End;
            }
            else if (s[i] is '(' or '[' or '{') depth++;
            else if (s[i] == '}' && depth == 0) return (i, format < 0 ? "" : s[format..i]);
            else if (s[i] is ')' or ']' or '}') depth--;
            else if (s[i] == ':' && depth == 0 && format < 0) format = i;
        }
    }

    private static HashSet<string> Texts()
    {
        // Core and everything under it that reports to the owner: the cable, the protocols, EDIABAS mode, the data.
        var texts = Directory.EnumerateFiles(Path.Combine(Root(), "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(f => TextsIn(File.ReadAllText(f))).ToHashSet(StringComparer.Ordinal);
        // The names a chain gives its measurements head the values it shows.
        foreach (var step in VehicleDatabase.Load(Path.Combine(Path.GetTempPath(), "k15-none")).Chains.SelectMany(c => c.Steps))
            if (step is { Type: "measure", Id: { } id }) texts.Add(ChainRunner.Title(id));
        return texts;
    }

    [Fact]
    public void The_reader_finds_texts_the_way_the_app_looks_them_up()
    {
        FormattableString f = $"Coolant is {90.5:0.0}, {(true ? "a: b" : $"{1}")} and {2}";
        Assert.Equal([f.Format], TextsIn("CoreText.F($\"Coolant is {90.5:0.0}, {(true ? \"a: b\" : $\"{1}\")} and {2}\")"));
        Assert.Equal(["Press \"Stop\""], TextsIn("CoreText.T(\"Press \\\"Stop\\\"\")"));
    }

    [Theory]
    [InlineData("de")]
    [InlineData("bg")]
    [InlineData("ru")]
    public void Every_sentence_is_translated_and_none_is_left_over(string language)
    {
        var texts = Texts();
        Assert.True(texts.Count > 300);
        var translated = DbText.FilesFor(language).Single(f => f.File == DbText.CoreFile).Texts;
        var missing = texts.Where(t => !translated.TryGetValue(t, out var g) || string.IsNullOrWhiteSpace(g)).ToList();
        Assert.True(missing.Count == 0 || StringTableTests.Unfinished.Contains(language), $"Add to db/{language}/{DbText.CoreFile}:\n" + string.Join("\n", missing));
        var stale = translated.Keys.Where(k => !texts.Contains(k)).ToList();
        Assert.True(stale.Count == 0, $"No longer in the code, delete from db/{language}/{DbText.CoreFile}:\n" + string.Join("\n", stale));
        // Fragments joined into a sentence keep the space they start or end with.
        Assert.All(translated, p => Assert.Equal((p.Key[0] == ' ', p.Key[^1] == ' '), (p.Value[0] == ' ', p.Value[^1] == ' ')));
    }

    [Fact]
    public void In_German_the_tests_and_their_results_read_German()
    {
        try
        {
            DbText.Use("de");
            Assert.Equal("VANOS-Test (Soll gegen Ist)", GuidedTests.All.Single(t => t.Id == "vanos").Title);
            var lean = GuidedAnalysis.FuelTrims(new TrimSample(20, null), new TrimSample(3, null)).Single();
            Assert.StartsWith("Der Motor: mager im Leerlauf", lean.Title);
            Assert.Contains("2.500 U/min", lean.Explanation);
            Assert.Contains("Batteriespannung ist niedrig", NoStartTriage.Assess(10.8, false, [])[0].Title);
            Assert.StartsWith("DME: Das Steuergerät", ModuleRefusals.Explain(RefusalKind.Busy, "DME"));
        }
        finally { DbText.Use("en"); }
        Assert.Equal("VANOS test (target vs actual)", GuidedTests.All.Single(t => t.Id == "vanos").Title);
    }

    [Fact]
    public void The_battery_drain_finder_still_finds_battery_trends_in_German()
    {
        static HealthSnapshot At(int day, double volts) => new() { Time = new DateTimeOffset(2026, 6, day, 9, 0, 0, TimeSpan.Zero), CarKey = "car", Voltage = volts };
        static IReadOnlyList<DrainClue> Clues()
        {
            var health = HealthSummary.From([At(1, 12.6), At(5, 12.5), At(9, 12.1), At(12, 12.0)]);
            return BatteryDrain.Clues(new VehicleScanResult { Started = DateTimeOffset.Now, Backend = "test", Ecus = [], Health = health });
        }
        var english = Clues();
        Assert.Equal(2, english.Count);
        try
        {
            DbText.Use("de");
            var german = Clues();
            Assert.Equal(english.Select(c => c.Level), german.Select(c => c.Level));
            Assert.Contains(german, c => c.Title == "Ruhespannung der Batterie sinkt");
        }
        finally { DbText.Use("en"); }
    }
}

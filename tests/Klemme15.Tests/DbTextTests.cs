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

using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Klemme15.Core;
using Klemme15.Data;
using Xunit;

namespace Klemme15.Tests;

/// <summary>Tests that switch the database language run one at a time: the language is global.</summary>
[CollectionDefinition("DbLanguage", DisableParallelization = true)]
public class DbLanguageCollection;

[Collection("DbLanguage")]
public partial class DbTextTests
{
    /// <summary>Languages the module database is translated into (English is the original).</summary>
    private static readonly string[] Translations = ["de", "bg", "ru"];

    private static string Root([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    private static string Source(string file)
    {
        using var stream = typeof(DbText).Assembly.GetManifestResourceStream("Klemme15.Data." + file)!;
        return new StreamReader(stream).ReadToEnd();
    }

    private static Dictionary<string, Dictionary<string, string>> Files(string language) =>
        DbText.FilesFor(language).ToDictionary(f => f.File, f => f.Texts);

    public static TheoryData<string> Languages() => new(Translations);

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_database_text_owners_see_is_translated(string language)
    {
        var files = Files(language);
        var missing = new List<string>();
        foreach (var file in DbText.Fields.Keys)
        {
            files.TryGetValue(file, out var texts);
            foreach (var text in DbText.TextsIn(file, Source(file)))
                if (texts is null || !texts.TryGetValue(text, out var t) || string.IsNullOrWhiteSpace(t))
                    missing.Add($"{file}: {text}");
        }
        Assert.True(missing.Count == 0 || StringTableTests.Unfinished.Contains(language), $"{missing.Count} texts have no {language} translation; run tools/translations/db_texts.py export {language}:\n" + string.Join("\n", missing.Take(30)));
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Translation_files_hold_only_texts_the_database_still_has(string language)
    {
        var stale = new List<string>();
        foreach (var (file, texts) in Files(language))
        {
            if (file is DbText.CodeFile or DbText.CoreFile) continue;   // CoreTextTests checks core.json
            Assert.True(DbText.Fields.ContainsKey(file), $"{language}/{file} translates a file that isn't in db/translatable.json");
            var current = DbText.TextsIn(file, Source(file)).ToHashSet(StringComparer.Ordinal);
            stale.AddRange(texts.Keys.Where(k => !current.Contains(k)).Select(k => $"{file}: {k}"));
        }
        Assert.True(stale.Count == 0, "Translations of texts that changed or went (delete them, then translate the new English):\n" + string.Join("\n", stale.Take(30)));
    }

    [GeneratedRegex(@"\{[^{}]+\}")] private static partial Regex Placeholder();
    [GeneratedRegex(@"(?<![A-Za-z])\d+")] private static partial Regex Digits();
    [GeneratedRegex(@"(?<=\d)[.,](?=\d{3}\b)")] private static partial Regex Thousands();

    /// <summary>Numbers as a translator may write them: 2,500 and 2.500 and 2500 are the same number.</summary>
    private static List<string> Numbers(string text) =>
        Digits().Matches(Thousands().Replace(text, "")).Select(m => m.Value).Order(StringComparer.Ordinal).ToList();

    [Theory]
    [MemberData(nameof(Languages))]
    public void Translations_keep_every_placeholder_and_number(string language)
    {
        var wrong = new List<string>();
        foreach (var (file, texts) in Files(language))
            foreach (var (en, tr) in texts)
            {
                var a = Placeholder().Matches(en).Select(m => m.Value).Order(StringComparer.Ordinal);
                var b = Placeholder().Matches(tr).Select(m => m.Value).Order(StringComparer.Ordinal);
                if (!a.SequenceEqual(b)) wrong.Add($"{file} placeholders: {en} => {tr}");
                else if (!Numbers(en).SequenceEqual(Numbers(tr))) wrong.Add($"{file} numbers: {en} => {tr}");
            }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong.Take(40)));
    }

    [GeneratedRegex(@"""([A-Z][^""]{39,})""")] private static partial Regex TriageAdvice();
    [GeneratedRegex(@"DbText\.[TF]\(\s*""((?:[^""\\]|\\.)*)""")] private static partial Regex CodeText();

    [Theory]
    [MemberData(nameof(Languages))]
    public void Texts_in_the_code_are_translated(string language)
    {
        var code = Files(language).GetValueOrDefault(DbText.CodeFile) ?? [];
        var dir = Path.Combine(Root(), "src", "Klemme15.Data");
        var texts = Directory.EnumerateFiles(dir, "*.cs")
            .SelectMany(f => CodeText().Matches(File.ReadAllText(f)).Select(m => Regex.Unescape(m.Groups[1].Value)))
            .Concat(["engine management", "this module", "{0} (meaning recorded for {1} engines)", VehicleDatabase.SharedNote])
            .Concat(new[] { "Powertrain", "Chassis", "Body", "Safety", "Comfort", "Infotainment" }.Select(c => c.ToLowerInvariant()))
            .Concat(new[] { "X", "P0", "P1", "P3", "C0", "C1", "B0", "B1", "U0", "U1" }
                .SelectMany(p => "0123456789ABC".Select(c => ObdCodes.Fallback(p + c + "00"))))
            .Concat(TriageAdvice().Matches(File.ReadAllText(Path.Combine(Root(), "src", "Klemme15.Core", "FaultTriage.cs"))).Select(m => m.Groups[1].Value))
            // The E46 airbag module's meanings and the notes on faults read over DS2.
            .Concat(Regex.Matches(File.ReadAllText(Path.Combine(Root(), "src", "Klemme15.Protocols", "Ds2FaultMemory.cs")),
                @"=> \(""([^""]+)"", \[|(?:AirbagSafety|UnconfirmedNote) =\s+""([^""]+)""").Select(m => m.Groups[1].Value + m.Groups[2].Value))
            .Distinct().ToList();
        Assert.True(texts.Count > 40);
        Assert.Contains(texts, t => t.StartsWith("Airbag module reports", StringComparison.Ordinal));
        var missing = texts.Where(t => !code.ContainsKey(t)).ToList();
        Assert.True(missing.Count == 0 || StringTableTests.Unfinished.Contains(language), $"Add to db/{language}/{DbText.CodeFile}:\n" + string.Join("\n", missing));
    }

    [Fact]
    public void In_German_the_database_reads_German_and_still_matches_in_English()
    {
        try
        {
            DbText.Use("de");
            var db = VehicleDatabase.Load(Path.Combine(Path.GetTempPath(), "k15-none"));
            var dme = db.Modules.First(m => m.Id == "E9x.DME");
            Assert.Equal("E9x.DME", dme.Id);
            Assert.NotEqual("Engine (DME)", db.Modules.First(m => m.Id == "E46.DME").Name);

            // An OBD code: German meaning, the English kept for guides and triage.
            var lean = db.Describe(new Fault { EcuId = dme.Id, Code = "P0171", Source = FaultSource.Obd2 }, dme, null);
            Assert.NotNull(lean.EnglishDescription);
            Assert.NotEqual(lean.EnglishDescription, lean.Description);
            Assert.Contains("lean", lean.EnglishDescription, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("mixture", db.Guides.For(lean, dme)?.Id);

            // A researched BMW code comes through in German too.
            var known = db.Describe(new Fault { EcuId = "E9x.ACSM", Code = "93A9", Source = FaultSource.Bmw }, db.Modules.First(m => m.Id == "E9x.ACSM"), null);
            Assert.NotNull(known.EnglishDescription);
            Assert.NotEqual(known.EnglishDescription, known.Description);

            // The E46 airbag module's faults, named by the DS2 reader.
            var airbag = db.Describe(new Fault { EcuId = "E46.MRS", Code = "06", Source = FaultSource.Bmw,
                Description = "Airbag module reports a fault in the circuit of the front right side airbag (in the front right door)." }, db.Modules.First(m => m.Id == "E46.MRS"), null);
            Assert.StartsWith("Das Airbag-Steuergerät", airbag.Description);

            // BMW's own German wording beats a translation.
            var official = db.Describe(new Fault { EcuId = dme.Id, Code = "2A2E", Source = FaultSource.Bmw, Confidence = "official", Description = "Kurbelgehäuseentlüftung" }, dme, null);
            Assert.Equal("Kurbelgehäuseentlüftung", official.Description);

            Assert.DoesNotContain(db.Guides.All, g => g.Id == "mixture" && g.Title == "Mixture too lean or too rich");
            var services = ServiceLibrary.Load();
            Assert.Contains(services.All, f => f.Id == "service-reset" && f.Title != "Reset a service reminder");
        }
        finally { DbText.Use("en"); }
    }

    [Fact]
    public void English_is_unchanged_and_unknown_languages_fall_back_to_it()
    {
        DbText.Use("xx");
        Assert.Equal("en", DbText.Language);
        Assert.Equal("Engine (DME)", DbText.T("Engine (DME)"));
        Assert.Equal(Source("guides.json"), DbText.Localize("guides.json", Source("guides.json")));
    }
}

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

using System.Text.RegularExpressions;
using Klemme15.Core;
using Klemme15.Core.Coding;
using Klemme15.Core.GhostHunter;
using Klemme15.Data;
using Klemme15.Protocols;
using Klemme15.Protocols.Simulation;
using Xunit;

namespace Klemme15.Tests;

/// <summary>
/// The buying check, the drain finder, the reports and the other texts Core writes, in German: nothing left in English,
/// one way of addressing the reader, and no translated text used as data.
/// </summary>
[Collection("DbLanguage")]
public class GermanTextTests
{
    private static readonly VehicleDatabase Db = VehicleDatabase.Load(Path.Combine(Path.GetTempPath(), "klemme15-no-overrides"));

    private static string Root([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    private static T InGerman<T>(Func<T> read)
    {
        try { DbText.Use("de"); return read(); }
        finally { DbText.Use("en"); }
    }

    private static async Task<VehicleScanResult> DemoScan(string language = "en")
    {
        try { DbText.Use(language); return await ScanDemoCar(); }
        finally { DbText.Use("en"); }
    }

    private static async Task<VehicleScanResult> ScanDemoCar()
    {
        await using var backend = new NativeBackend(VirtualCar.E90_325i(), new NativeBackendOptions { Mode = CableMode.DCan, ProbeTimeout = TimeSpan.FromMilliseconds(80) });
        await backend.ConnectAsync();
        var scan = await new VehicleScanner(backend, Db).ScanAsync(Db.FindVehicle("E9x")!.Modules, "E90 325i");
        return scan with { BatteryVoltage = 12.1 };
    }

    // ------------------------------------------------------------------ nothing left in English

    /// <summary>Files whose every sentence is shown to the owner. A new one that skips CoreText fails here.</summary>
    public static TheoryData<string> OwnerTexts => new([
        "PurchaseCheck.cs", "BatteryDrain.cs", "Mileage.cs", "ReportWriter.cs", "ServiceDue.cs", "CableCheck.cs", "FrmGuard.cs", "Retrofits.cs",
        "OperationJournal.cs", "SnapshotDiff.cs", "SnapshotBackend.cs", "LinkWatch.cs", "DriftDetector.cs", "ModuleGlossary.cs", "VehicleSearch.cs",
        "PinnedReadings.cs", "JobPolicy.cs", "GhostHunter/RuleProgress.cs", "GhostHunter/TriggerCondition.cs", "Coding/CodingChanges.cs",
        "../Klemme15.Data/WriteGuard.cs", "../Klemme15.Protocols/Channels/Ds2Channel.cs", "../Shared/BackendFactory.cs", "../Klemme15.Cli/Program.cs", "../Klemme15.Dashboard/MqttPublisher.cs", "../Klemme15.Dashboard/PageTexts.cs",
    ]);

    [Theory]
    [MemberData(nameof(OwnerTexts))]
    public void Every_sentence_an_owner_reads_goes_through_CoreText(string file)
    {
        var left = Unwrapped(File.ReadAllText(Path.Combine(Root(), "src", "Klemme15.Core", file)));
        Assert.True(left.Count == 0, $"{file}: put these through CoreText.T or CoreText.F (CoreText.Key for a table) and translate them:\n" + string.Join("\n", left));
    }

    [Fact]
    public void The_check_for_untranslated_sentences_finds_one()
    {
        Assert.Equal(["Ask the seller why."], Unwrapped("var a = CoreText.T(\"Fine as it is.\"); var b = \"Ask the seller why.\"; // \"Not this one here\""));
        Assert.Equal(["<p>Ask the seller why.</p>"], Unwrapped("sb.Append(\"<p>Ask the seller why.</p>\");"));
        Assert.Equal(["It took x long days"], Unwrapped("$\"It took {n} long days\""));
        Assert.Equal(["ask the seller"], Unwrapped("$\"<b>{(old ? $\"{CoreText.T(\"Fine as it is.\")}\" : \"ask the seller\")}</b>\""));
        Assert.Empty(Unwrapped("$\"<td class=\\\"muted small\\\">{CoreText.T(\"Ask the seller why.\")}</td>\""));
    }

    /// <summary>String literals with three words in a row that aren't inside a CoreText call, a log note or a pattern.</summary>
    private static List<string> Unwrapped(string source)
    {
        var found = new List<string>();
        Scan(source, 0, found);
        return found.Where(t => Regex.IsMatch(Regex.Replace(t, "<[^>]*>", " "), @"[A-Za-z']{2,}\s[a-z']+\s[a-z']{2,}") && t != "control module voltage").ToList();
    }

    /// <summary>Reads code until its end or an unmatched }, and follows interpolated strings into their holes.</summary>
    private static int Scan(string s, int i, List<string> found)
    {
        for (var depth = 0; i < s.Length; i++)
            if (s[i] == '/' && i + 1 < s.Length && s[i + 1] == '/') { while (i + 1 < s.Length && s[i] != '\n') i++; }
            else if (s[i] == '\'') i += s[i + 1] == '\\' ? 3 : 2;
            else if (s[i] == '{') depth++;
            else if (s[i] == '}') { if (depth-- == 0) return i; }
            else if (string.CompareOrdinal(s, i, "\"\"\"", 0, 3) == 0) i = s.IndexOf("\"\"\"", i + 3, StringComparison.Ordinal) + 2;     // page templates (CSS)
            else if (s[i] == '@' && s[i + 1] == '"') { i += 2; while (s[i] != '"' || (i + 1 < s.Length && s[i + 1] == '"')) i += s[i] == '"' ? 2 : 1; }
            else if (s[i] == '"')
            {
                var before = s[(s.LastIndexOf('\n', i) + 1)..i];
                var skip = Regex.IsMatch(before, @"CoreText\.(?:[TF]|Key)\(\s*\$?$|\.Note\(");
                var interpolated = i > 0 && s[i - 1] == '$';
                var text = new System.Text.StringBuilder();
                for (i++; s[i] != '"'; i++)
                    if (s[i] == '\\') { text.Append(s[i + 1] is 'n' or 't' ? ' ' : s[i + 1]); i++; }
                    else if (interpolated && s[i] == '{' && s[i + 1] != '{') { i = Scan(s, i + 1, found); text.Append('x'); }
                    else if (interpolated && s[i] == '{') i++;
                    else text.Append(s[i]);
                if (!skip) found.Add(text.ToString());
            }
        return i;
    }

    [Fact]
    public void German_says_Sie_and_Kurztest_everywhere()
    {
        var files = new[] { Path.Combine("src", "Klemme15.App", "Strings", "de"), Path.Combine("src", "Klemme15.Data", "db", "de") }
            .SelectMany(d => Directory.EnumerateFiles(Path.Combine(Root(), d), "*.json"));
        var wrong = new List<string>();
        foreach (var f in files)
            foreach (var (key, text) in System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(f))!)
                // The catalytic converter's own quick test on the Service page is a different thing.
                if (Regex.IsMatch(text, @"\b(du|dich|dir|dein(e[mnrs]?)?)\b", RegexOptions.IgnoreCase) || Regex.IsMatch(text, "(?<!Katalysator-)Schnelltest"))
                    wrong.Add($"{Path.GetFileName(f)}: {key} => {text}");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    // ------------------------------------------------------------------ the pages

    [Fact]
    public async Task The_buying_check_reads_German()
    {
        var scan = await DemoScan("de");
        var (report, headline) = InGerman(() => { var r = PurchaseCheck.Assess(scan, null, 90_000); return (r, r.Headline); });
        Assert.Contains("vor dem Kauf prüfen lassen", headline);
        Assert.Contains(report.Items, i => i.Title.StartsWith("Batterie bei 12", StringComparison.Ordinal));
        Assert.Contains(report.Items, i => Regex.IsMatch(i.Title, "aktiver? Fehler im Bereich (Antrieb|Fahrwerk|Sicherheit|Karosserie|Komfort|Motorsteuerung)"));
        Assert.DoesNotContain(report.Items, i => Regex.IsMatch(i.Title + i.Detail, @"\b(the|and|module|fault|battery)\b"));
        Assert.StartsWith("Rost", report.NotChecked[0]);
    }

    /// <summary>The verdict used to look for figures that begin with "Engine", so a German name hid a wound-back odometer.</summary>
    [Fact]
    public void A_wound_back_odometer_is_found_whatever_language_the_figures_are_named_in()
    {
        MileageRecord[] records =
        [
            new("DME", "Eigener Kilometerzähler des Motorsteuergeräts", MileageKind.Current, 212_400) { Owner = MileageOwner.Engine },
            new("KOMBI", "Im Kombiinstrument gespeicherter Kilometerstand", MileageKind.Current, 150_020) { Owner = MileageOwner.Cluster },
        ];
        var german = InGerman(() => MileageAnalysis.Assess(records, null).Items);
        Assert.Contains(german, i => i.Level == CheckLevel.Warn && i.Title == "Das Motorsteuergerät hat mehr gezählt als das Kombiinstrument");
        var odometer = InGerman(() => MileageAnalysis.Assess(records, 150_030).Items);
        Assert.Contains(odometer, i => i.Title == "Kilometerstand passt nicht zusammen" && i.Detail.StartsWith("Das Motorsteuergerät hat", StringComparison.Ordinal));
        Assert.Contains(MileageAnalysis.Assess(records, null).Items, i => i.Title == "The engine computer has counted more than the cluster");
    }

    [Fact]
    public void The_drain_finder_reads_German()
    {
        var (headline, detail) = InGerman(() => (BatteryDrain.Estimate(85, 70, 12.5).Headline, BatteryDrain.Estimate(85, 70, 12.5).Detail));
        Assert.Contains("mA", headline);
        Assert.StartsWith("Von ", detail);
        Assert.Contains("Tagen halb leer", detail);
        Assert.All(InGerman(() => BatteryDrain.Hunt("E53")), s => Assert.DoesNotMatch(@"\b(the|and|your)\b", s.Title + " " + s.Detail));
        Assert.Contains("Heckklappe", InGerman(() => BatteryDrain.Hunt("E53"))[1].Detail);
        // A snapshot saved in German and opened in English doesn't say the same thing about the battery twice.
        var scan = new VehicleScanResult
        {
            Started = DateTimeOffset.Now, Backend = "t", BatteryVoltage = 12.0, Ecus = [],
            Health = new HealthSummary(5, DateTimeOffset.Now.AddDays(-30), [new HealthTrend(TrendLevel.Watch, "Ruhespannung der Batterie sinkt", "12,6 V auf 12,3 V")]),
        };
        Assert.Single(BatteryDrain.Clues(scan));
        Assert.Single(InGerman(() => BatteryDrain.Clues(scan)));
    }

    [Fact]
    public async Task Reports_read_German_and_the_data_export_stays_the_same()
    {
        var scan = await DemoScan("de");
        var buying = InGerman(() => PurchaseCheck.Assess(scan, null, 90_000));
        var html = InGerman(() => ReportWriter.ToHtml(scan, buying));
        Assert.Contains("<html lang=\"de\"", html);
        foreach (var text in new[] { "Kurztest-Bericht", "Kaufcheck", "<th>Steuergerät</th>", "Steuergeräte haben geantwortet", "Jetzt aktiv" }) Assert.Contains(text, html);
        var post = InGerman(() => ReportWriter.ToForumPost(scan, "E90 325i"));
        Assert.Contains("Klemme15-Kurztest", post);
        Assert.Contains("FIN entfernt", post);
        var markdown = InGerman(() => ReportWriter.ToMarkdown(scan));
        Assert.Contains("| Steuergerät | Adresse |", markdown);
        foreach (var report in new[] { Regex.Replace(html, "<style>.*?</style>|<[^>]*>", " ", RegexOptions.Singleline), post, markdown })
            Assert.DoesNotMatch(@"\b(Module|Faults?|Battery|Vehicle|Address|Finding|Tip|not read|background|dash messages?)\b", report);

        Assert.Contains("<html lang=\"en\"", ReportWriter.ToHtml(scan));
        Assert.Equal(ReportWriter.ToJson(scan), InGerman(() => ReportWriter.ToJson(scan)));
    }

    // ------------------------------------------------------------------ translated text is never data

    [Fact]
    public async Task A_snapshot_saved_in_one_language_opens_and_compares_in_the_other()
    {
        var scan = await DemoScan();
        CarSnapshot Snap(DateTimeOffset at) => new()
        {
            Manifest = new SnapshotManifest { App = "test", Created = at, FamilyId = "E9x", ModelId = "E90-325i", ModelName = "325i", Chassis = "E90" },
            Scan = scan with { Started = at },
        };
        var now = new DateTimeOffset(2026, 3, 2, 9, 0, 0, TimeSpan.Zero);
        var german = InGerman(() => SnapshotFile.Write(Snap(now)));
        var english = SnapshotFile.Write(Snap(now.AddDays(1)));
        foreach (var language in new[] { "en", "de" })
            try
            {
                DbText.Use(language);
                var c = SnapshotDiff.Compare(SnapshotFile.Read(german), SnapshotFile.Read(english));
                Assert.All(c.Items, i => Assert.Equal(DiffKind.Same, i.Kind));
                Assert.Contains(c.Items, i => i.Area == "Fault");
                Assert.EndsWith(language == "de" ? " Fehler noch da." : " faults still there.", c.Headline);
                Assert.Contains(language == "de" ? "Unverändert" : "Unchanged", SnapshotDiff.ToText(c));
                Assert.Contains(language == "de" ? "Mär" : "Mar", c.BeforeLabel);
            }
            finally { DbText.Use("en"); }
    }

    /// <summary>The Garage stops before connecting when another program has the cable. It used to look for "in use" in the title.</summary>
    [Fact]
    public void A_busy_cable_is_recognised_in_German()
    {
        var facts = new CableFacts { Port = "COM3", PortFree = false };
        Assert.Contains(InGerman(() => CableCheck.Assess(facts)), f => f.PortInUse && f.Title == "COM3 wird von einem anderen Programm benutzt");
        Assert.DoesNotContain(CableCheck.Assess(facts with { PortFree = true }), f => f.PortInUse);
    }

    /// <summary>The car search reads years and the tests read the displacement out of these texts.</summary>
    [Fact]
    public void Car_descriptions_are_German_and_still_searchable()
    {
        var db = InGerman(() => VehicleDatabase.Load(Path.Combine(Path.GetTempPath(), "klemme15-no-overrides")));
        foreach (var (en, de) in Db.Vehicles.SelectMany(v => v.Models).Zip(db.Vehicles.SelectMany(v => v.Models)))
        {
            Assert.Equal(en.Id, de.Id);
            Assert.DoesNotMatch(@"\b(inline|turbo|from|before|outside|then|to|markets)\b", de.Engine + " " + de.Years);
            Assert.Equal(Regex.Match(en.Engine, @"(\d\.\d)\s*L").Value, Regex.Match(de.Engine, @"(\d\.\d)\s*L").Value);
            Assert.Equal(Regex.Matches(en.Years, @"\d{4}").Select(m => m.Value).Order(), Regex.Matches(de.Years, @"\d{4}").Select(m => m.Value).Order());
        }
        Assert.Equal(VehicleSearch.Find(Db.Vehicles, "2011 328i").Matches.Select(m => m.Model.Id), VehicleSearch.Find(db.Vehicles, "2011 328i").Matches.Select(m => m.Model.Id));
    }

    [Fact]
    public void Names_that_files_and_rules_are_matched_by_stay_English()
    {
        InGerman(() =>
        {
            Assert.Equal("Coolant temperature (°C)", SignalLabels.Header("coolant"));
            Assert.Equal("Kühlmitteltemperatur (°C)", SignalLabels.ShownHeader("coolant"));
            Assert.Equal("Engine speed (rpm)", SignalLabels.Header("rpm"));
            Assert.Equal("Motordrehzahl (U/min)", SignalLabels.ShownHeader("rpm"));
            Assert.Equal("Laufunruhe Zylinder 3", SignalLabels.Shown("rough3"));
            Assert.Equal("Laufunruhe Zylinder 3", SignalLabels.ShownColumn(SignalLabels.Name("rough3")));
            Assert.Equal("Engine speed", Obd2.Pids.Single(p => p.Key == "rpm").Name);
            Assert.All(TriggerPresets.Templates, t => Assert.NotEqual(t.Title, t.ShownTitle));
            Assert.All(CodingToggles.All, t => Assert.NotEqual(t.Title, t.ShownTitle));
            Assert.Equal("Oxygen sensors and mixture", ReadingLabels.GroupOf("STATUS_LAMBDA", null));
            Assert.True(CableCheck.IsNoFile(CableCheck.EdiabasNoFile + " (D_0012)."));
            return true;
        });
    }

    /// <summary>What to do after a refusal is decided from the message, so the German has to keep EDIABAS's own names.</summary>
    [Fact]
    public void A_refusal_is_recognised_in_German_too()
    {
        var texts = DbText.FilesFor("de").Single(f => f.File == DbText.CoreFile).Texts;
        foreach (var (english, german) in texts)
            Assert.True(ModuleRefusals.Classify(english) == ModuleRefusals.Classify(german), english);
    }
}

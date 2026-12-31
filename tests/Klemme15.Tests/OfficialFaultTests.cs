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

using System.Formats.Tar;
using System.IO.Compression;
using System.Text;
using Klemme15.Core;
using Klemme15.Data;
using Xunit;

namespace Klemme15.Tests;

public class OfficialFaultTests
{
    /// <summary>In-memory stand-in for a user's BMW data. Texts are invented for the tests.</summary>
    private sealed class FakeSource(string name = "fake") : IOfficialFaultSource
    {
        public readonly Dictionary<string, Dictionary<int, OfficialEntry>> Codes = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string[]> Engines = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string[]> Parts = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string> Families = [];
        public string Name => name;
        public string? FamilyOfPart(string part) => Families.GetValueOrDefault(part);
        public readonly Dictionary<string, int[]> Indexes = new(StringComparer.OrdinalIgnoreCase);
        public IReadOnlyCollection<int> IndexesOf(string variant) => Indexes.GetValueOrDefault(variant) ?? [];
        public bool HasVariant(string variant) => Codes.ContainsKey(variant);
        public OfficialEntry? Lookup(string variant, int code) => Codes.GetValueOrDefault(variant)?.GetValueOrDefault(code);
        public IReadOnlyCollection<string> EnginesOf(string variant) => Engines.GetValueOrDefault(variant) ?? [];
        public IReadOnlyCollection<string> PartNumbersOf(string variant) => Parts.GetValueOrDefault(variant) ?? [];
    }

    private static readonly EcuDefinition Dsc = new()
    {
        Id = "E9x.DSC", Name = "DSC", Address = 0x29, Protocol = BusProtocol.BmwFast, Variants = ["dsc_a", "dsc_b"],
    };

    private static FakeSource TwoDscs()
    {
        var s = new FakeSource();
        s.Codes["dsc_a"] = new() { [0x5E1A] = new("5E1A - Text A auf Deutsch.", "5E1A - text A in English.") };
        s.Codes["dsc_b"] = new() { [0x5E1A] = new("5E1A - Ganz anderer Text B.", null) };
        s.Parts["dsc_b"] = ["6789012"];
        return s;
    }

    [Fact]
    public void Same_code_on_two_variants_shows_the_first_and_lists_the_other()
    {
        var m = OfficialLookup.Find([TwoDscs()], Dsc, null, null, "5E1A")!;
        Assert.Equal("DSC_A", m.Variant);
        Assert.False(m.VariantConfirmed);
        Assert.Single(m.Alternatives);
        Assert.StartsWith("DSC_B: ", m.Alternatives[0]);
    }

    [Fact]
    public void A_head_unit_gets_the_texts_of_its_own_kind()
    {
        // An owner's CCC got the text of a plain radio, which answers at the same address and numbers its faults differently.
        var unit = Dsc with { Id = "E9x.CIC", Address = 0x63, Variants = ["radio", "ccc"] };
        var s = new FakeSource();
        s.Codes["radio"] = new() { [0xE1CF] = new("Text of the radio", null) };
        s.Codes["ccc"] = new() { [0xE1CF] = new("Text of the CCC", null) };
        s.Indexes["radio"] = [0x900];
        s.Indexes["ccc"] = [0x6F0];
        byte[] answer = [0x00, 0x00, 0x09, 0x12, 0x34, 0x56, 0x00, 0x13, 0x06, 0xF0, 0x00, 0x00, 0x20, 0x10, 0x06, 0x11, 0x00];
        var m = OfficialLookup.Find([s], unit, Klemme15.Protocols.NativeBackend.ParseKwpIdent(answer), null, "E1CF")!;
        Assert.Equal("CCC", m.Variant);
        Assert.True(m.VariantConfirmed);
        Assert.Empty(m.Alternatives);

        s.Codes["ccc"].Clear();   // no text of its own: none, rather than the radio's
        Assert.Null(OfficialLookup.Find([s], unit, Klemme15.Protocols.NativeBackend.ParseKwpIdent(answer), null, "E1CF"));
    }

    [Fact]
    public void The_variant_index_is_read_from_the_variants_own_file()
    {
        var dir = Directory.CreateTempSubdirectory("k15-index").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "variants"));
            File.WriteAllText(Path.Combine(dir, "variants", "ccc.json"), """{"dtcs":[],"routes":[{"sgbd_index":"0x6F0"},{"sgbd_index":null}]}""");
            Assert.Equal([0x6F0], new UnifiedDbSource(dir).IndexesOf("ccc"));   // no ecu-index.json in older downloads
            Assert.Empty(new UnifiedDbSource(dir).IndexesOf("other"));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void Part_number_from_the_module_confirms_the_variant()
    {
        var m = OfficialLookup.Find([TwoDscs()], Dsc, new EcuIdentity { PartNumber = "6 789 012" }, null, "5E1A")!;
        Assert.Equal("DSC_B", m.Variant);
        Assert.True(m.VariantConfirmed);
    }

    [Fact]
    public void Variant_named_by_EDIABAS_wins()
    {
        var m = OfficialLookup.Find([TwoDscs()], Dsc, new EcuIdentity { Variant = "DSC_B" }, null, "0x5E1A")!;
        Assert.Equal("DSC_B", m.Variant);
        Assert.True(m.VariantConfirmed);
    }

    [Fact]
    public void Engine_computer_prefers_the_exact_engine_code()
    {
        var dme = Dsc with { Id = "E9x.DME", Variants = ["dme_new", "dme_old", "dme_diesel"] };
        var s = new FakeSource();
        foreach (var v in dme.Variants) s.Codes[v] = new() { [0x2A82] = new($"Text {v}", null) };
        s.Engines["dme_new"] = ["N52KP", "N51"];
        s.Engines["dme_old"] = ["N52"];
        s.Engines["dme_diesel"] = ["N47"];
        var m = OfficialLookup.Find([s], dme, null, "N52", "2A82")!;
        Assert.Equal("DME_OLD", m.Variant);
        Assert.DoesNotContain(m.Alternatives, a => a.StartsWith("DME_DIESEL", StringComparison.Ordinal));
    }

    [Fact]
    public void An_E46_MRS3_airbag_module_never_gets_the_MRS4_texts()
    {
        // The user's data has only the MRS4 table; the car in issue #40 has an MRS3 (part 6905491), whose 11 means
        // something else. Its part number rules the MRS4 table out; an MRS4 part still gets it, confirmed.
        var mrs = VehicleDatabase.Load(Path.Combine(Path.GetTempPath(), "klemme15-no-overrides")).Modules.Single(m => m.Id == "E46.MRS");
        var s = new FakeSource();
        s.Codes["mrs4"] = new() { [0x11] = new("Text MRS4", null) };
        Assert.Null(OfficialLookup.Find([s], mrs, new EcuIdentity { PartNumber = "6905491" }, null, "11"));
        var mrs4 = OfficialLookup.Find([s], mrs, new EcuIdentity { PartNumber = "6912755" }, null, "11")!;
        Assert.Equal("MRS4", mrs4.Variant);
        Assert.True(mrs4.VariantConfirmed);
        Assert.NotNull(OfficialLookup.Find([s], mrs, null, null, "11"));   // unknown part: as before
    }

    [Theory]
    [InlineData("2A82 Einlass-VANOS", "2A82", "Einlass-VANOS")]
    [InlineData("5E1A - CAN DME/DDE Signal Fehler.", "5E1A", "CAN DME/DDE Signal Fehler")]
    [InlineData("1234 Text that starts with another number", "2A82", "1234 Text that starts with another number")]
    [InlineData("Radgeschwindigkeit &lt; 300km/h", "0001", "Radgeschwindigkeit < 300km/h")]
    public void Clean_removes_only_the_repeated_code(string text, string code, string expected) =>
        Assert.Equal(expected, OfficialLookup.Clean(text, code));

    [Theory]
    [InlineData("Lambdasonde nach Katalysator, Alterung", "Oxygen sensor after catalytic converter, ageing")]
    [InlineData("Verbrennungsaussetzer, Zylinder 2: Einspritzabschaltung", "Misfire, cylinder 2: fuel cut-off")]
    [InlineData("Kurbelwellensensor, Signal", "Crankshaft sensor, signal")]
    [InlineData("FEHLER_EXTERNAL_WATCHDOG", "Fault external watchdog")]
    [InlineData("Batteriesensor: Signalübertragung", "Battery sensor: signal transmission")]
    [InlineData("Begrenzungslicht links (E60, E65), aussen (E60-Halogen), defekt", "Side light left (E60, E65), outer (E60-halogen), defective")]
    [InlineData("Zusatzfahrtrichtungsanzeiger links defekt", "Additional turn signal left defective")]
    [InlineData("AHM Nebellicht", "AHM fog light")]
    [InlineData("Kabelbruch extern", "Broken wire external")]
    [InlineData("FH_FTH_BEWEGUNGSFEHLER", "FH FTH movement fault")]
    [InlineData("FH_FTH_CAN_TEMPERATURFEHLER", "FH FTH CAN temperature fault")]
    [InlineData("STARTWITHOUTNORMING_FTH", "Started without initialisation FTH")]
    public void Glossary_translates_common_texts(string german, string english) =>
        Assert.Equal(english, GermanGlossary.Translate(german));

    [Fact]
    public void Polish_fixes_half_translated_English_and_leaves_English_alone()
    {
        Assert.Equal("Speed sensor right rear electrically defective", GermanGlossary.Polish("Drehzahlfuehler right rear electrically defective"));
        Assert.Equal("Steering angle sensor signal implausible offset", GermanGlossary.Polish("steering angle sensor signal implausible offset"));
    }

    [Fact]
    public void Glossary_gives_up_on_mostly_unknown_text() =>
        Assert.Null(GermanGlossary.Translate("Quatschwort Blubberding Fantasietext Signal"));

    [Fact]
    public void Describe_prefers_BMW_English_then_community_then_translated_German()
    {
        var db = VehicleDatabase.Load(Path.Combine(Path.GetTempPath(), "k15-none"));
        var dsc = db.Modules.First(m => m.Id == "E9x.DSC") with { Variants = ["dsc_a", "dsc_b"] };
        var src = TwoDscs();
        src.Codes["dsc_a"][0x0001] = new("Lambdasonde nach Katalysator, Alterung", null);
        db.SetOfficialSources([src]);

        var en = db.Describe(new Fault { EcuId = dsc.Id, Code = "5E1A", Source = FaultSource.Bmw }, dsc, null, null);
        Assert.Equal("bmw-en", en.DescriptionOrigin);
        Assert.Equal("Text A in English", en.Description);
        Assert.Equal("Text A auf Deutsch", en.OfficialText);

        var de = db.Describe(new Fault { EcuId = dsc.Id, Code = "0001", Source = FaultSource.Bmw }, dsc, null, null);
        Assert.Equal("bmw-de-glossary", de.DescriptionOrigin);
        Assert.Equal("Oxygen sensor after catalytic converter, ageing", de.Description);

        var none = db.Describe(new Fault { EcuId = dsc.Id, Code = "FFFF", Source = FaultSource.Bmw }, dsc, null, null);
        Assert.Null(none.OfficialText);
    }

    [Fact]
    public void A_part_number_in_bmws_flash_records_keeps_the_engine_computer_in_its_family()
    {
        // Issue #41: an E91 318i (N46) with an MEV9.2, part 7565300, had its values read with the MEV17's table.
        var dme = new EcuDefinition
        {
            Id = "E9x.DME", Name = "DME", Address = 0x12, Protocol = BusProtocol.BmwFast, IsEngine = true,
            Variants = ["mev9n46l", "mev17n46", "mev9n46"],
        };
        var s = new FakeSource();
        foreach (var v in dme.Variants)
        {
            s.Codes[v] = new() { [0x2A70] = new("2A70 Testtext", null) };
            s.Engines[v] = ["N46"];
        }
        s.Families["7565300"] = "mev9n46";
        var identity = new EcuIdentity { PartNumber = "7565300" };

        var (candidates, _) = OfficialLookup.Candidates([s], dme, identity, "N46");
        Assert.Equal(["mev9n46l", "mev9n46"], candidates);
        // Only the MEV17 has a measurement table here: no readings rather than another engine computer's values.
        Assert.Null(OfficialLookup.ResolveVariant([s], dme, identity, "N46", v => v == "mev17n46"));
        // A part number the flash records don't list leaves the engine code to decide, as before.
        Assert.Equal("mev17n46", OfficialLookup.ResolveVariant([s], dme, new EcuIdentity { PartNumber = "7999999" }, "N46", v => v == "mev17n46"));

        // His engine computer also gave variant index 0x11 when it identified itself, which BMW's engine group file
        // gives to MEV9N46L alone among the petrol engine computers: that settles it, as it does for BMW's own tools.
        s.Indexes["mev9n46l"] = [0x1, 0x11];
        s.Indexes["mev9n46"] = [0x1];
        s.Indexes["mev17n46"] = [0x1];
        var exact = new EcuIdentity { PartNumber = "7565300", Raw = new Dictionary<string, string> { ["variantIndex"] = "11" } };
        var picked = OfficialLookup.Candidates([s], dme, exact, "N46");
        Assert.Equal(["mev9n46l"], picked.Candidates);
        Assert.True(picked.Confirmed);
        Assert.Equal("MEV9N46L", OfficialLookup.ConfirmedVariant([s], dme, exact, "N46"));
        Assert.Null(OfficialLookup.ConfirmedVariant([s], dme, identity, "N46"));   // two are possible: not certain enough for a reading map
        // The index works without the flash records too, and an index no candidate lists changes nothing.
        s.Families.Clear();
        picked = OfficialLookup.Candidates([s], dme, exact, "N46");
        Assert.Equal(["mev9n46l"], picked.Candidates);
        Assert.True(picked.Confirmed);
        var unknown = new EcuIdentity { PartNumber = "7999999", Raw = new Dictionary<string, string> { ["variantIndex"] = "7E" } };
        Assert.Equal(3, OfficialLookup.Candidates([s], dme, unknown, "N46").Candidates.Count);

        Assert.Equal("mev9n46", FaultDataDownload.FamilyPrefix("MV946"));
        Assert.Equal("mev17n46", FaultDataDownload.FamilyPrefix("mv1746"));
        Assert.Equal("me17n45", FaultDataDownload.FamilyPrefix("me1745"));
        Assert.Null(FaultDataDownload.FamilyPrefix("mev9n46"));
        Assert.Null(FaultDataDownload.FamilyPrefix("msv70"));
    }

    [Fact]
    public void Install_keeps_wanted_variants_and_reads_them()
    {
        static void Add(TarWriter tar, string name, string json)
        {
            var e = new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = new MemoryStream(Encoding.UTF8.GetBytes(json)) };
            tar.WriteEntry(e);
        }
        var archive = Path.Combine(Path.GetTempPath(), $"k15-{Guid.NewGuid():N}.tar.gz");
        using (var file = File.Create(archive))
        using (var gz = new GZipStream(file, CompressionLevel.Fastest))
        using (var tar = new TarWriter(gz))
        {
            Add(tar, "json/index.json", "{}");
            Add(tar, "json/variants/msv70.json", """{"sgbd":"msv70","chassis":["E60"],"dtcs":[{"code":"0x2A82","location_text":"2A82 Testtext","location_text_en":null,"source_table":"FORTTEXTE"}],"engines":[{"engine":"N52","engine_variant":"N52","relation":"engine_ecu"}],"hardware_numbers":[{"hwnr":"7551012"}]}""");
            Add(tar, "json/variants/g_only.json", """{"sgbd":"g_only","chassis":["G20"],"dtcs":[{"code":"0x01","location_text":"x"}]}""");
            Add(tar, "json/variants/e90_extra.json", """{"sgbd":"e90_extra","chassis":["E90"],"dtcs":[{"code":"0x01","location_text":"x"}]}""");
            Add(tar, "json/ecu-index.json", """[{"ecuGroup":"D_MOTOR","diagAddress":"0x12","sgbdIndex":"0x11","sgbd":"msv70"},{"sgbd":"msv70","sgbdIndex":"0x1"}]""");
            Add(tar, "json/variants/mv946.json", """{"sgbd":"mv946","chassis":[],"is_stub":1,"hardware_numbers":[{"hwnr":"7565300","at_name":"2L"}]}""");
            Add(tar, "json/variants/..evil.json", """{"sgbd":"evil","chassis":["E90"],"dtcs":[{"code":"0x01","location_text":"x"}]}""");
        }

        var folder = Path.Combine(Path.GetTempPath(), $"k15-db-{Guid.NewGuid():N}");
        var db = VehicleDatabase.Load(Path.Combine(Path.GetTempPath(), "k15-none"));
        try
        {
            Assert.Equal(3, FaultDataDownload.InstallFromFile(archive, db, folder));
            Assert.True(File.Exists(Path.Combine(folder, "variants", "msv70.json")));
            Assert.True(File.Exists(Path.Combine(folder, "variants", "e90_extra.json")));
            Assert.False(File.Exists(Path.Combine(folder, "variants", "g_only.json")));
            Assert.NotNull(FaultDataDownload.ReadManifest(folder));

            var src = new UnifiedDbSource(folder);
            Assert.Equal("2A82 Testtext", src.Lookup("MSV70", 0x2A82)!.Text);
            Assert.Contains("N52", src.EnginesOf("msv70"));
            Assert.Contains("7551012", src.PartNumbersOf("msv70"));
            Assert.Equal("mev9n46", src.FamilyOfPart("7565300"));   // the flash record is kept for this
            Assert.Equal(new[] { 0x1, 0x11 }, src.IndexesOf("msv70").Order().ToArray());   // and the variant index table
            Assert.Null(src.FamilyOfPart("7551012"));
        }
        finally
        {
            File.Delete(archive);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void Every_E9x_core_module_lists_variants()
    {
        var db = VehicleDatabase.Load(Path.Combine(Path.GetTempPath(), "k15-none"));
        foreach (var id in new[] { "E9x.DME", "E9x.DSC", "E9x.CAS", "E9x.KOMBI", "E9x.FRM", "E9x.JBE", "E9x.ACSM", "E46.DME", "E46.IKE" })
            Assert.NotEmpty(db.Modules.First(m => m.Id == id).Variants);
    }
}

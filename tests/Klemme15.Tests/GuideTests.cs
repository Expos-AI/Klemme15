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

using Klemme15.Core;
using Klemme15.Data;
using Xunit;

namespace Klemme15.Tests;

public class GuideTests
{
    private static readonly VehicleDatabase Db = VehicleDatabase.Load(Path.Combine(Path.GetTempPath(), "k15-none"));
    private static EcuDefinition M(string id) => Db.Modules.First(m => m.Id == id);

    private static string? GuideFor(string ecu, string code, string? text = null, FaultSource source = FaultSource.Bmw) =>
        Db.Guides.For(new Fault { EcuId = ecu, Code = code, Source = source, Description = text }, M(ecu))?.Id;

    [Fact]
    public void Guides_load_and_every_step_has_text()
    {
        Assert.True(Db.Guides.All.Count >= 10);
        Assert.All(Db.Guides.All, g => Assert.All(g.Steps, s => Assert.False(string.IsNullOrWhiteSpace(s.Text))));
    }

    [Theory]
    [InlineData("E9x.DME", "P0171", null, "mixture")]
    [InlineData("E9x.DME", "P0303", null, "misfire")]
    [InlineData("E9x.DME", "29CC", "Misfires were detected on more than one cylinder.", "misfire")]
    [InlineData("E9x.DME", "2A82", "The intake VANOS (camshaft timing) unit is stiff or mechanically stuck.", "vanos")]
    [InlineData("E9x.DSC", "5DC0", "Speed sensor right rear electrically defective", "wheel-speed")]
    [InlineData("E9x.DSC", "5E40", "Steering angle sensor signal implausible offset", "steering-angle")]
    [InlineData("E9x.KOMBI", "A3B9", "The cluster got a faulty or missing stability-control (DSC) status message on the CAN bus.", "bus")]
    [InlineData("E9x.ACSM", "93A0", "Airbag Beifahrer Zuendkreis", "airbag")]
    public void Faults_get_the_right_guide(string ecu, string code, string? text, string expected) =>
        Assert.Equal(expected, GuideFor(ecu, code, text, code.StartsWith('P') ? FaultSource.Obd2 : FaultSource.Bmw));

    [Fact]
    public void Junction_box_relay_and_footwell_faults_get_their_guides()
    {
        Assert.Equal("battery-drain", GuideFor("E9x.JBE", "A731", "Junction box reports a problem with the terminal 30g_f supply circuit."));
        Assert.Equal("frm3", GuideFor("E9x.KOMBI", "A3B4", "The cluster got a faulty lighting-status signal from the footwell module (FRM)."));
        Assert.Equal("trunk-harness", GuideFor("E9x.FRM", "9C9C", "Number plate light left: open circuit"));
    }

    [Fact]
    public void The_issue_40_E46s_faults_each_get_their_own_guide()
    {
        string? For(string ecu, string code, string text, string? variant = null) => Db.Guides.For(new Fault
        {
            EcuId = ecu, Code = code, Source = FaultSource.Bmw, Description = text,
            Details = variant is null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["variant"] = variant },
        }, M(ecu))?.Id;

        Assert.Equal("e46-seat-occupancy", For("E46.MRS", "1A", "Airbag module reports a fault with seat occupancy detection, sensor 1.", "MRS3"));
        Assert.Equal("e46-airbag-supply", For("E46.MRS", "11", "Airbag module reports a problem with its own supply voltage.", "MRS3"));
        Assert.Equal("e46-door-airbag", For("E46.MRS", "05", "Airbag module reports a fault in the circuit of the front left side airbag.", "MRS3"));
        Assert.Equal("e46-trunk-release", For("E46.GM5", "3D", "Tailgate release actuator"));
        // An MRS4 numbers its faults differently: its 11 is a rear belt tensioner, so it gets the general airbag guide.
        Assert.Equal("airbag", For("E46.MRS", "11", "Ignition circuit belt tensioner rear left", "MRS4"));
        // Every exact-fault guide says where its facts come from.
        Assert.All(Db.Guides.All.Where(g => g.FaultList.Count > 0), g => Assert.NotEmpty(g.SourceList));
    }

    [Theory]
    [InlineData("E46.GM5", "09", null, "e46-windows")]
    [InlineData("E46.GM5", "0D", null, "e46-window-strip")]
    [InlineData("E46.GM5", "28", null, "e46-door-locks")]
    [InlineData("E46.GM5", "33", null, "e46-wipers")]
    [InlineData("E46.DME", "77", "MS420DS0", "e46-ms42-throttle")]
    [InlineData("E46.DME", "CC", "MS420DS0", "e46-ms42-idle")]
    [InlineData("E46.DME", "08", "MS420DS0", "e46-ms42-air-mass")]
    [InlineData("E46.DME", "0A", "MS420DS0", "e46-ms42-coolant-sensor")]
    [InlineData("E46.DME", "A8", "MS420DS0", "e46-ms42-thermostat")]
    [InlineData("E46.DME", "53", "MS420DS0", "e46-ms42-cam-crank")]
    [InlineData("E46.DME", "EE", "MS420DS0", "misfire")]        // the general guides fit the rest, from the meaning's words
    [InlineData("E46.DME", "69", "MS420DS0", "vanos")]
    [InlineData("E46.DME", "F5", "MS420DS0", "secondary-air")]
    [InlineData("E46.DME", "19", "MS420DS0", "o2-heater")]
    [InlineData("E46.DME", "CA", "MS420DS0", "mixture")]
    public void Common_E46_faults_get_a_meaning_and_a_guide(string ecu, string code, string? variant, string expected)
    {
        var fault = new Fault
        {
            EcuId = ecu, Code = code, Source = FaultSource.Bmw,
            Details = variant is null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["variant"] = variant },
        };
        var described = Db.Describe(fault, M(ecu), null);
        Assert.Equal("community", described.DescriptionOrigin);
        Assert.Equal(expected, Db.Guides.For(described, M(ecu))?.Id);
    }

    [Fact]
    public void An_MS42_meaning_is_never_shown_for_another_engine_computer()
    {
        // The MS43 (M54) numbers its faults differently, and so may an engine computer whose part number isn't known.
        foreach (var details in new[] { new Dictionary<string, string>(), new Dictionary<string, string> { ["variant"] = "MS430DS0" } })
        {
            var fault = Db.ForEngine("M54") is IFaultDescriber d
                ? d.Describe(new Fault { EcuId = "E46.DME", Code = "A8", Source = FaultSource.Bmw, Details = details }, M("E46.DME"), null) : null;
            Assert.NotNull(fault);
            Assert.DoesNotContain("Thermostat", fault.Description);
            Assert.Null(Db.Guides.For(fault, M("E46.DME")));
            Assert.False(Db.Locate(fault, M("E46.DME"))!.IsComponent);
        }
        Assert.Null(Db.LookupBmw("E46.DME", "A8", "M52TU"));   // the engine alone doesn't prove it: a 320i can have either
        Assert.Equal("ms420ds0", M("E46.DME").VariantOfPart("7500255"));
    }

    [Fact]
    public void Reference_guides_have_sources_and_never_attach_to_faults()
    {
        var reference = Db.Guides.All.Where(g => g.ReferenceOnly).ToList();
        Assert.Contains(reference, g => g.Id == "where-is-it");
        Assert.All(Db.Guides.All.Where(g => g.Id is "where-is-it" or "fuses-and-power" or "battery-drain" or "frm3"), g => Assert.NotEmpty(g.SourceList));
        Assert.Null(GuideFor("E9x.FRM", "1234", "Where is the module located"));
    }

    [Fact]
    public void Whole_words_only_so_clean_is_not_lean() =>
        Assert.Null(GuideFor("E9x.DME", "1234", "Clean the throttle body"));

    [Fact]
    public void Engine_specific_steps_are_filtered()
    {
        var misfire = Db.Guides.All.First(g => g.Id == "misfire");
        Assert.True(misfire.StepsFor("N54").Count > misfire.StepsFor("M54").Count);
    }

    [Fact]
    public void Guide_steps_only_point_at_service_functions_that_exist()
    {
        var ids = ServiceLibrary.Load().All.Select(f => f.Id).ToHashSet(StringComparer.Ordinal);
        var links = Db.Guides.All.SelectMany(g => g.Steps).Where(s => s.Service is not null).ToList();
        Assert.Contains(links, s => s.Service == "valvetronic-learn");
        Assert.All(links, s => Assert.Contains(s.Service!, ids));
    }

    [Fact]
    public void No_guide_says_a_service_function_is_only_planned()
    {
        // Battery registration, the steering angle learn, the adaptation reset and the Valvetronic learn all exist.
        Assert.All(Db.Guides.All.SelectMany(g => g.Steps), s => Assert.DoesNotContain("planned", s.Text, StringComparison.OrdinalIgnoreCase));
    }
}

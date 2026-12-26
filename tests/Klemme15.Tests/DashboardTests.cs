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

using Klemme15.Dashboard;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Klemme15.Core;
using Klemme15.Data;
using Xunit;

namespace Klemme15.Tests;

[Collection("DbLanguage")]
public class DashboardTests
{
    private static string Root([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    [Fact]
    public void The_phone_dashboard_is_built_and_embedded()
    {
        var html = DashboardServer.Asset("index.html");
        Assert.NotNull(html);
        Assert.Contains("/dashboard.js", html!);
        var js = DashboardServer.Asset("dashboard.js");
        Assert.NotNull(js);
        Assert.True(js!.Length > 20_000, "the React bundle looks too small: run 'npm run build' in web/dashboard");
        // It only reads: no endpoint in it changes anything on the car.
        Assert.Contains("/live.json", js);
        Assert.DoesNotContain("/clear", js);
    }

    [Fact]
    public void The_pages_words_are_the_ones_the_server_translates()
    {
        var source = File.ReadAllText(Path.Combine(Root(), "web", "dashboard", "src", "main.tsx"));
        var used = Regex.Matches(source, @"\bt\(""((?:[^""\\]|\\.)*)""").Select(m => Regex.Unescape(m.Groups[1].Value)).Distinct().Order(StringComparer.Ordinal);
        Assert.Equal(PageTexts.All.Order(StringComparer.Ordinal), used);
    }

    [Theory]
    [InlineData("de", "Einstellungen")]
    [InlineData("bg", "Настройки")]
    [InlineData("ru", "Настройки")]
    public void The_page_comes_in_the_language_the_server_runs_in(string language, string settings)
    {
        var english = DashboardServer.Asset("index.html")!;
        Assert.Equal(english, PageTexts.Fill(english));
        try
        {
            DbText.Use(language);
            var page = PageTexts.Fill(english);
            Assert.Contains($"<html lang=\"{language}\">", page);
            Assert.DoesNotContain("Loading Klemme15", page);
            Assert.DoesNotContain("This page needs", page);
            var words = JsonSerializer.Deserialize<Dictionary<string, string>>(Regex.Match(page, "<script id=\"texts\" type=\"application/json\">(.*?)</script>").Groups[1].Value)!;
            Assert.Equal(PageTexts.All.Count, words.Count);
            Assert.Equal(settings, words["Settings"]);
        }
        finally { DbText.Use("en"); }
    }

    [Fact]
    public async Task In_German_the_server_adds_German_labels_and_keeps_the_fields_scripts_read()
    {
        var db = VehicleDatabase.Load(Path.Combine(Path.GetTempPath(), "klemme15-no-overrides"));
        var engine = db.FindVehicle("E9x")!.Modules.First(m => m.IsEngine);
        var car = new HeadlessServerTests.Car(663, new Fault { EcuId = engine.Id, Code = "P0171", Source = FaultSource.Obd2, State = FaultState.Stored });
        try
        {
            DbText.Use("de");
            await HeadlessServerTests.With(car, new DashboardOptions(HeadlessServerTests.FreePort()), async http =>
            {
                Assert.Contains("lang=\"de\"", await http.GetStringAsync(""));
                Assert.Contains("Motordrehzahl", WebUtility.HtmlDecode(await http.GetStringAsync("classic")));
                using var live = JsonDocument.Parse(await http.GetStringAsync("live.json"));
                var rpm = live.RootElement.GetProperty("values").GetProperty("rpm");
                Assert.Equal(("Engine speed", "rpm", "Motordrehzahl", "U/min"),
                    (rpm.GetProperty("name").GetString(), rpm.GetProperty("unit").GetString(), rpm.GetProperty("label").GetString(), rpm.GetProperty("unitLabel").GetString()));
                using var faults = JsonDocument.Parse(await http.GetStringAsync("faults"));
                var fault = faults.RootElement[0];
                Assert.Equal(("Stored", "CheckIt", "Gespeichert"), (fault.GetProperty("state").GetString(), fault.GetProperty("priority").GetString(), fault.GetProperty("stateLabel").GetString()));
                Assert.StartsWith("Gemisch zu mager", fault.GetProperty("description").GetString());
            }, db);
        }
        finally { DbText.Use("en"); }
    }
}

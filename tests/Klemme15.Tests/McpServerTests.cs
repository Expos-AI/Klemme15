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

using System.Text.Json.Nodes;
using Klemme15.CliTools;
using Klemme15.Data;
using Xunit;

namespace Klemme15.Tests;

[Collection("DbLanguage")]
public class McpServerTests
{
    private static async Task<List<JsonObject>> RunSessionAsync(params string[] requests)
    {
        var input = new StringReader(string.Join("\n", requests) + "\n");
        var output = new StringWriter();
        try
        {
            await using var server = new McpServer(input, output, new McpDefaults(Language: "en"));
            await server.RunAsync();
        }
        finally
        {
            DbText.Use("en");
        }
        return output.ToString()
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => JsonNode.Parse(line)!.AsObject())
            .ToList();
    }

    private static string Req(int id, string method, JsonObject? @params = null)
    {
        var obj = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["method"] = method,
        };
        if (@params is not null) obj["params"] = @params;
        return obj.ToJsonString();
    }

    private static string Call(int id, string name, JsonObject? args = null) =>
        Req(id, "tools/call", new JsonObject
        {
            ["name"] = name,
            ["arguments"] = args ?? new JsonObject(),
        });

    private static JsonObject ToolPayload(JsonObject response) =>
        JsonNode.Parse(response["result"]!["content"]![0]!["text"]!.GetValue<string>())!.AsObject();

    [Fact]
    public async Task Initialize_and_list_all_22_tools()
    {
        var responses = await RunSessionAsync(
            Req(1, "initialize", new JsonObject { ["protocolVersion"] = "2024-11-05" }),
            new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/initialized" }.ToJsonString(),
            Req(2, "tools/list"));

        Assert.Equal(2, responses.Count);
        Assert.Equal("klemme15", responses[0]["result"]!["serverInfo"]!["name"]!.GetValue<string>());
        Assert.Equal("2024-11-05", responses[0]["result"]!["protocolVersion"]!.GetValue<string>());

        var tools = responses[1]["result"]!["tools"]!.AsArray();
        Assert.Equal(22, tools.Count);
        var names = tools.Select(t => t!["name"]!.GetValue<string>()).ToHashSet();
        Assert.Contains("klemme15_scan", names);
        Assert.Contains("klemme15_clear_faults", names);
        Assert.Contains("klemme15_set_language", names);
        Assert.Contains("klemme15_run_read_job", names);
    }

    [Fact]
    public async Task Offline_tools_and_language_switching()
    {
        var responses = await RunSessionAsync(
            Call(1, "klemme15_list_vehicles", new JsonObject { ["vehicle"] = "E9x" }),
            Call(2, "klemme15_lookup_code", new JsonObject { ["moduleId"] = "E9x.DSC", ["code"] = "5E1A" }),
            Call(3, "klemme15_guides"),
            Call(4, "klemme15_set_language", new JsonObject { ["language"] = "de" }),
            Call(5, "klemme15_lookup_code", new JsonObject { ["moduleId"] = "E9x.DSC", ["code"] = "5E1A" }));

        Assert.All(responses, r => Assert.False(r["result"]!["isError"]!.GetValue<bool>()));
        Assert.Single(ToolPayload(responses[0])["vehicles"]!.AsArray());
        var enDesc = ToolPayload(responses[1])["description"]!.GetValue<string>();
        Assert.NotEmpty(ToolPayload(responses[2])["guides"]!.AsArray());
        Assert.Equal("de", ToolPayload(responses[3])["language"]!.GetValue<string>());
        var deDesc = ToolPayload(responses[4])["description"]!.GetValue<string>();
        Assert.NotEqual(enDesc, deDesc);
    }

    [Fact]
    public async Task Full_demo_diagnostic_flow_and_safety_gated_clear()
    {
        var responses = await RunSessionAsync(
            Call(1, "klemme15_connect", new JsonObject { ["demo"] = true, ["vehicle"] = "E9x", ["model"] = "325i" }),
            Call(2, "klemme15_status"),
            Call(3, "klemme15_scan"),
            Call(4, "klemme15_read_faults", new JsonObject { ["moduleId"] = "E9x.DME" }),
            Call(5, "klemme15_read_live", new JsonObject { ["samples"] = 1 }),
            Call(6, "klemme15_read_module_readings", new JsonObject { ["moduleId"] = "E9x.DME", ["listOnly"] = true }),
            Call(7, "klemme15_clear_faults", new JsonObject { ["moduleId"] = "E9x.DME", ["confirm"] = false }),
            Call(8, "klemme15_clear_faults", new JsonObject { ["moduleId"] = "E9x.DME", ["confirm"] = true }),
            Call(9, "klemme15_disconnect"));

        Assert.True(ToolPayload(responses[0])["connected"]!.GetValue<bool>());
        Assert.True(ToolPayload(responses[1])["demo"]!.GetValue<bool>());
        Assert.True(ToolPayload(responses[2])["respondingEcus"]!.GetValue<int>() > 0);
        Assert.Equal("E9x.DME", ToolPayload(responses[3])["module"]!["id"]!.GetValue<string>());
        Assert.Single(ToolPayload(responses[4])["samples"]!.AsArray());
        Assert.False(responses[5]["result"]!["isError"]!.GetValue<bool>());
        // confirm: false must be refused
        Assert.True(responses[6]["result"]!["isError"]!.GetValue<bool>());
        // confirm: true succeeds and reads back
        Assert.False(responses[7]["result"]!["isError"]!.GetValue<bool>());
        Assert.True(ToolPayload(responses[8])["disconnected"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Run_read_job_refuses_write_and_flash_jobs()
    {
        var responses = await RunSessionAsync(
            Call(1, "klemme15_run_read_job", new JsonObject { ["sgbd"] = "dsc_87", ["job"] = "STEUERN_PUMPE" }),
            Call(2, "klemme15_run_read_job", new JsonObject { ["sgbd"] = "dsc_87", ["job"] = "FLASH_SCHREIBEN" }));

        Assert.True(responses[0]["result"]!["isError"]!.GetValue<bool>());
        Assert.True(responses[1]["result"]!["isError"]!.GetValue<bool>());
    }
}

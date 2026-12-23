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

using System.Text.Json;
using System.Text.RegularExpressions;
using Klemme15.Core;
using Klemme15.Data;
using Xunit;

namespace Klemme15.Tests;

[Collection("DbLanguage")]
public class BulgarianTextTests
{
    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props"))) dir = dir.Parent;
        return dir!.FullName;
    }

    [Fact]
    public void Bulgarian_words_use_only_Bulgarian_letters()
    {
        var files = new[] { Path.Combine("src", "Klemme15.App", "Strings", "bg"), Path.Combine("src", "Klemme15.Data", "db", "bg") }
            .SelectMany(d => Directory.EnumerateFiles(Path.Combine(Root(), d), "*.json")).ToList();
        Assert.True(files.Count > 25);
        var wrong = new List<string>();
        foreach (var f in files)
            foreach (var (key, text) in JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(f))!)
                // Letters Russian has and Bulgarian doesn't, or a Latin letter that looks Cyrillic inside a word (search wouldn't find it).
                if (Regex.IsMatch(text, "[ыэёЫЭЁ]") || Regex.IsMatch(text, @"[a-zA-Z][а-яА-Я]|[а-яА-Я][a-zA-Z]"))
                    wrong.Add($"{Path.GetFileName(f)}: {key} => {text}");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public void In_Bulgarian_the_tests_and_safety_refusals_read_Bulgarian()
    {
        try
        {
            DbText.Use("bg");
            Assert.Equal("bg", DbText.Language);
            Assert.Matches("[а-я]{4}", GuidedTests.All.Single(t => t.Id == "vanos").Title);
            Assert.StartsWith("DME: ", ModuleRefusals.Explain(RefusalKind.Busy, "DME"));
            Assert.Matches("[а-я]{4}", ModuleRefusals.Explain(RefusalKind.Busy, "DME"));
        }
        finally { DbText.Use("en"); }
    }
}

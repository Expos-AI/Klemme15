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

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace Klemme15.Tests;

/// <summary>
/// Keeps the README, roadmap and release notes honest: every release must have notes, every number the README quotes
/// must match the data, and every link between the docs must point at a file that exists. CI fails otherwise.
/// </summary>
public class DocsTests
{
    private static string Root([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));
    private static string Read(string relative) => File.ReadAllText(Path.Combine(Root(), relative));
    private static JsonElement Json(string db) => JsonDocument.Parse(Read(Path.Combine("src", "Klemme15.Data", "db", db))).RootElement;

    private static string Version => Regex.Match(Read("Directory.Build.props"), @"<Version>([^<]+)</Version>").Groups[1].Value;

    [Fact]
    public void The_safety_and_legal_notice_has_the_short_version_the_app_asks_people_to_read()
    {
        // The app builds its "Before you start" screen from the bullets under "## In short" in docs/LEGAL.md.
        var legal = Read(Path.Combine("docs", "LEGAL.md")).Replace("\r\n", "\n");   // Windows checkouts use CRLF
        var summary = Regex.Match(legal, @"## In short\n\n((?:- .+\n)+)").Groups[1].Value;
        Assert.InRange(summary.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length, 5, 10);
        foreach (var must in new[] { "no warranty", "own risk", "experimental", "never", "BMW", "affiliated" })
            Assert.Contains(must.ToLowerInvariant(), summary.ToLowerInvariant());
        Assert.True(Regex.IsMatch(summary, @"\bAI\b"), "the short version says AI tools help make Klemme15");
        Assert.Contains("docs/LEGAL.md", Read("README.md"));
        Assert.Contains("docs/LEGAL.md", Read(Path.Combine("docs", "index.html")));
        Assert.Contains("LEGAL.md", Read(Path.Combine("src", "Klemme15.App", "Klemme15.App.csproj")));
    }

    [Theory]
    [InlineData("de", "## Kurz gesagt")]
    [InlineData("bg", "## Накратко")]
    [InlineData("ru", "## Коротко")]
    public void The_translated_notice_says_everything_the_English_one_does(string language, string summary)
    {
        string[] Lines(params string[] path) => Read(Path.Combine(path)).Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var english = Lines("docs", "LEGAL.md");
        // A translation has one line more: that it's a translation and the English version is the one that counts.
        var translated = Lines("docs", language, "LEGAL.md").Where(l => !l.Contains("(../LEGAL.md)", StringComparison.Ordinal)).ToArray();
        Assert.Equal(Lines("docs", language, "LEGAL.md").Length - 1, translated.Length);
        Assert.Contains(summary, translated);   // the app builds its "Before you start" screen from it
        static string Kind(string line) => line.StartsWith("## ", StringComparison.Ordinal) ? "heading" : line.StartsWith("- ", StringComparison.Ordinal) ? "bullet" : "text";
        Assert.Equal(english.Select(Kind), translated.Select(Kind));
        static IEnumerable<string> Links(IEnumerable<string> lines) => lines.SelectMany(l => Regex.Matches(l, @"\]\((https?://[^)]+)\)").Select(m => m.Groups[1].Value));
        Assert.Equal(Links(english), Links(translated));
    }

    [Fact]
    public void ReleaseNotesStartWithThisVersion()
    {
        var notes = Read(Path.Combine(".github", "release-notes.md"));
        var first = Regex.Match(notes, @"\*\*New in ([0-9.]+):\*\*");
        Assert.True(first.Success, "release-notes.md needs a '**New in x.y.z:**' section");
        Assert.Equal(Version, first.Groups[1].Value);
        // One version per release page; the history lives in the changelog, newest first.
        Assert.Single(Regex.Matches(notes, @"\*\*(New in )?[0-9]+\.[0-9.]+:\*\*"));
        var changelog = Regex.Match(Read("CHANGELOG.md"), @"^## ([0-9.]+)", RegexOptions.Multiline);
        Assert.True(changelog.Success, "CHANGELOG.md needs a '## x.y.z' section");
        Assert.Equal(Version, changelog.Groups[1].Value);
    }

    // The website's languages: the English page is at the top, each translation in a folder of its own.
    private static readonly string[] SiteLanguages = ["en", "de", "bg", "ru"];
    private static string Site(string language, params string[] path) => Path.Combine(["docs", .. language == "en" ? Array.Empty<string>() : [language], .. path]);

    [Fact]
    public void The_website_says_whats_new_in_this_version_in_every_language()
    {
        // "New lately" under the download names the newest version, so a release updates it on every page.
        foreach (var language in SiteLanguages)
        {
            var html = Read(Site(language, "index.html"));
            Assert.Equal(Version, Regex.Match(html, @"data-news=""([0-9.]+)""").Groups[1].Value);
            Assert.Contains($"({Version})", html);
            Assert.Contains($"<html lang=\"{language}\">", html);
            // Each page links the notice in its own language (a translation links the English original, which counts).
            Assert.Contains(language == "en" ? "blob/main/docs/LEGAL.md" : $"blob/main/docs/{language}/LEGAL.md", html);
        }
    }

    [Theory]
    [InlineData("index.html")]
    [InlineData("e46-mac.html")]
    public void Every_language_of_a_website_page_has_the_same_parts_and_links(string file)
    {
        // Links to the other languages, to a translated file and up a folder differ on purpose.
        static List<string> Links(string html) => Regex.Matches(Regex.Replace(html, @"<a [^>]*hreflang=[^>]*>", ""), @"<(?:a|img|source|video)\b[^>]*?(?:href|src|poster)=""([^""]+)""")
            .Select(m => Regex.Replace(m.Groups[1].Value, @"^(\.\./)+|(?<=blob/main/docs/)(de|bg|ru)/", "")).OrderBy(l => l, StringComparer.Ordinal).ToList();
        static List<string> Parts(string html) => Regex.Matches(html[html.IndexOf("<body", StringComparison.Ordinal)..], @"<(section|h1|h2|h3|p|li|tr|td|th|dt|dd|figure|figcaption|button|text)\b").Select(m => m.Groups[1].Value).ToList();
        var english = Read(Site("en", file));
        foreach (var language in SiteLanguages)
        {
            var html = Read(Site(language, file));
            Assert.Equal(Parts(english), Parts(html));
            Assert.Equal(Links(english), Links(html));
            foreach (var other in SiteLanguages)
            {
                Assert.Contains($"<link rel=\"alternate\" hreflang=\"{other}\"", html);
                if (other != language) Assert.Matches($@"<a href=""[^""]+""[^>]* lang=""{other}"" hreflang=""{other}"">", html);
            }
        }
    }

    [Fact]
    public void Every_video_tutorial_is_there_and_linked()
    {
        var media = Path.Combine(Root(), "docs", "media", "learn");
        var lessons = Regex.Matches(Read(Path.Combine("tools", "Klemme15.Tutorials", "Lessons.cs")), "(?m)^\\s+new\\(\"([a-z0-9-]+)\", \\w+, \"").Select(m => m.Groups[1].Value).ToList();
        Assert.True(lessons.Count > 50);
        var page = Read(Path.Combine("docs", "learn", "index.html"));
        var list = Read(Path.Combine("docs", "TUTORIALS.md"));
        foreach (var id in lessons)
        {
            Assert.True(File.Exists(Path.Combine(media, id + ".mp4")), $"docs/media/learn/{id}.mp4 is missing");
            Assert.True(File.Exists(Path.Combine(media, id + ".jpg")), $"docs/media/learn/{id}.jpg is missing");
            Assert.Contains($"id=\"{id}\"", page);
            Assert.Contains($"learn/#{id})", list);
        }
        // Nothing left behind from a lesson that was renamed or dropped, and the pages that count the videos count right.
        Assert.Equal(lessons.Order(), Directory.GetFiles(media, "*.mp4").Select(f => Path.GetFileNameWithoutExtension(f)).Order());
        // Russian takes the singular after 101 ("101 короткий"), the plural after 67 ("67 коротких").
        foreach (var p in new[] { "README.md", "docs/ROADMAP.md", "docs/index.html", "docs/de/index.html", "docs/bg/index.html", "docs/ru/index.html" })
            Assert.Matches($"\\b{lessons.Count} (short|kurze|кратки|коротких|короткий)", Read(p));
    }

    [Fact]
    public void The_confirmed_cars_page_says_what_its_list_says()
    {
        var list = JsonDocument.Parse(Read(Path.Combine("docs", "confirmed", "cars.json"))).RootElement;
        var html = Read(Path.Combine("docs", "confirmed", "index.html"));
        var page = System.Net.WebUtility.HtmlDecode(html);
        var cars = list.GetProperty("cars").EnumerateArray().ToList();
        Assert.Equal(cars.Count, Regex.Matches(html, "<article class=\"car\">").Count);
        foreach (var text in cars.SelectMany(c => new[] { c.GetProperty("car"), c.GetProperty("by"), c.GetProperty("link") }
                     .Concat(c.GetProperty("confirmed").EnumerateArray()).Concat(c.GetProperty("waiting").EnumerateArray()))
                     .Concat(list.GetProperty("wanted").EnumerateArray().Select(w => w.GetProperty("family"))))
            Assert.True(page.Contains(text.GetString()!), $"docs/confirmed is out of date, run python3 scripts/build-confirmed-page.py: {text}");
        // Every claim but the maintainer's own car points at the report behind it, and nobody's VIN is on the page.
        Assert.All(cars.Where(c => c.GetProperty("by").GetString() != "Kindric Castro"), c => Assert.StartsWith("https://", c.GetProperty("link").GetString()));
        Assert.DoesNotMatch(@"\b[A-HJ-NPR-Z0-9]{17}\b", page);
        // A guided test the app calls confirmed is on a car in the list.
        Assert.All(Klemme15.Core.GuidedTests.Confirmed, t => Assert.Contains(cars, c => c.GetProperty("car").GetString() == t.Car && c.GetProperty("engineComputer").GetString() == t.EngineComputer));
        string[] words = ["one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve"];
        Assert.Contains($"lists {(cars.Count <= 12 ? words[cars.Count - 1] : cars.Count.ToString(System.Globalization.CultureInfo.InvariantCulture))} BMWs", Read("README.md"));
        Assert.Contains("/confirmed/</loc>", Read(Path.Combine("docs", "sitemap.xml")));
    }

    [Fact]
    public void The_report_form_has_the_boxes_the_app_fills_in()
    {
        // GitHub silently drops a value for a box that isn't there.
        var form = Read(Path.Combine(".github", "ISSUE_TEMPLATE", "beta-report.yml"));
        var url = Klemme15.Core.CarReport.Url(new() { Started = default, Backend = "", Ecus = [] }, "E46 330i", "1.0", "Mac", false, []);
        var boxes = Regex.Matches(url, @"&([a-z]+)=").Select(m => m.Groups[1].Value).Where(b => b != "title").ToList();
        Assert.Equal(["car", "version", "cable", "saw"], boxes);
        Assert.All(boxes, b => Assert.Contains($"id: {b}\n", form.Replace("\r\n", "\n")));
    }

    [Fact]
    public void Every_link_between_the_websites_pages_leads_somewhere()
    {
        var pages = SiteLanguages.SelectMany(l => new[] { Site(l, "index.html"), Site(l, "e46-mac.html"), Site(l, "fault-codes", "index.html"), Site(l, "fault-codes", "e46.html") })
            .Concat(Directory.GetFiles(Path.Combine(Root(), "docs", "help"), "*.html").Select(f => Path.GetRelativePath(Root(), f)));
        var dead = new List<string>();
        foreach (var page in pages)
            foreach (Match link in Regex.Matches(Read(page), @"(?:href|src|poster)=""(?!https?:|mailto:)([^""#]*)(?:#([^""]*))?"""))
            {
                var target = link.Groups[1].Value.Length == 0 ? page : Path.Combine(Path.GetDirectoryName(page)!, link.Groups[1].Value);
                if (link.Groups[1].Value.EndsWith('/')) target = Path.Combine(target, "index.html");
                if (!File.Exists(Path.Combine(Root(), target)) || (link.Groups[2].Length > 0 && !Read(target).Contains($"id=\"{link.Groups[2].Value}\"")))
                    dead.Add($"{page}: {link.Value}");
            }
        Assert.True(dead.Count == 0, string.Join(Environment.NewLine, dead));
    }

    [Fact]
    public void The_websites_help_pages_say_what_the_app_says_and_can_be_found()
    {
        var meanings = Json("bmw-codes.json").GetProperty("modules").EnumerateObject().SelectMany(m => m.Value.EnumerateObject())
            .SelectMany(c => (c.Value.ValueKind == JsonValueKind.Array ? c.Value.EnumerateArray().ToArray() : [c.Value]).Select(x => c.Name + " " + x.GetProperty("text").GetString())).ToHashSet();
        var sitemap = Read(Path.Combine("docs", "sitemap.xml"));
        var home = Read(Site("en", "index.html"));
        var files = Directory.GetFiles(Path.Combine(Root(), "docs", "help"), "*.html").Select(f => Path.GetFileName(f)!).ToList();
        Assert.Contains("index.html", files);
        foreach (var file in files)
        {
            var html = Read(Path.Combine("docs", "help", file));
            foreach (Match row in Regex.Matches(html, @"<tr><th scope=""row"">([^<]+)</th><td>(.*?)</td></tr>"))
                Assert.True(meanings.Contains(System.Net.WebUtility.HtmlDecode($"{row.Groups[1].Value} {row.Groups[2].Value}")), $"docs/help/{file} is out of date, run python3 scripts/build-help-pages.py: {row.Value}");
            Assert.Contains($"/help/{(file == "index.html" ? "" : file)}</loc>", sitemap);
            if (file != "index.html") Assert.Contains($"help/{file}\"", home);
        }
    }

    [Fact]
    public void The_websites_fault_code_pages_say_what_the_app_says()
    {
        foreach (var language in SiteLanguages)
            foreach (var (file, older) in new[] { ("index.html", false), ("e46.html", true) })
            {
                var folder = Site(language, "fault-codes");
                var translated = language == "en" ? default : Json(Path.Combine(language, "bmw-codes.json"));
                var expected = new List<string>();
                foreach (var module in Json("bmw-codes.json").GetProperty("modules").EnumerateObject())
                {
                    if ((module.Name.StartsWith("E46.", StringComparison.Ordinal) || module.Name.StartsWith("E39.", StringComparison.Ordinal)) != older) continue;
                    foreach (var code in module.Value.EnumerateObject())
                        foreach (var entry in code.Value.ValueKind == JsonValueKind.Array ? code.Value.EnumerateArray().ToArray() : [code.Value])
                        {
                            string Say(string english) => language == "en" ? english : translated.GetProperty(english).GetString()!;
                            var line = code.Name + " " + Say(entry.GetProperty("text").GetString()!) + " " + (entry.TryGetProperty("hint", out var hint) ? Say(hint.GetString()!) : "");
                            var versions = entry.TryGetProperty("variants", out var v) ? v.GetArrayLength() : 1;
                            expected.AddRange(Enumerable.Repeat(line.Trim(), versions));
                        }
                }
                // What follows the hint in the same paragraph (engines, "one source so far") isn't part of the comparison.
                var rows = Regex.Matches(Read(Path.Combine(folder, file)), @"<div class=""code""><b>([^<]+)</b><div><p>(.*?)</p>(?:<p>(.*?)</p>)?</div></div>")
                    .Select(m => System.Net.WebUtility.HtmlDecode($"{m.Groups[1].Value} {m.Groups[2].Value} {m.Groups[3].Value}")).ToList();
                Assert.Equal(expected.Count, rows.Count);
                var missing = expected.GroupBy(e => e).Where(g => rows.Count(r => r.StartsWith(g.Key, StringComparison.Ordinal)) < g.Count()).Select(g => g.Key).ToList();
                Assert.True(missing.Count == 0, $"{folder}/{file} is out of date, run python3 scripts/build-code-pages.py: {string.Join(" | ", missing.Take(3))}");
            }
    }

    [Fact]
    public void ReadmeNumbersMatchTheData()
    {
        var readme = Read("README.md");
        var roadmap = Read(Path.Combine("docs", "ROADMAP.md"));
        var service = Json("service.json").GetProperty("functions").GetArrayLength();
        var cc = Json("check-control.json").GetProperty("messages").GetArrayLength();
        var obd = Json("obd-generic.json").GetProperty("codes").EnumerateObject().Count();
        var bmw = Json("bmw-codes.json").GetProperty("modules").EnumerateObject().Sum(m => m.Value.EnumerateObject().Count());
        var modules = Json("modules.json").GetProperty("modules").EnumerateArray().Select(m => m.GetProperty("id").GetString()!.Split('.')[0]).ToList();

        void Says(string doc, string text, string name) => Assert.True(doc.Contains(text), $"{name} should say \"{text}\" (the data changed: update the doc)");
        Says(readme, $"{service} functions", "README");
        Says(roadmap, $"{service} service functions", "ROADMAP");
        Says(readme, $"{cc} messages", "README");
        Says(readme, bmw.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " BMW codes", "README");
        Says(readme, obd.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " standard OBD-II codes", "README");
        Says(readme, $"{modules.Count(m => m == "E9x")} E90-family modules", "README");
        Says(readme, $"{modules.Count(m => m == "E46")} E46 modules", "README");
    }

    [Fact]
    public void EveryLinkBetweenTheDocsWorks()
    {
        var docs = new[] { "README.md", "CONTRIBUTING.md", "PRIVACY.md", "SECURITY.md" }
            .Concat(Directory.GetFiles(Path.Combine(Root(), "docs"), "*.md").Select(f => Path.GetRelativePath(Root(), f)));
        var broken = new List<string>();
        foreach (var doc in docs.Where(d => File.Exists(Path.Combine(Root(), d))))
        {
            var dir = Path.GetDirectoryName(Path.Combine(Root(), doc))!;
            foreach (Match m in Regex.Matches(Read(doc), @"\]\(([^)\s]+)\)|srcset=""([^""]+)""|src=""([^""]+)"""))
            {
                var target = new[] { m.Groups[1], m.Groups[2], m.Groups[3] }.First(g => g.Success).Value;
                if (target.StartsWith("http") || target.StartsWith('#') || target.StartsWith("mailto:")) continue;
                var path = target.Split('#')[0];
                if (!File.Exists(Path.Combine(dir, path)) && !Directory.Exists(Path.Combine(dir, path))) broken.Add($"{doc}: {target}");
            }
        }
        Assert.True(broken.Count == 0, "Broken links: " + string.Join(", ", broken));
    }
}

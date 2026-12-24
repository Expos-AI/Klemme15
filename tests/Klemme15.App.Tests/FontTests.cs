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
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Klemme15.App.Services;
using Xunit;

namespace Klemme15.App.Tests;

/// <summary>Barlow has no Cyrillic, so Sofia Sans stands behind it for Bulgarian and Russian, in the same weights.</summary>
public class FontTests : AppTest
{
    [Theory]
    [InlineData("UiFont", "Barlow", "Sofia Sans", new[] { 400, 500, 600, 700 })]
    [InlineData("DisplayFont", "Barlow Semi Condensed", "Sofia Sans Semi Condensed", new[] { 500, 600, 700 })]
    [InlineData(null, "Barlow", "Sofia Sans", new[] { 400, 500, 600, 700 })]   // text drawn in code
    public Task CyrillicIsDrawnInTheSameWeight(string? key, string latin, string cyrillic, int[] weights) => OnUi(() =>
    {
        var family = key is null ? AppFonts.Ui : (FontFamily)Application.Current!.FindResource(key)!;
        foreach (var weight in weights.Select(w => (FontWeight)w))
        {
            Assert.Equal((latin, weight), Used(family, weight, "Fehler"));
            Assert.Equal((cyrillic, weight), Used(family, weight, "Грешки"));
        }
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(AppFonts.Cyrillic, new[] { 400, 500, 600, 700 })]
    [InlineData("avares://Klemme15/Assets/Cyrillic/Narrow#Sofia Sans Semi Condensed", new[] { 500, 600, 700 })]
    public Task EveryBulgarianAndRussianLetterIsThere(string font, int[] weights) => OnUi(() =>
    {
        foreach (var weight in weights)
        {
            Assert.True(FontManager.Current.TryGetGlyphTypeface(new Typeface(new FontFamily(font), FontStyle.Normal, (FontWeight)weight), out var glyphs));
            Assert.Equal((FontWeight)weight, glyphs.Weight);
            Assert.Equal(FontSimulations.None, glyphs.FontSimulations);
            foreach (var c in Enumerable.Range(0x410, 64).Append('Ё').Append('ё').Append('№'))
                Assert.True(glyphs.TryGetGlyph((uint)c, out _), $"{font} {weight} has no {(char)c}");
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task RussianAndBulgarianGetTheirOwnLetterShapesWithoutChangingNumbers() => OnUi(() =>
    {
        try
        {
            var number = 1234.5.ToString("N1", CultureInfo.CurrentCulture);
            var date = new DateTime(2026, 12, 24).ToString("d", CultureInfo.CurrentCulture);
            var shapes = new Dictionary<string, ushort[]>();
            foreach (var language in new[] { "bg", "ru" })
            {
                Tr.Use(language);
                Assert.Equal(language, CultureInfo.CurrentCulture.TwoLetterISOLanguageName);
                Assert.Equal(number, 1234.5.ToString("N1", CultureInfo.CurrentCulture));
                Assert.Equal(date, new DateTime(2026, 12, 24).ToString("d", CultureInfo.CurrentCulture));
                using var layout = new TextLayout("длтв", new Typeface(AppFonts.Ui), 14, Brushes.White);
                shapes[language] = layout.TextLines[0].TextRuns.OfType<ShapedTextRun>().SelectMany(r => r.ShapedBuffer.Select(g => g.GlyphIndex)).ToArray();
            }
            Assert.Equal(4, shapes["ru"].Length);
            Assert.All(shapes["ru"].Zip(shapes["bg"]), p => Assert.NotEqual(p.First, p.Second));
        }
        finally { Tr.Use("en"); }
        return Task.CompletedTask;
    });

    /// <summary>The font and weight a text is really drawn with (some weights carry their name in the family's).</summary>
    private static (string Family, FontWeight Weight) Used(FontFamily family, FontWeight weight, string text)
    {
        using var layout = new TextLayout(text, new Typeface(family, FontStyle.Normal, weight), 14, Brushes.White);
        var used = Assert.Single(layout.TextLines[0].TextRuns.OfType<ShapedTextRun>().Select(r => r.ShapedBuffer.GlyphTypeface).Distinct());
        var name = used.FamilyName;
        foreach (var style in new[] { " Medium", " SemiBold" })
            if (name.EndsWith(style, StringComparison.Ordinal)) name = name[..^style.Length];
        return (name, used.Weight);
    }
}

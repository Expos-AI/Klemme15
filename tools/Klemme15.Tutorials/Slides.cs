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

using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;

namespace Klemme15.Tutorials;

/// <summary>Drawings for what happens outside the app: the cable, the car's plug, a computer's warnings, a terminal.</summary>
public static class Slides
{
    private static readonly IBrush Ink = Brush.Parse("#e6edf3"), Muted = Brush.Parse("#93a1af"), Lit = Brush.Parse("#8ccbea"), Line = Brush.Parse("#33475a"), Face = Brush.Parse("#1a2530"), Dark = Brush.Parse("#0c1218"), Amber = Brush.Parse("#f2a33a");

    private static T At<T>(T c, double x, double y) where T : Control { Canvas.SetLeft(c, x); Canvas.SetTop(c, y); return c; }

    /// <summary>A cable with its switch, the car's 16-pin plug and a laptop. Parts light up as the lesson names them.</summary>
    public sealed class Cable : Canvas
    {
        private readonly Border _knob = new() { Width = 92, Height = 44, CornerRadius = new CornerRadius(3), Background = Lit };
        private readonly Dictionary<int, Ellipse> _pins = [];
        private readonly TextBlock _says = Stage.Text("", 26, Ink), _k = Stage.Text("K-line", 22, Muted), _d = Stage.Text("D-CAN", 22, Muted);
        private readonly Border _laptop, _plug;
        private readonly Avalonia.Controls.Shapes.Path _wire;

        public Cable()
        {
            Width = 1200; Height = 900;
            _laptop = new Border { Width = 300, Height = 190, Background = Face, BorderBrush = Line, BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(3), Child = new TextBlock { Text = "Laptop", Foreground = Ink, FontSize = 24, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            Children.Add(At(_laptop, 70, 250));
            Children.Add(At(new Border { Width = 360, Height = 18, Background = Line, CornerRadius = new CornerRadius(3) }, 40, 440));
            _wire = new Avalonia.Controls.Shapes.Path { Stroke = Line, StrokeThickness = 10, Data = Geometry.Parse("M 370,400 C 460,400 440,520 520,520 L 560,520 M 800,520 L 850,520") };
            Children.Add(_wire);
            Children.Add(At(Stage.Text("USB", 20, Muted), 392, 352));
            // The cable's box with the switch.
            Children.Add(At(new Border { Width = 240, Height = 130, Background = Face, BorderBrush = Line, BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(3) }, 560, 455));
            Children.Add(At(new Border { Width = 200, Height = 52, Background = Dark, CornerRadius = new CornerRadius(3) }, 580, 482));
            Children.Add(At(_knob, 584, 486));
            Children.Add(At(_k, 594, 545)); Children.Add(At(_d, 698, 545));
            Children.Add(At(Stage.Text("K+DCAN cable with a switch", 20, Muted), 556, 415));
            // The car's plug: 16 pins, 1 to 8 on top, 9 to 16 below.
            _plug = new Border { Width = 310, Height = 150, Background = Face, BorderBrush = Line, BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(3) };
            Children.Add(At(_plug, 850, 445));
            for (var i = 1; i <= 16; i++)
            {
                double x = 868 + (i - 1) % 8 * 36, y = i <= 8 ? 475 : 535;
                var pin = new Ellipse { Width = 20, Height = 20, Fill = Dark, Stroke = Line, StrokeThickness = 2 };
                _pins[i] = pin;
                Children.Add(At(pin, x, y));
                Children.Add(At(Stage.Text(i.ToString(System.Globalization.CultureInfo.InvariantCulture), 13, Muted), x + 3, i <= 8 ? 454 : 558));
            }
            Children.Add(At(Stage.Text("The car's OBD plug, under the dashboard", 20, Muted), 830, 405));
            _says.Width = 1060;
            Children.Add(At(_says, 70, 90));
            Children.Add(At(Stage.Text("A drawing, not to scale", 15, Muted), 70, 850));
        }

        public void Say(string text) => _says.Text = text;
        public void Light(bool laptop = false, bool wire = false, bool plug = false)
        {
            _laptop.BorderBrush = laptop ? Lit : Line; _wire.Stroke = wire ? Lit : Line; _plug.BorderBrush = plug ? Lit : Line;
        }

        /// <summary>Slides the switch over. K-line connects pins 7 and 8; D-CAN talks over pins 6 and 14.</summary>
        public void Switch(Stage stage, bool kline)
        {
            double from = GetLeft(_knob), to = kline ? 584 : 684;
            for (var i = 1; i <= 10; i++) { SetLeft(_knob, from + (to - from) * i / 10); stage.Run(30); }
            _k.Foreground = kline ? Lit : Muted; _d.Foreground = kline ? Muted : Lit;
            foreach (var (n, pin) in _pins) pin.Fill = (kline ? n is 7 or 8 : n is 6 or 14) ? Lit : Dark;
        }
    }

    /// <summary>A computer's own window, drawn plainly: the words and the buttons are what matters.</summary>
    public static Control Window(string title, string text, params string[] buttons)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var b in buttons) row.Children.Add(new Button { Content = b, MinWidth = 120, FontSize = 18 });
        return new Panel
        {
            Children =
            {
                new Border
                {
                    Width = 760, Background = Face, BorderBrush = Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Padding = new Thickness(34),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Child = new StackPanel { Spacing = 22, Children = { Stage.Text(title, 28, Ink, FontWeight.SemiBold), Stage.Text(text, 20, Ink), row } },
                },
                new TextBlock { Text = "A drawing. Your computer's window looks different.", Foreground = Muted, FontSize = 15, Margin = new Thickness(40), VerticalAlignment = VerticalAlignment.Bottom },
            },
        };
    }

    public static Control Picture(string file, double height = 820) => new Image { Source = new Avalonia.Media.Imaging.Bitmap(file), Height = height, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>A terminal. The commands are really run and what's shown is what they answered.</summary>
    public sealed class Terminal : Border
    {
        private readonly TextBlock _text = new() { FontSize = 17, Foreground = Ink, LineHeight = 25, TextWrapping = TextWrapping.NoWrap, FontFamily = new FontFamily("Cascadia Mono, DejaVu Sans Mono, Consolas, monospace"), VerticalAlignment = VerticalAlignment.Bottom };
        private readonly List<string> _lines = [];

        public Terminal()
        {
            Background = Dark; Padding = new Thickness(34, 28); ClipToBounds = true;
            Child = _text;
        }

        private void Show(string? typing = null) => _text.Text = string.Join('\n', _lines.TakeLast(31).Concat(typing is null ? [] : [typing]));

        public void Type(Stage stage, string command)
        {
            for (var i = 0; i <= command.Length; i++) { Show("> " + command[..i] + "_"); stage.Run(28); }
            _lines.Add("> " + command);
            Show();
            stage.Run(300);
        }

        public void Print(Stage stage, IEnumerable<string> lines)
        {
            foreach (var l in lines) { _lines.Add(l.Length > 112 ? l[..111] + "…" : l); Show(); stage.Run(35); }
            _lines.Add("");
        }

        /// <summary>Types <c>klemme15 …</c>, runs it for real and prints its first lines.</summary>
        public void Klemme15(Stage stage, string arguments, int lines = 24, int skip = 0)
        {
            Type(stage, "klemme15 " + arguments);
            var output = Cli.Run(arguments);
            var shown = output.Skip(skip).Take(lines).ToList();
            if (output.Count > skip + lines) shown.Add("...");
            Print(stage, shown);
        }
    }
}

public static class Cli
{
    /// <summary>The folder the commands run in, so files they write land in a throwaway place.</summary>
    public static string Folder { get; set; } = ".";

    public static string Dll { get; set; } = "";

    public static ProcessStartInfo Command(string arguments) => new("dotnet", $"\"{Dll}\" {arguments}")
    {
        WorkingDirectory = Folder, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8, UseShellExecute = false,
        Environment = { ["KLEMME15_LANGUAGE"] = "en", ["KLEMME15_HOME"] = Folder, ["NO_COLOR"] = "1", ["DOTNET_SYSTEM_CONSOLE_ALLOW_ANSI_COLOR_REDIRECTION"] = "0" },
    };

    public static List<string> Run(string arguments, int timeoutMs = 90000)
    {
        using var p = Process.Start(Command(arguments))!;
        var output = p.StandardOutput.ReadToEndAsync();
        var errors = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(timeoutMs)) { p.Kill(true); throw new TimeoutException("klemme15 " + arguments + " didn't finish"); }
        if (p.ExitCode is not (0 or 3)) throw new InvalidOperationException($"klemme15 {arguments} ended with {p.ExitCode}: {errors.Result}");
        return output.Result.Replace("\r\n", "\n").TrimEnd('\n').Split('\n').Select(l => System.Text.RegularExpressions.Regex.Replace(l, "\x1b\\[[0-9;]*m", ""))
            // A progress line rewrites itself; only what it ended on is kept.
            .Select(l => l.Split('\r').LastOrDefault(x => x.Trim().Length > 0) ?? "").ToList();
    }
}

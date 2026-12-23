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
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Klemme15.App.Services;

namespace Klemme15.App.Controls;

/// <summary>
/// One line on the time chart: seconds from the start of its recording, and a value (or a gap) at each. A comparison
/// recording's line shares its channel's colour and scale and is dashed.
/// </summary>
public sealed record TimeSeries(string Name, string Unit, IReadOnlyList<double> Seconds, IReadOnlyList<double?> Values, int Colour, bool Compare, double Min, double Max);

/// <summary>
/// Values over time from a recording, each on its own scale (they rarely share a unit), with a cursor. Scroll to zoom
/// around the pointer, drag to pan, click to move the cursor, double-click to see the whole recording again.
/// </summary>
public sealed class TimeChart : Control
{
    public static readonly StyledProperty<IReadOnlyList<TimeSeries>?> SeriesProperty =
        AvaloniaProperty.Register<TimeChart, IReadOnlyList<TimeSeries>?>(nameof(Series));
    public static readonly StyledProperty<double> CursorProperty =
        AvaloniaProperty.Register<TimeChart, double>(nameof(Cursor), defaultBindingMode: BindingMode.TwoWay);
    public static readonly StyledProperty<IBrush?> GridProperty = AvaloniaProperty.Register<TimeChart, IBrush?>(nameof(Grid), Brushes.Gray);
    public static readonly StyledProperty<IBrush?> LabelProperty = AvaloniaProperty.Register<TimeChart, IBrush?>(nameof(Label), Brushes.Gray);
    public static readonly StyledProperty<IBrush?> Colour0Property = AvaloniaProperty.Register<TimeChart, IBrush?>(nameof(Colour0), Brushes.SkyBlue);
    public static readonly StyledProperty<IBrush?> Colour1Property = AvaloniaProperty.Register<TimeChart, IBrush?>(nameof(Colour1), Brushes.Orange);
    public static readonly StyledProperty<IBrush?> Colour2Property = AvaloniaProperty.Register<TimeChart, IBrush?>(nameof(Colour2), Brushes.IndianRed);
    public static readonly StyledProperty<IBrush?> Colour3Property = AvaloniaProperty.Register<TimeChart, IBrush?>(nameof(Colour3), Brushes.LightSteelBlue);

    static TimeChart()
    {
        AffectsRender<TimeChart>(SeriesProperty, CursorProperty, GridProperty, LabelProperty, Colour0Property, Colour1Property, Colour2Property, Colour3Property);
        SeriesProperty.Changed.AddClassHandler<TimeChart>((c, _) => c.ResetView());
    }

    public IReadOnlyList<TimeSeries>? Series { get => GetValue(SeriesProperty); set => SetValue(SeriesProperty, value); }
    public double Cursor { get => GetValue(CursorProperty); set => SetValue(CursorProperty, value); }
    public IBrush? Grid { get => GetValue(GridProperty); set => SetValue(GridProperty, value); }
    public IBrush? Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public IBrush? Colour0 { get => GetValue(Colour0Property); set => SetValue(Colour0Property, value); }
    public IBrush? Colour1 { get => GetValue(Colour1Property); set => SetValue(Colour1Property, value); }
    public IBrush? Colour2 { get => GetValue(Colour2Property); set => SetValue(Colour2Property, value); }
    public IBrush? Colour3 { get => GetValue(Colour3Property); set => SetValue(Colour3Property, value); }

    private const double Left = 12, Right = 12, Top = 30, Bottom = 22;
    private double _from, _to;          // the visible time window, seconds
    private Point? _press;
    private double _pressFrom, _pressTo;
    private bool _dragged;

    public TimeChart()
    {
        Focusable = true;
        ClipToBounds = true;
    }

    private (double Start, double End) Extent()
    {
        var s = Series;
        if (s is null || s.Count == 0) return (0, 1);
        double start = s.Where(x => x.Seconds.Count > 0).Select(x => x.Seconds[0]).DefaultIfEmpty(0).Min();
        double end = s.Where(x => x.Seconds.Count > 0).Select(x => x.Seconds[^1]).DefaultIfEmpty(1).Max();
        return (start, Math.Max(end, start + 1));
    }

    private void ResetView()
    {
        (_from, _to) = Extent();
        InvalidateVisual();
    }

    private Rect Plot => new(Left, Top, Math.Max(10, Bounds.Width - Left - Right), Math.Max(10, Bounds.Height - Top - Bottom));
    private double TimeAt(double x) => _from + (x - Plot.Left) / Plot.Width * (_to - _from);
    private double XAt(double t) => Plot.Left + (t - _from) / (_to - _from) * Plot.Width;

    private IBrush? ColourOf(int i) => (i % 4) switch { 0 => Colour0, 1 => Colour1, 2 => Colour2, _ => Colour3 };

    private FormattedText Text(string s, IBrush? brush) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Services.AppFonts.Ui), 11, brush);

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (Series is not { Count: > 0 }) return;
        var (start, end) = Extent();
        var at = TimeAt(e.GetPosition(this).X);
        var factor = e.Delta.Y > 0 ? 0.8 : 1.25;
        var span = Math.Clamp((_to - _from) * factor, 1, end - start);
        var ratio = (at - _from) / (_to - _from);
        _from = Math.Clamp(at - span * ratio, start, end - span);
        _to = _from + span;
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.ClickCount == 2) { ResetView(); e.Handled = true; return; }
        _press = e.GetPosition(this);
        _pressFrom = _from;
        _pressTo = _to;
        _dragged = false;
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_press is not { } press) return;
        var dx = e.GetPosition(this).X - press.X;
        if (Math.Abs(dx) < 3 && !_dragged) return;
        _dragged = true;
        var (start, end) = Extent();
        var span = _pressTo - _pressFrom;
        _from = Math.Clamp(_pressFrom - dx / Plot.Width * span, start, end - span);
        _to = _from + span;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_press is { } press && !_dragged && Plot.Contains(press)) Cursor = TimeAt(press.X);
        _press = null;
        e.Pointer.Capture(null);
    }

    public override void Render(DrawingContext context)
    {
        var series = Series;
        var b = Bounds;
        if (series is null || series.Count == 0 || b.Width < 80 || b.Height < 80) return;
        if (_to <= _from) ResetView();
        var plot = Plot;

        // Grid and the time axis.
        var gridPen = new Pen(Grid, 1);
        for (var i = 0; i <= 4; i++)
        {
            var y = plot.Top + plot.Height * i / 4;
            context.DrawLine(gridPen, new Point(plot.Left, y), new Point(plot.Right, y));
        }
        var span = _to - _from;
        var step = new[] { 0.5, 1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 1800 }.FirstOrDefault(s => span / s <= 8, 3600);
        for (var t = Math.Ceiling(_from / step) * step; t <= _to; t += step)
        {
            var x = XAt(t);
            context.DrawLine(gridPen, new Point(x, plot.Top), new Point(x, plot.Bottom));
            var label = Text(t >= 120 ? $"{(int)t / 60}:{(int)t % 60:00}" : $"{t:0.#} s", Label);
            context.DrawText(label, new Point(Math.Clamp(x - label.Width / 2, plot.Left, plot.Right - label.Width), plot.Bottom + 4));
        }

        // The lines, each on its own scale, thinned to about two points per pixel.
        using (context.PushClip(plot))
        {
            foreach (var s in series)
            {
                if (s.Values.Count == 0) continue;
                var range = s.Max - s.Min < 1e-9 ? 1 : s.Max - s.Min;
                double Y(double v) => plot.Bottom - (v - s.Min) / range * plot.Height * 0.9 - plot.Height * 0.05;
                var first = Math.Max(0, LowerBound(s.Seconds, _from) - 1);
                var last = Math.Min(s.Seconds.Count - 1, LowerBound(s.Seconds, _to) + 1);
                var every = Math.Max(1, (last - first) / (int)Math.Max(1, plot.Width * 2));
                var pen = new Pen(ColourOf(s.Colour), s.Compare ? 1.5 : 2, s.Compare ? new DashStyle([4, 3], 0) : null);
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    var open = false;
                    for (var i = first; i <= last; i += every)
                    {
                        if (s.Values[i] is not { } v) { if (open) { ctx.EndFigure(false); open = false; } continue; }
                        var p = new Point(XAt(s.Seconds[i]), Y(v));
                        if (!open) { ctx.BeginFigure(p, false); open = true; }
                        else ctx.LineTo(p);
                    }
                    if (open) ctx.EndFigure(false);
                }
                context.DrawGeometry(null, pen, g);
            }

            // The cursor.
            if (Cursor >= _from && Cursor <= _to)
            {
                var x = XAt(Cursor);
                context.DrawLine(new Pen(Label, 1), new Point(x, plot.Top), new Point(x, plot.Bottom));
            }
        }

        // Legend: each line's name and its value at the cursor.
        double lx = plot.Left;
        foreach (var s in series)
        {
            var v = ValueAt(s, Cursor);
            var text = $"{s.Name}{(s.Compare ? " " + Tr.Get("analyse.compared") : "")} {(v is { } d ? d.ToString(Math.Abs(d) >= 100 ? "0" : "0.##", CultureInfo.CurrentCulture) : "--")} {s.Unit}".TrimEnd();
            var label = Text(text, Label);
            if (lx + 24 + label.Width > b.Width) break;
            var pen = new Pen(ColourOf(s.Colour), 2, s.Compare ? new DashStyle([4, 3], 0) : null);
            context.DrawLine(pen, new Point(lx, 12), new Point(lx + 16, 12));
            context.DrawText(label, new Point(lx + 20, 12 - label.Height / 2));
            lx += 20 + label.Width + 16;
        }
    }

    /// <summary>The value at or just before the given second (null in a gap).</summary>
    public static double? ValueAt(TimeSeries s, double seconds)
    {
        if (s.Seconds.Count == 0) return null;
        var i = LowerBound(s.Seconds, seconds);
        if (i >= s.Seconds.Count || (i > 0 && s.Seconds[i] > seconds)) i--;
        return i >= 0 ? s.Values[i] : null;
    }

    /// <summary>The first index whose time is at or after <paramref name="t"/> (Count when none is).</summary>
    private static int LowerBound(IReadOnlyList<double> seconds, double t)
    {
        int lo = 0, hi = seconds.Count;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (seconds[mid] < t) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }
}

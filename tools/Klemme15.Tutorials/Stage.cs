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
using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Klemme15.Tutorials;

public sealed record Lesson(string Id, string Chapter, string Title, string Summary, Action Play, string Note = "Demo car, made-up values");

/// <summary>
/// The picture of a tutorial: the steps on the left, the app on the right. The app is the real one and gets real mouse
/// clicks and typing, so a lesson that names a button the app doesn't have, or one that's greyed out, fails instead of
/// showing something untrue.
/// </summary>
public sealed class Stage
{
    public const int Width = 1600, Height = 900, PanelWidth = 400, Fps = 20;
    private const double AppWidth = Width - PanelWidth, AppHeight = Height;

    private readonly Window _window;
    private readonly string _dir;
    private readonly bool _stills;
    private readonly Grid _camera = new() { Width = AppWidth, Height = AppHeight, RenderTransformOrigin = RelativePoint.TopLeft };
    private readonly ContentControl _slide = new() { IsVisible = false, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private readonly ContentControl _dialog = new() { IsVisible = false, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private readonly Canvas _overlay = new() { IsHitTestVisible = false, ClipToBounds = true };
    private readonly Polygon _cursor = new()
    {
        Points = [new(0, 0), new(0, 26), new(7, 20), new(12, 31), new(17, 29), new(12, 18), new(21, 18)],
        Fill = Brushes.White, Stroke = Brushes.Black, StrokeThickness = 1.6, IsVisible = false,
    };
    private readonly Ellipse _ripple = new() { StrokeThickness = 4, Stroke = Lit, IsVisible = false };
    private readonly StackPanel _steps = new() { Spacing = 18 };
    private readonly TextBlock _chapter = Text("", 17, Lit), _title = Text("", 32, Ink, FontWeight.SemiBold), _note = Text("", 15, Muted);
    private readonly Border _card = new() { Background = Back, IsVisible = false };

    private static readonly IBrush Back = Brush.Parse("#121a23"), Panel = Brush.Parse("#0c1218"), Ink = Brush.Parse("#e6edf3"), Muted = Brush.Parse("#93a1af"), Lit = Brush.Parse("#8ccbea"), Line = Brush.Parse("#263442");

    private Process? _ffmpeg;
    private Stream? _stdin;
    private byte[] _buffer = [];
    private int _frame, _step;
    private double _virtual, _holdUntil;
    private readonly Stopwatch _clock = new();
    private TimeSpan _last;
    private Lesson? _lesson;
    private readonly List<object> _list = [];

    // camera, cursor and ripple move in video time
    private Rect _view = new(0, 0, AppWidth, AppHeight), _from = new(0, 0, AppWidth, AppHeight), _to = new(0, 0, AppWidth, AppHeight);
    private double _viewStart = -10, _cursorStart = -10, _rippleStart = -10;
    private Point _cursorFrom = new(PanelWidth + 900, 700), _cursorTo = new(PanelWidth + 900, 700), _rippleAt;

    /// <summary>How fast what's recorded next plays (4 = four times as fast in the video).</summary>
    public double Speed { get; set; } = 1;

    public Stage(Window window, string dir, bool stills)
    {
        _window = window; _dir = dir; _stills = stills;
        var app = (Control)window.Content!;
        window.Content = null;
        _camera.Children.Add(app);
        _camera.Children.Add(_slide);
        _camera.Children.Add(_dialog);
        _overlay.Children.Add(_ripple);
        _overlay.Children.Add(_cursor);

        var head = new StackPanel { Spacing = 10, Margin = new Thickness(32, 34, 28, 0), Children = { _chapter, _title } };
        var foot = new StackPanel { Spacing = 6, Margin = new Thickness(32, 0, 28, 28), Children = { _note, Text("Klemme15, free and open source", 15, Muted) } };
        var body = new Border { Margin = new Thickness(32, 34, 28, 20), Child = _steps, ClipToBounds = true };
        var panel = new DockPanel { Background = Panel };
        DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom);
        panel.Children.Add(head); panel.Children.Add(foot); panel.Children.Add(body);

        // No background here: the window's own shows through, and it follows the theme.
        var stage = new Border { ClipToBounds = true, Child = _camera, BorderBrush = Line, BorderThickness = new Thickness(1, 0, 0, 0) };
        Grid.SetColumn(stage, 1);
        Grid.SetColumnSpan(_overlay, 2);
        Grid.SetColumnSpan(_card, 2);
        window.Content = new Grid { ColumnDefinitions = new ColumnDefinitions($"{PanelWidth},*"), Children = { panel, stage, _overlay, _card } };
        window.Width = Width; window.Height = Height;
    }

    public static TextBlock Text(string text, double size, IBrush brush, FontWeight weight = FontWeight.Normal) =>
        new() { Text = text, FontSize = size, Foreground = brush, FontWeight = weight, TextWrapping = TextWrapping.Wrap };

    // ------------------------------------------------------------ a lesson

    public void Begin(Lesson lesson)
    {
        _lesson = lesson;
        _frame = 0; _virtual = 0; _holdUntil = 0; _step = 0; Speed = 1;
        _list.Clear(); _steps.Children.Clear();
        _chapter.Text = lesson.Chapter; _title.Text = lesson.Title; _note.Text = lesson.Note;
        _cursor.IsVisible = false; _ripple.IsVisible = false;
        _view = _from = _to = new Rect(0, 0, AppWidth, AppHeight); _viewStart = -10;
        Slide(null);
        Dialog(null);
        _card.Child = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(140, 0), Spacing = 22,
            Children = { Text(lesson.Chapter, 28, Lit), Text(lesson.Title, 72, Ink, FontWeight.SemiBold), Text(lesson.Summary, 32, Muted) },
        };
        _card.IsVisible = true; _card.Opacity = 1;
        _clock.Restart(); _last = TimeSpan.Zero;
    }

    /// <summary>The title is on screen while this runs out; the lesson's own setup happens before it, unrecorded.</summary>
    private void OpenCard()
    {
        if (!_card.IsVisible) return;
        _last = _clock.Elapsed;
        if (!_stills) RunVideo(2.4);
        _card.IsVisible = false;
    }

    public void End()
    {
        FinishStep();
        if (_ffmpeg is not null)
        {
            _stdin!.Dispose();
            _ffmpeg.WaitForExit();
            var ok = _ffmpeg.ExitCode == 0;
            _ffmpeg = null;
            if (!ok) throw new InvalidOperationException("ffmpeg couldn't write the video");
        }
        var l = _lesson!;
        File.WriteAllText(System.IO.Path.Combine(_dir, l.Id + ".json"), JsonSerializer.Serialize(new
        {
            id = l.Id, chapter = l.Chapter, title = l.Title, summary = l.Summary, note = l.Note, seconds = Math.Round(_frame / (double)Fps, 1), steps = _list,
        }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }

    public void Abandon()
    {
        _stdin?.Dispose();
        _ffmpeg?.WaitForExit();
        _ffmpeg = null;
    }

    /// <summary>The next instruction. The one before stays up long enough to read first.</summary>
    public void Step(string text)
    {
        OpenCard();
        FinishStep();
        _step++;
        _list.Add(new { at = Math.Round(_virtual, 1), text });
        foreach (var old in _steps.Children) old.Opacity = 0.42;
        while (_steps.Children.Count > 2) _steps.Children.RemoveAt(0);
        var number = Text(_step.ToString(System.Globalization.CultureInfo.InvariantCulture), 24, Lit, FontWeight.SemiBold);
        var words = Text(text, 24, Ink);
        Grid.SetColumn(words, 1);
        _steps.Children.Add(new Grid { ColumnDefinitions = new ColumnDefinitions("34,*"), Children = { number, words } });
        _holdUntil = _virtual + 1.5 + text.Split(' ').Length * 0.33;
        Run(450);
    }

    private void FinishStep()
    {
        if (_step == 0) return;
        if (_stills)
        {
            _viewStart = _cursorStart = _rippleStart = -100;
            Run(120);
            using var shot = _window.CaptureRenderedFrame();
            shot?.Save(System.IO.Path.Combine(_dir, $"{_lesson!.Id}-{_step:00}.png"));
        }
        else if (_virtual < _holdUntil) RunVideo(_holdUntil - _virtual);
    }

    // ------------------------------------------------------------ time

    /// <summary>Records for this long.</summary>
    public void Run(int ms)
    {
        var until = _clock.Elapsed + TimeSpan.FromMilliseconds(_stills ? Math.Min(ms, 150) : ms);
        do Capture(); while (_clock.Elapsed < until);
    }

    private void RunVideo(double seconds)
    {
        var until = _virtual + seconds;
        var speed = Speed; Speed = 1;
        while (_virtual < until) Capture();
        Speed = speed;
    }

    public void Until(Func<bool> done, string what, int timeoutMs = 30000)
    {
        var start = _clock.Elapsed;
        while (!done())
        {
            if ((_clock.Elapsed - start).TotalMilliseconds > timeoutMs) throw new TimeoutException("never happened: " + what);
            Capture();
        }
    }

    /// <summary>Waits without recording.</summary>
    public void Quietly(Func<bool> done, string what, int timeoutMs = 60000)
    {
        var sw = Stopwatch.StartNew();
        while (!done())
        {
            if (sw.ElapsedMilliseconds > timeoutMs) throw new TimeoutException("never happened: " + what);
            Idle(20);
        }
        _last = _clock.Elapsed;
    }

    public void Idle(int ms)
    {
        var sw = Stopwatch.StartNew();
        do { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Thread.Sleep(8); } while (sw.ElapsedMilliseconds < ms);
        _last = _clock.Elapsed;
    }

    private static double Ease(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    private void Pose()
    {
        var k = Ease((_virtual - _viewStart) / 0.7);
        _view = new Rect(_from.X + (_to.X - _from.X) * k, _from.Y + (_to.Y - _from.Y) * k, _from.Width + (_to.Width - _from.Width) * k, _from.Height + (_to.Height - _from.Height) * k);
        var s = AppWidth / _view.Width;
        _camera.RenderTransform = new MatrixTransform(new Matrix(s, 0, 0, s, -_view.X * s, -_view.Y * s));
        var c = Ease((_virtual - _cursorStart) / 0.6);
        Canvas.SetLeft(_cursor, _cursorFrom.X + (_cursorTo.X - _cursorFrom.X) * c);
        Canvas.SetTop(_cursor, _cursorFrom.Y + (_cursorTo.Y - _cursorFrom.Y) * c);
        var r = (_virtual - _rippleStart) / 0.5;
        _ripple.IsVisible = r is >= 0 and < 1;
        if (!_ripple.IsVisible) return;
        var size = 24 + 56 * r;
        _ripple.Width = _ripple.Height = size; _ripple.Opacity = 1 - r;
        Canvas.SetLeft(_ripple, _rippleAt.X - size / 2); Canvas.SetTop(_ripple, _rippleAt.Y - size / 2);
    }

    private void Capture()
    {
        Pose();
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        var now = _clock.Elapsed;
        _virtual += (now - _last).TotalSeconds / Speed;
        _last = now;
        var due = (int)Math.Floor(_virtual * Fps) - _frame;
        if (due <= 0) { Thread.Sleep(4); return; }
        _frame += due;
        if (_stills) return;
        using var bitmap = _window.CaptureRenderedFrame();
        if (bitmap is null) return;
        using var fb = bitmap.Lock();
        var row = fb.Size.Width * 4;
        if (_ffmpeg is null)
        {
            _buffer = new byte[row * fb.Size.Height];
            _ffmpeg = Process.Start(new ProcessStartInfo("ffmpeg",
                $"-y -loglevel error -f rawvideo -pix_fmt {(fb.Format == PixelFormat.Rgba8888 ? "rgba" : "bgra")} -s {fb.Size.Width}x{fb.Size.Height} -r {Fps} -i - -c:v libx264 -preset veryfast -crf 14 -pix_fmt yuv420p \"{System.IO.Path.Combine(_dir, _lesson!.Id + ".mp4")}\"")
            { RedirectStandardInput = true, UseShellExecute = false })!;
            _stdin = _ffmpeg.StandardInput.BaseStream;
        }
        for (var y = 0; y < fb.Size.Height; y++) Marshal.Copy(fb.Address + y * fb.RowBytes, _buffer, y * row, row);
        for (var i = 0; i < due; i++) _stdin!.Write(_buffer);
    }

    // ------------------------------------------------------------ the camera

    public void LookAll() => Look(new Rect(0, 0, AppWidth, AppHeight));

    public void Look(Control c, double pad = 24)
    {
        Idle(20);
        if (c.TransformToVisual(_camera) is not { } m) return;
        Look(new Rect(c.Bounds.Size).TransformToAABB(m).Inflate(pad));
    }

    private void Look(Rect r)
    {
        const double closest = 1.65;
        var w = Math.Clamp(Math.Max(r.Width, r.Height * AppWidth / AppHeight), AppWidth / closest, AppWidth);
        var h = w * AppHeight / AppWidth;
        var x = Math.Clamp(r.Width > w ? r.X : r.Center.X - w / 2, 0, AppWidth - w);
        var y = Math.Clamp(r.Height > h ? r.Y : r.Center.Y - h / 2, 0, AppHeight - h);
        Pose();
        _from = _view; _to = new Rect(x, y, w, h); _viewStart = _stills ? -100 : _virtual;
        Run(750);
    }

    /// <summary>Zooms to the card a text is in, scrolling it into view first.</summary>
    public Control LookAt(string text, double pad = 24)
    {
        var card = Card(Find<TextBlock>(t => Same(t.Text, text)) ?? throw Missing("text", text));
        ScrollTo(card);
        Look(card, pad);
        return card;
    }

    // ------------------------------------------------------------ the mouse and the keyboard

    private Point Centre(Control c)
    {
        var at = new Point(Math.Min(c.Bounds.Width / 2, 160), c.Bounds.Height / 2);
        return c.TranslatePoint(at, _window) ?? throw new InvalidOperationException("a control isn't on screen");
    }

    public void Click(Control c)
    {
        // Waits for a button that's busy for a moment; one that stays greyed out is a mistake in the lesson.
        Until(() => c.IsEffectivelyEnabled, $"the control \"{Label(c)}\" can be used", 8000);
        ScrollTo(c, onlyIfHidden: true);
        if (c.TransformToVisual(_camera) is { } m && !_to.Inflate(-4).Contains(new Rect(c.Bounds.Size).TransformToAABB(m).Center)) LookAll();
        Pose();
        PointAt(Centre(c));
        Run(700);
        _cursorStart = -100;
        Pose();
        Idle(10);
        var p = Centre(c);
        _cursorTo = p; _rippleAt = p; _rippleStart = _virtual;
        var clicked = c is not Button;
        void Clicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => clicked = true;
        if (c is Button button) button.Click += Clicked;
        // On a slow computer the page can still be settling under the pointer: press again if the button didn't notice.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            _window.MouseMove(p);
            _window.MouseDown(p, MouseButton.Left);
            _window.MouseUp(p, MouseButton.Left);
            Run(350);
            if (clicked || !c.IsEffectivelyVisible || !c.IsEffectivelyEnabled) break;
            Console.WriteLine($"    the click on \"{Label(c)}\" didn't land, trying again");
            p = Centre(c);
        }
        if (c is Button b) b.Click -= Clicked;
    }

    private void PointAt(Point p)
    {
        _cursor.IsVisible = true;
        var k = Ease((_virtual - _cursorStart) / 0.6);
        _cursorFrom = new Point(_cursorFrom.X + (_cursorTo.X - _cursorFrom.X) * k, _cursorFrom.Y + (_cursorTo.Y - _cursorFrom.Y) * k);
        _cursorTo = p; _cursorStart = _virtual;
    }

    /// <summary>Points at something without clicking.</summary>
    public void Hover(Control c) { ScrollTo(c, onlyIfHidden: true); Pose(); PointAt(Centre(c)); Run(700); }

    /// <summary>Clicks the button, tick box or list entry with this text; inside one item's row if its data is given.</summary>
    public void Press(string text, object? of = null)
    {
        Control? hit = null;
        bool Match(Control b) => b is Button or ListBoxItem or RadioButton or CheckBox && Label(b) is var l && Same(l, text) && (of is null || Belongs(b, of));
        Until(() => (hit = Find<Control>(Match)) is not null, $"a button \"{text}\" on screen", 6000);
        Click(hit!);
    }

    /// <summary>Clicks the button that stands for this item (a module, a test, a search result).</summary>
    public void Pick(object item)
    {
        Control? hit = null;
        Until(() => (hit = Find<Control>(c => c is Button or ListBoxItem && ReferenceEquals(c.DataContext, item))) is not null, $"the entry for {item}", 6000);
        Click(hit!);
    }

    /// <summary>Clicks a box by the grey hint in it and types.</summary>
    public void Type(string hint, string text, int perChar = 70)
    {
        var box = Find<TextBox>(t => Same(t.Watermark?.ToString(), hint)) ?? throw Missing("text box", hint);
        Type(box, text, perChar);
    }

    public void Type(TextBox box, string text, int perChar = 70)
    {
        Click(box);
        box.SelectAll();
        if (box.Text?.Length > 0) _window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        foreach (var ch in text) { _window.KeyTextInput(ch.ToString()); Run(perChar); }
        Run(200);
        if (box.Text != text) throw new InvalidOperationException($"typed \"{text}\" but the box says \"{box.Text}\"");
    }

    /// <summary>Picks from a drop-down. The list itself opens in a window of its own, which can't be filmed, so the choice shows in the box.</summary>
    public void Choose(Func<ComboBox, bool> which, object item)
    {
        var box = Find(which) ?? throw Missing("drop-down for", item.ToString() ?? "");
        ScrollTo(box, onlyIfHidden: true);
        Hover(box);
        _rippleAt = Centre(box); _rippleStart = _virtual;
        box.SelectedItem = item;
        Run(500);
        if (!Equals(box.SelectedItem, item)) throw new InvalidOperationException($"the drop-down doesn't have {item}");
    }

    // ------------------------------------------------------------ slides and dialogs

    /// <summary>Covers the app with a drawing (a cable, a terminal), or shows the app again.</summary>
    public void Slide(Control? c)
    {
        _slide.Content = c is null ? null : new Border { Background = Back, Child = c };
        _slide.IsVisible = c is not null;
    }

    /// <summary>A window of the app or the computer, in front of the page.</summary>
    public void Dialog(Control? c)
    {
        _dialog.Content = c is null ? null : new Border { Background = Brush.Parse("#b0060a0e"), Child = c };
        _dialog.IsVisible = c is not null;
    }

    /// <summary>The first step is on screen (before that, the title covers everything).</summary>
    public bool Started => _step > 0;

    public bool DialogOpen => _dialog.IsVisible;

    // ------------------------------------------------------------ finding and scrolling

    private InvalidOperationException Missing(string what, string text) => new($"no {what} \"{text}\" on screen");

    private static bool Same(string? have, string want) => have is not null && (want.EndsWith('*') ? have.StartsWith(want[..^1], StringComparison.Ordinal) : have == want);

    private static bool Belongs(Control c, object of) =>
        ReferenceEquals(c.DataContext, of) || c.GetVisualAncestors().OfType<Control>().Any(a => ReferenceEquals(a.DataContext, of));

    private static string? Label(Control c) => c is ContentControl { Content: string s } ? s
        : c.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.IsVisible && !string.IsNullOrWhiteSpace(t.Text))?.Text;

    public T? Find<T>(Func<T, bool>? match = null) where T : Control =>
        // The front layer first: a dialog, then a slide, then the page.
        ((IEnumerable<Control>)(_dialog.IsVisible ? [_dialog] : _slide.IsVisible ? [_slide] : new Control[] { _camera }))
            .SelectMany(r => r.GetVisualDescendants()).OfType<T>().FirstOrDefault(x => x.IsEffectivelyVisible && x.Bounds.Width > 0 && (match?.Invoke(x) ?? true));

    public Control Card(Control c) =>
        c.GetVisualAncestors().OfType<Border>().FirstOrDefault(b => b.Classes.Contains("card") || b.Classes.Contains("panel")) ?? c;

    public void ScrollTo(Control c, double top = 90, bool onlyIfHidden = false)
    {
        foreach (var s in c.GetVisualAncestors().OfType<ScrollViewer>().Where(s => s.Extent.Height > s.Viewport.Height + 1).Take(1))
        {
            Idle(20);
            if (c.TranslatePoint(new Point(0, 0), s) is not { } at) continue;
            if (onlyIfHidden && at.Y >= 0 && at.Y + Math.Min(c.Bounds.Height, 60) <= s.Viewport.Height) continue;
            Scroll(s, s.Offset.Y + at.Y - Math.Min(top, Math.Max(0, s.Viewport.Height / 4)));
        }
    }

    public void ScrollBy(double by, int ms = 1800)
    {
        var s = Find<ScrollViewer>(x => x.Extent.Height > x.Viewport.Height + 40 && x.Viewport.Width > 420) ?? Find<ScrollViewer>(x => x.Extent.Height > x.Viewport.Height + 40);
        if (s is not null) Scroll(s, s.Offset.Y + by, ms);
    }

    private void Scroll(ScrollViewer s, double to, int ms = 700)
    {
        var from = s.Offset.Y;
        to = Math.Clamp(to, 0, Math.Max(0, s.Extent.Height - s.Viewport.Height));
        if (Math.Abs(to - from) < 2) return;
        var start = _virtual;
        while (!_stills && _virtual < start + ms / 1000.0)
        {
            s.Offset = new Vector(s.Offset.X, from + (to - from) * Ease((_virtual - start) * 1000 / ms));
            Capture();
        }
        s.Offset = new Vector(s.Offset.X, to);
        Run(100);
    }
}

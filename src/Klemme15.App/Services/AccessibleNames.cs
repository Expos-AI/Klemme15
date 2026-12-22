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

using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Klemme15.App.Services;

/// <summary>
/// Gives every control a name a screen reader can say. Avalonia names a button or list entry after its content, which
/// for anything but plain text is a type name ("Avalonia.Controls.Grid"), and a text box not at all. Here a button is
/// named by the text on it, or by its tooltip when it only shows an icon, and a field by the label in front of it.
/// A name set in the view itself (AutomationProperties.Name) always wins.
/// </summary>
public static class AccessibleNames
{
    private const int MaxLength = 250;
    private static bool _installed;

    /// <summary>The name given here, to tell it from one set in the view.</summary>
    private static readonly AttachedProperty<string?> GivenProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("Given", typeof(AccessibleNames));

    public static void Install()
    {
        if (_installed) return;
        _installed = true;
        Control.LoadedEvent.AddClassHandler<Control>((c, _) => Name(c));
        // The text on a control can change while it's on screen: it's looked at again when the control is reached.
        InputElement.GotFocusEvent.AddClassHandler<Control>((c, _) => Name(c), RoutingStrategies.Bubble, handledEventsToo: true);
        // A long list reuses its rows for other entries while scrolling.
        StyledElement.DataContextProperty.Changed.AddClassHandler<ListBoxItem>((c, _) => Dispatcher.UIThread.Post(() => Name(c), DispatcherPriority.Background));
    }

    private static void Name(Control c)
    {
        if (c.TemplatedParent is not null || c is not (Button or TextBox or ComboBox or Slider or ListBoxItem)) return;
        var current = AutomationProperties.GetName(c);
        if (!string.IsNullOrEmpty(current) && current != c.GetValue(GivenProperty)) return;
        var name = c switch
        {
            ContentControl { Content: string } => null,   // Avalonia has it right
            ContentControl => TextOn(c) ?? Tip(c) ?? c.GetVisualDescendants().OfType<Control>().Select(Tip).FirstOrDefault(t => t is not null),
            TextBox box => Label(c) ?? Words(box.Watermark) ?? Tip(c) ?? box.Watermark,
            ComboBox box => Label(c) ?? Words(box.PlaceholderText) ?? Tip(c),
            _ => Label(c) ?? Tip(c),
        };
        if (name is null || name == current) return;
        c.SetValue(GivenProperty, name);
        AutomationProperties.SetName(c, name);
    }

    /// <summary>All the text shown on a control, in order.</summary>
    private static string? TextOn(Control c)
    {
        var text = new StringBuilder();
        foreach (var t in c.GetVisualDescendants().OfType<TextBlock>())
        {
            if (!t.IsEffectivelyVisible && c.IsEffectivelyVisible || string.IsNullOrWhiteSpace(t.Text)) continue;
            if (text.Length > 0) text.Append(", ");
            text.Append(t.Text.Trim());
            if (text.Length > MaxLength) break;
        }
        return text.Length == 0 ? null : text.ToString();
    }

    /// <summary>The label directly in front of a field.</summary>
    private static string? Label(Control c) =>
        c.Parent is Panel p && p.Children.IndexOf(c) is > 0 and var i && p.Children[i - 1] is TextBlock { IsVisible: true } label
            ? Words(label.Text) : null;

    private static string? Tip(Control c) => Words(ToolTip.GetTip(c) as string);

    /// <summary>A hint such as "9600" or "s" shows how to fill a field in; it doesn't say what the field is.</summary>
    private static string? Words(string? text) => text is not null && text.Count(char.IsLetter) > 1 ? text.Trim() : null;
}

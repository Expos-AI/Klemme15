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

using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Klemme15.App.ViewModels;
using Klemme15.App.Views;

namespace Klemme15.App.Tests;

/// <summary>What a screen reader says for each control the Tab key can reach.</summary>
public class AccessibilityTests : AppTest
{
    [Fact]
    public Task EveryControlHasANameAScreenReaderCanSay() => OnUi(async () =>
    {
        var main = Main();
        await Connect(main);
        var window = new MainWindow { DataContext = main, Width = 1320, Height = 840 };
        window.Show();
        var bad = new List<string>();
        foreach (var page in main.Pages)
        {
            main.CurrentPage = page;
            await Task.Delay(50);
            Dispatcher.UIThread.RunJobs();
            foreach (var c in window.GetVisualDescendants().OfType<Control>().Where(c => c is Button or TextBox or ComboBox or Slider or ListBoxItem))
            {
                // Parts of another control (a scroll bar's arrows, a combo box's text) are read with that control.
                if (c.TemplatedParent is not null || !c.IsEffectivelyVisible) continue;
                var name = ControlAutomationPeer.CreatePeerForElement(c).GetName();
                if (string.IsNullOrWhiteSpace(name) || name.Contains("Avalonia.") || name.Contains("Klemme15.App") || name.Contains(" { "))
                    bad.Add($"{page.GetType().Name}: {c.GetType().Name} \"{name}\" {c.Name} {ToolTip.GetTip(c)}");
            }
        }
        window.Close();
        Assert.True(bad.Count == 0, $"{bad.Count} without a name:\n" + string.Join("\n", bad.Distinct()));
    });

    [Fact]
    public Task TheLivePagesToolsCanBeReachedOnASmallLaptop() => OnUi(async () =>
    {
        var main = Main();
        await Connect(main);
        var window = new MainWindow { DataContext = main, Width = 1024, Height = 640 };
        window.Show();
        main.CurrentPage = main.Live;
        await Task.Delay(50);
        Dispatcher.UIThread.RunJobs();
        window.GetVisualDescendants().OfType<Expander>().Single(e => e.IsEffectivelyVisible).IsExpanded = true;
        await Task.Delay(500);
        var last = window.GetVisualDescendants().OfType<Button>().Single(b => b.Command == main.Live.DisconnectWidebandCommand);
        last.BringIntoView();
        await Task.Delay(100);
        Dispatcher.UIThread.RunJobs();
        var bottom = last.TranslatePoint(new Point(0, last.Bounds.Height), window)!.Value.Y;
        window.Close();
        Assert.InRange(bottom, 1, 640);
    });
}

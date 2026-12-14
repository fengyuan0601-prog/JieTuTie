// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.Core;
using JieTuTie.Imaging;
using JieTuTie.Platform;

namespace JieTuTie;

internal sealed class CaptureShelfWindow : Window
{
    private readonly App app;
    private readonly WrapPanel items = new();
    private readonly TextBlock feedback = Ui.Text("", 12, true);
    private readonly Dictionary<CaptureDocument, Button> watched = new();
    private bool copying;
    private bool closed;

    internal CaptureShelfWindow(App app)
    {
        this.app = app;
        Ui.StyleWindow(this);
        Title = "截图钉 · 截图挂架";
        Width = 600;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;

        var heading = new DockPanel();
        var close = Ui.Button("收起", Close, "收起截图挂架，可从主页或托盘重新打开");
        DockPanel.SetDock(close, Dock.Right);
        heading.Children.Add(close);
        var label = Ui.Text("截图挂架", 14);
        label.FontWeight = FontWeights.SemiBold;
        label.VerticalAlignment = VerticalAlignment.Center;
        heading.Children.Add(label);
        var body = new StackPanel { Margin = new Thickness(14, 8, 14, 10) };
        body.Children.Add(heading);
        body.Children.Add(items);
        body.Children.Add(feedback);
        System.Windows.Automation.AutomationProperties.SetLiveSetting(
            feedback, System.Windows.Automation.AutomationLiveSetting.Polite);
        Content = body;
        SourceInitialized += (_, _) =>
        {
            var monitor = DesktopCapture.GetCurrentMonitor();
            Width = Math.Max(1, Math.Min(Width, monitor.WorkArea.Width / monitor.ScaleX - 16));
            var x = monitor.WorkArea.X + (monitor.WorkArea.Width - (int)Math.Ceiling(Width * monitor.ScaleX)) / 2;
            DesktopCapture.PlaceWindowPhysical(this, x, monitor.WorkArea.Y + (int)Math.Round(8 * monitor.ScaleY));
        };
        PreviewKeyDown += (_, args) =>
        {
            if (args.Key != System.Windows.Input.Key.Escape) return;
            args.Handled = true;
            Close();
        };
        app.HistoryChanged += Refresh;
        Closed += (_, _) =>
        {
            closed = true;
            app.HistoryChanged -= Refresh;
            Unsubscribe();
            items.Children.Clear();
        };
        Refresh();
    }

    private const string Instructions = "点击复制，右键贴图或编辑";

    private void Unsubscribe()
    {
        foreach (var doc in watched.Keys) doc.Changed -= DocumentChanged;
        watched.Clear();
    }

    private void DocumentChanged(object? sender, EventArgs args)
    {
        if (closed || sender is not CaptureDocument doc || !watched.TryGetValue(doc, out var button)) return;
        feedback.Text = Instructions;
        UpdateItem(button, doc, items.Children.IndexOf(button), true);
    }

    private void Refresh()
    {
        var current = app.History.Where(doc => doc.SourceKind is "截图" or "长截图").ToArray();
        feedback.Text = current.Length == 0 ? "还没有截图。完成截图后会挂在这里。" : Instructions;
        foreach (var removed in watched.Keys.Except(current).ToArray())
        {
            removed.Changed -= DocumentChanged;
            items.Children.Remove(watched[removed]);
            watched.Remove(removed);
        }
        for (int index = 0; index < current.Length; index++)
        {
            var doc = current[index];
            if (!watched.TryGetValue(doc, out var button))
            {
                watched.Add(doc, button = CreateItem(doc));
                doc.Changed += DocumentChanged;
            }
            int previous = items.Children.IndexOf(button);
            if (previous != index)
            {
                if (previous >= 0) items.Children.RemoveAt(previous);
                items.Children.Insert(index, button);
            }
            UpdateItem(button, doc, index, button.Content is not Image);
        }
    }

    private static void UpdateItem(Button button, CaptureDocument doc, int index, bool refresh)
    {
        Ui.Describe(button, $"复制截图 {index + 1}，{doc.CropBounds.Width:0} × {doc.CropBounds.Height:0} 像素", "右键可贴到桌面或编辑");
        if (!refresh) return;
        // A failed redraw must not leave an old image visible after a privacy edit.
        button.Content = null;
        try
        {
            button.Content = new Image { Source = DocumentRenderer.RenderPreview(doc, 88, 68), Stretch = Stretch.Uniform };
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or OutOfMemoryException)
        {
            button.Content = Ui.Text((index + 1).ToString(), 12);
        }
    }

    private Button CreateItem(CaptureDocument doc)
    {
        var button = Ui.Button("", async () => await CopyAsync(doc));
        button.Padding = new Thickness(3);
        button.Width = 48;
        button.Height = 42;
        button.Margin = new Thickness(0, 4, 5, 2);
        var menu = Ui.PopupMenu();
        var pin = new MenuItem { Header = "贴到桌面" };
        pin.Click += (_, _) => { if (IsVisible && app.History.Contains(doc)) app.Pin(doc); };
        var edit = new MenuItem { Header = "打开编辑器" };
        edit.Click += (_, _) => { if (IsVisible && app.History.Contains(doc)) app.Edit(doc); };
        menu.Items.Add(pin);
        menu.Items.Add(edit);
        button.ContextMenu = menu;
        return button;
    }

    private async System.Threading.Tasks.Task CopyAsync(CaptureDocument document)
    {
        if (copying || !IsVisible || !app.History.Contains(document)) return;
        copying = true;
        long revision = document.Revision;
        bool IsCurrent() => !closed && IsVisible && app.History.Contains(document) && document.Revision == revision;
        try
        {
            var image = DocumentRenderer.Render(document);
            bool copied = await ClipboardService.TrySetImageAsync(image, IsCurrent);
            if (IsCurrent()) feedback.Text = copied ? "截图已复制" : "暂时无法复制，请重试";
        }
        catch (Exception error)
        {
            if (IsCurrent()) feedback.Text = $"截图仍保留。{error.Message}";
        }
        finally { copying = false; }
    }
}

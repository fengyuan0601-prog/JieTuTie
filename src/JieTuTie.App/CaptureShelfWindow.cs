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
    private readonly List<CaptureDocument> watched = new();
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

    private void Unsubscribe()
    {
        foreach (var doc in watched) doc.Changed -= DocumentChanged;
        watched.Clear();
    }

    private void DocumentChanged(object? sender, EventArgs args) => Refresh();

    private void Refresh()
    {
        Unsubscribe();
        items.Children.Clear();
        watched.AddRange(app.History.Where(doc => doc.SourceKind is "截图" or "长截图"));
        feedback.Text = watched.Count == 0 ? "还没有截图。完成截图后会挂在这里。" : "点击复制，右键贴图或编辑";
        for (var index = 0; index < watched.Count; index++)
        {
            var doc = watched[index];
            doc.Changed += DocumentChanged;
            var name = $"截图 {index + 1}，{doc.CropBounds.Width:0} × {doc.CropBounds.Height:0} 像素";
            var button = Ui.Describe(Ui.Button("", async () => await CopyAsync(doc)), "复制" + name, "右键可贴到桌面或编辑");
            button.Padding = new Thickness(3);
            button.Width = 48;
            button.Height = 42;
            button.Margin = new Thickness(0, 4, 5, 2);
            try
            {
                button.Content = new Image { Source = DocumentRenderer.RenderPreview(doc, 88, 68), Stretch = Stretch.Uniform };
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or OutOfMemoryException)
            {
                button.Content = Ui.Text((index + 1).ToString(), 12);
            }
            var menu = Ui.PopupMenu();
            var pin = new MenuItem { Header = "贴到桌面" };
            pin.Click += (_, _) => { if (IsVisible && app.History.Contains(doc)) app.Pin(doc); };
            var edit = new MenuItem { Header = "打开编辑器" };
            edit.Click += (_, _) => { if (IsVisible && app.History.Contains(doc)) app.Edit(doc); };
            menu.Items.Add(pin);
            menu.Items.Add(edit);
            button.ContextMenu = menu;
            items.Children.Add(button);
        }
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

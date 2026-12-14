using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie.Platform;
using JieTuTie.Core;

namespace JieTuTie;

public sealed class HomeWindow:Window
{
    private readonly StackPanel history=new();
    private readonly Dictionary<CaptureDocument,SessionHistoryItem> historyItems=new();
    private readonly Button clearHistory;
    public HomeWindow()
    {
        Ui.StyleWindow(this);Title="截图钉 · 截图、标注，随手贴。";Width=840;Height=680;MinWidth=640;MinHeight=560;WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Icon=BitmapFrame.Create(new Uri(Path.Combine(AppContext.BaseDirectory,"jietutie.ico")));
        AllowDrop=true;Drop+=(_,e)=>{if(e.Data.GetData(DataFormats.FileDrop) is string[] files&&files.Length>0)App.Instance.Import(files[0]);};
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.V&&Keyboard.Modifiers==ModifierKeys.Control){App.Instance.Paste();e.Handled=true;}};
        var app = App.Instance;
        var body = new StackPanel { Margin = new Thickness(28, 20, 28, 16) };
        var top = new DockPanel();
        var settings = Ui.Button("设置", OpenSettings, "主题与全局快捷键");
        settings.VerticalAlignment = VerticalAlignment.Center;
        settings.Margin = new Thickness(0);
        DockPanel.SetDock(settings, Dock.Right);
        top.Children.Add(settings);
        top.Children.Add(new Image { Source = new BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory, "jietutie.png"))),
            Width = 46, Height = 46, Margin = new Thickness(-4, 0, 10, 0) });
        var name = new StackPanel();
        name.Children.Add(new TextBlock { Text = "截图钉", FontSize = 22, FontWeight = FontWeights.SemiBold });
        name.Children.Add(Ui.Text("截图、标注，随手贴。", 12, true));
        top.Children.Add(name);
        body.Children.Add(top);
        if (app.ConfigNeedsAttention && !string.IsNullOrWhiteSpace(app.ConfigStatus))
            body.Children.Add(CreateConfigurationWarning(app.ConfigStatus));

        var actions = new Grid { Margin = new Thickness(-6, 12, -6, 4) };
        Grid.SetIsSharedSizeScope(actions, true);
        for (int i = 0; i < 3; i++) actions.ColumnDefinitions.Add(new ColumnDefinition());
        AddAction(actions, 0, "开始截图", "框选区域或点击窗口", app.Settings.CaptureKey, () => app.Capture("region"), true);
        AddAction(actions, 1, "导入图片", "打开 PNG 或 JPEG", "或 Ctrl+V 粘贴", () => app.Import());
        AddAction(actions, 2, "贴出图片", "把剪贴板图片贴到桌面", app.Settings.PinKey, app.PinClipboard);
        body.Children.Add(actions);

        var more = new WrapPanel { Margin = new Thickness(-10, 0, -10, 4) };
        void Tool(string label, string icon, Action action, string? hint = null)
        {
            var button = Ui.Describe(Ui.Button(label, action, hint), label, hint);
            button.Content = Label(icon, label, 13);
            button.Padding = new Thickness(7, 5, 7, 5);
            button.BorderThickness = new Thickness(0);
            button.Background = Brushes.Transparent;
            more.Children.Add(button);
        }
        Tool("当前显示器", "monitor", () => app.Capture("monitor"));
        Tool("全桌面", "desktop", () => app.Capture("desktop"));
        Tool("纵向长截图", "scroll", () => app.Capture("scroll"), "选定静态滚动区域后手动向下滚动");
        Tool("隐藏 / 显示贴图", "eye", app.TogglePins);
        Tool("截图挂架", "shelf", app.ToggleCaptureShelf, "在屏幕上沿查看并复用本次截图");
        body.Children.Add(more);

        var state = new WrapPanel();
        void Status(string? text, bool error = false)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var line = Ui.Text(text, 12, true);
            line.Margin = new Thickness(0, 2, 16, 2);
            if (error) line.SetResourceReference(TextBlock.ForegroundProperty, "Error");
            state.Children.Add(line);
        }
        Status(app.Ocr.IsAvailable ? "中英文离线识别已就绪" : app.Ocr.AvailabilityError, !app.Ocr.IsAvailable);
        Status(app.HotkeyStatus, app.HotkeyStatus.StartsWith("快捷键不可用"));
        if (!app.ConfigNeedsAttention) Status(app.ConfigStatus);
        body.Children.Add(state);

        var session = new DockPanel { Margin = new Thickness(0, 18, 0, 6) };
        clearHistory = Ui.Button("清空记录", () => { if (app.History.Count > 0) app.ClearHistory(); });
        clearHistory.VerticalAlignment = VerticalAlignment.Center;
        clearHistory.Margin = new Thickness(0);
        ToolTipService.SetShowOnDisabled(clearHistory, true);
        DockPanel.SetDock(clearHistory, Dock.Right);
        session.Children.Add(clearHistory);
        var heading = new StackPanel();
        heading.Children.Add(new TextBlock { Text = "本次会话", FontSize = 17, FontWeight = FontWeights.SemiBold });
        heading.Children.Add(Ui.Text("最多 10 张 / 256 MiB，退出后释放。", 12, true));
        session.Children.Add(heading);
        body.Children.Add(session);
        body.Children.Add(history);
        var footer = Ui.Text("截图默认仅留在本机内存 · 免费免登录　　关闭窗口后驻留托盘，可从托盘菜单退出。", 12, true);
        footer.Margin = new Thickness(0, 14, 0, 0);
        body.Children.Add(footer);
        body.Children.Add(Ui.Text($"一念开物 · IDEORIN    /    v{App.DisplayVersion}{(App.DisplayVersion.Contains('-') ? " 测试版" : "")}    /    GPL-3.0-or-later", 11, true));
        Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};RefreshHistory();App.Instance.HistoryChanged+=RefreshHistory;Closed+=(_,_)=>{App.Instance.HistoryChanged-=RefreshHistory;foreach(var item in historyItems.Values)item.Dispose();historyItems.Clear();};
    }

    private static StackPanel Label(string glyph, string title, double size, bool primary = false)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var icon = Ui.Glyph(glyph, primary);
        icon.Width = icon.Height = size > 14 ? 22 : 17;
        icon.Margin = new Thickness(0, 0, size > 14 ? 9 : 6, 0);
        row.Children.Add(icon);
        row.Children.Add(new TextBlock { Text = title, FontSize = size, VerticalAlignment = VerticalAlignment.Center,
            FontWeight = size > 14 ? FontWeights.SemiBold : FontWeights.Normal });
        return row;
    }

    private static void AddAction(Grid grid, int col, string title, string sub, string key, Action action, bool primary = false)
    {
        var panel = new Grid();
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, SharedSizeGroup = "ActionDescription" });
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, SharedSizeGroup = "ActionShortcut" });
        panel.Children.Add(Label(col == 0 ? "capture" : col == 1 ? "import" : "pin", title, 17, primary));
        var detail = Ui.Text(sub, 12, true);
        detail.Margin = new Thickness(0, 8, 0, 10);
        if (primary) detail.Foreground = Ui.Brush("#F1F3FF");
        Grid.SetRow(detail, 1);
        panel.Children.Add(detail);
        var shortcut = new TextBlock { Text = key, FontSize = 12, FontWeight = FontWeights.Medium, TextWrapping = TextWrapping.Wrap };
        if (!primary) shortcut.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        Grid.SetRow(shortcut, 2);
        panel.Children.Add(shortcut);
        var button = Ui.Describe(Ui.Button("", action, primary ? "拖动框选或点击窗口，直接标注、复制或贴图" : sub, primary), title, sub + "，" + key);
        button.Content = panel;
        button.Padding = new Thickness(16, 14, 16, 14);
        button.Margin = new Thickness(6);
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(button, col);
        grid.Children.Add(button);
    }
    private void RefreshHistory()
    {
        int count=App.Instance.History.Count;clearHistory.IsEnabled=count>0;
        string help=count>0?$"清空本次会话的 {count} 张图片记录；正在查看的图片仍保留。":"当前没有会话记录；截图或导入图片后可在这里清空记录。";
        clearHistory.ToolTip=help;Ui.Describe(clearHistory,"清空本次会话记录",help);
        System.Windows.Automation.AutomationProperties.SetItemStatus(clearHistory,count>0?$"共有 {count} 张会话记录":"当前没有会话记录");
        foreach(var doc in historyItems.Keys.Where(d=>!App.Instance.History.Contains(d)).ToArray()){historyItems[doc].Dispose();historyItems.Remove(doc);}
        history.Children.Clear();
        if (count == 0)
        {
            var empty = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 10) };
            var icon = Ui.Glyph("stack");
            icon.Width = icon.Height = 42;
            icon.Margin = new Thickness(0, 0, 0, 8);
            empty.Children.Add(icon);
            var title = Ui.Text("还没有图片", 15);
            title.FontWeight = FontWeights.SemiBold;
            title.TextAlignment = TextAlignment.Center;
            empty.Children.Add(title);
            empty.Children.Add(Ui.Text("截一张图，或把 PNG、JPEG 文件拖到这里。", 13, true));
            history.Children.Add(Ui.Card(empty));
            return;
        }
        int index=0;foreach(var doc in App.Instance.History){index++;if(!historyItems.TryGetValue(doc,out var item)){item=new SessionHistoryItem(doc,index);historyItems.Add(doc,item);}else item.SetOrdinal(index);history.Children.Add(item.View);}
    }
    private Border CreateConfigurationWarning(string message)
    {
        var row=new Grid();row.ColumnDefinitions.Add(new ColumnDefinition());row.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        var labels=new StackPanel();var title=Ui.Text("设置需要检查",14);title.FontWeight=FontWeights.SemiBold;title.SetResourceReference(TextBlock.ForegroundProperty,"Error");labels.Children.Add(title);
        var detail=Ui.Text(message,12);detail.Margin=new Thickness(0,4,0,0);labels.Children.Add(detail);row.Children.Add(labels);
        var repair=Ui.Describe(Ui.Button("检查设置",OpenSettings,"查看当前设置并选择可用的保存位置"),"检查设置并修复配置");repair.Margin=new Thickness(16,0,0,0);repair.VerticalAlignment=VerticalAlignment.Center;Grid.SetColumn(repair,1);row.Children.Add(repair);
        var warning=new Border{Child=row,Padding=new Thickness(16,12,16,12),Margin=new Thickness(0,12,0,0),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10)};warning.SetResourceReference(Border.BackgroundProperty,"ErrorFill");warning.SetResourceReference(Border.BorderBrushProperty,"Error");
        Ui.Describe(warning,"设置需要检查",message);return warning;
    }
    private void OpenSettings()
        =>CreateSettingsWindow(true,null).ShowDialog();
    private Window CreateSettingsWindow(bool attachOwner,bool? initialStartupState)
    {
        var w=new SettingsWindow(initialStartupState){WindowStartupLocation=attachOwner?WindowStartupLocation.CenterOwner:WindowStartupLocation.Manual};
        if(attachOwner){w.Owner=this;w.Saved+=()=>{Close();App.Instance.ShowHome();};}return w;
    }
}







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
        Ui.StyleWindow(this);Title="截图钉 · 截图、标注，随手贴。";Width=890;Height=750;MinWidth=640;MinHeight=560;WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Icon=BitmapFrame.Create(new Uri(Path.Combine(AppContext.BaseDirectory,"jietutie.ico")));
        AllowDrop=true;Drop+=(_,e)=>{if(e.Data.GetData(DataFormats.FileDrop) is string[] files&&files.Length>0)App.Instance.Import(files[0]);};
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.V&&Keyboard.Modifiers==ModifierKeys.Control){App.Instance.Paste();e.Handled=true;}};
        var body=new StackPanel{Margin=new Thickness(32,26,32,24)};
        var top=new DockPanel();var settings=Ui.Button("设置",OpenSettings,"主题与全局快捷键");DockPanel.SetDock(settings,Dock.Right);top.Children.Add(settings);
        var logo=new Image{Source=new BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory,"jietutie.png"))),Width=44,Height=44,Margin=new Thickness(0,0,12,0)};DockPanel.SetDock(logo,Dock.Left);top.Children.Add(logo);
        var name=new StackPanel();name.Children.Add(Ui.Text("截图钉",23));name.Children.Add(Ui.Text("截图 · 标注 · 桌面参考",12,true));top.Children.Add(name);body.Children.Add(top);
        body.Children.Add(new Border{Height=24});body.Children.Add(Ui.Text("把屏幕上的灵感，留在手边。",28));body.Children.Add(Ui.Text("截取需要的信息，标注清楚，随手贴到桌面。",14,true));
        if(App.Instance.ConfigNeedsAttention&&!string.IsNullOrWhiteSpace(App.Instance.ConfigStatus))body.Children.Add(CreateConfigurationWarning(App.Instance.ConfigStatus));
        var actions=new Grid{Margin=new Thickness(-5,16,-5,8)};Grid.SetIsSharedSizeScope(actions,true);for(int i=0;i<3;i++)actions.ColumnDefinitions.Add(new ColumnDefinition());
        AddAction(actions,0,"开始截图","区域 · 可见窗口",App.Instance.Settings.CaptureKey,()=>App.Instance.Capture("region"),true);
        AddAction(actions,1,"导入图片","PNG · JPEG · 拖入图片","或 Ctrl+V 粘贴",()=>App.Instance.Import());
        AddAction(actions,2,"贴出图片","把剪贴板图片贴到桌面",App.Instance.Settings.PinKey,App.Instance.PinClipboard);body.Children.Add(actions);
        var more=new WrapPanel{Margin=new Thickness(0,0,0,10)};more.Children.Add(Ui.Button("当前显示器",()=>App.Instance.Capture("monitor")));more.Children.Add(Ui.Button("全桌面",()=>App.Instance.Capture("desktop")));more.Children.Add(Ui.Button("纵向长截图",()=>App.Instance.Capture("scroll"),"选定静态滚动区域后手动向下滚动"));more.Children.Add(Ui.Button("隐藏 / 显示贴图",App.Instance.TogglePins));more.Children.Add(Ui.Button("截图挂架",App.Instance.ToggleCaptureShelf,"在屏幕上沿查看并复用本次截图"));body.Children.Add(more);
        var state=new StackPanel();var local=Ui.Text("本地处理 · 无需登录 · 全部功能免费",14);local.FontWeight=FontWeights.SemiBold;state.Children.Add(local);state.Children.Add(Ui.Text(App.Instance.Ocr.IsAvailable?"中英文离线文字识别已就绪":"OCR 模型未就绪："+App.Instance.Ocr.AvailabilityError,12,true));if(!string.IsNullOrWhiteSpace(App.Instance.HotkeyStatus))state.Children.Add(Ui.Text(App.Instance.HotkeyStatus,12,true));if(!App.Instance.ConfigNeedsAttention&&!string.IsNullOrWhiteSpace(App.Instance.ConfigStatus))state.Children.Add(Ui.Text(App.Instance.ConfigStatus,12,true));var stateCard=Ui.Card(state);stateCard.Padding=new Thickness(18,12,18,12);body.Children.Add(stateCard);
        var h=new DockPanel{Margin=new Thickness(0,16,0,4)};clearHistory=Ui.Button("清空记录",()=>{if(App.Instance.History.Count>0)App.Instance.ClearHistory();});ToolTipService.SetShowOnDisabled(clearHistory,true);DockPanel.SetDock(clearHistory,Dock.Right);h.Children.Add(clearHistory);var sessionTitle=new StackPanel();sessionTitle.Children.Add(Ui.Text("本次会话",18));sessionTitle.Children.Add(Ui.Text("最多 10 张 / 256 MiB，退出后释放。",12,true));h.Children.Add(sessionTitle);body.Children.Add(h);body.Children.Add(history);
        body.Children.Add(Ui.Text("一念开物 · IDEORIN    /    v"+App.DisplayVersion+(App.DisplayVersion.Contains('-')?" 测试版":"")+" · GPL-3.0-or-later",11,true));
        body.Children.Add(Ui.Text("关闭后驻留托盘；从托盘菜单退出。截图默认只保留在内存。",11,true));
        Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};RefreshHistory();App.Instance.HistoryChanged+=RefreshHistory;Closed+=(_,_)=>{App.Instance.HistoryChanged-=RefreshHistory;foreach(var item in historyItems.Values)item.Dispose();historyItems.Clear();};
    }
    private static void AddAction(Grid grid,int col,string title,string sub,string key,Action action,bool primary=false)
    {
        var p=new Grid();
        p.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        p.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        p.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto,SharedSizeGroup="ActionDescription"});
        p.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto,SharedSizeGroup="ActionShortcut"});
        var icon=Ui.Glyph(col==0?"capture":col==1?"import":"pin",primary);icon.HorizontalAlignment=HorizontalAlignment.Left;icon.Margin=new Thickness(0,0,0,12);p.Children.Add(icon);
        var heading=new TextBlock{Text=title,FontSize=19,FontWeight=FontWeights.SemiBold};Grid.SetRow(heading,1);p.Children.Add(heading);
        var secondary=new TextBlock{Text=sub,FontSize=12,Margin=new Thickness(0,6,0,12),TextWrapping=TextWrapping.Wrap};if(primary)secondary.Foreground=Ui.Brush("#EEF0FF");else secondary.SetResourceReference(TextBlock.ForegroundProperty,"Muted");Grid.SetRow(secondary,2);p.Children.Add(secondary);
        var shortcut=new TextBlock{Text=key,FontSize=12,FontWeight=FontWeights.Medium,TextWrapping=TextWrapping.Wrap};if(primary)shortcut.Foreground=Brushes.White;else shortcut.SetResourceReference(TextBlock.ForegroundProperty,"Accent");Grid.SetRow(shortcut,3);p.Children.Add(shortcut);
        var b=Ui.Describe(Ui.Button("",action,primary?"拖动框选，点击窗口自动框选；选区可直接标注、复制或贴图":"",primary),title,sub+"；"+key);b.Content=p;b.Padding=new Thickness(18);b.Margin=new Thickness(5);b.HorizontalContentAlignment=HorizontalAlignment.Stretch;Grid.SetColumn(b,col);grid.Children.Add(b);
    }
    private void RefreshHistory()
    {
        int count=App.Instance.History.Count;clearHistory.IsEnabled=count>0;
        string help=count>0?$"清空本次会话的 {count} 张图片记录；正在查看的图片仍保留。":"当前没有会话记录；截图或导入图片后可在这里清空记录。";
        clearHistory.ToolTip=help;Ui.Describe(clearHistory,"清空本次会话记录",help);
        System.Windows.Automation.AutomationProperties.SetItemStatus(clearHistory,count>0?$"共有 {count} 张会话记录":"当前没有会话记录");
        foreach(var doc in historyItems.Keys.Where(d=>!App.Instance.History.Contains(d)).ToArray()){historyItems[doc].Dispose();historyItems.Remove(doc);}
        history.Children.Clear();if(App.Instance.History.Count==0){var empty=new StackPanel{Margin=new Thickness(0,8,0,8)};empty.Children.Add(Ui.Text("还没有图片",15));empty.Children.Add(Ui.Text("截一张，或把 PNG / JPEG 拖到这里开始。",12,true));history.Children.Add(Ui.Card(empty));return;}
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







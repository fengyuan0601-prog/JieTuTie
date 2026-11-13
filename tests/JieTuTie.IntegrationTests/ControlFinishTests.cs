using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Documents;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using ShapePath=System.Windows.Shapes.Path;
using JieTuTie;

internal static partial class Program
{
    private static void TestControlFinish()
    {
        var ui=typeof(App).Assembly.GetType("JieTuTie.Ui")!;
        foreach(string theme in new[]{"浅色","深色"})
        {
            ui.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});
            var box=new CheckBox{Content="记住新位置",IsChecked=false};var host=new Border{Child=box};
            void Layout(){host.Measure(new Size(320,80));host.Arrange(new Rect(0,0,320,80));host.UpdateLayout();box.ApplyTemplate();}
            Layout();var peer=(CheckBoxAutomationPeer)UIElementAutomationPeer.CreatePeerForElement(box)!;var toggle=(IToggleProvider)peer.GetPattern(PatternInterface.Toggle)!;
            toggle.Toggle();bool first=box.IsChecked==true;toggle.Toggle();
            Check(first&&box.IsChecked==false&&peer.GetName()=="记住新位置",theme+" own native checkbox peer preserves its name and binary toggle behavior");
            box.IsThreeState=true;toggle.Toggle();first=box.IsChecked==true;toggle.Toggle();bool middle=box.IsChecked==null;Layout();
            var check=(ShapePath)box.Template.FindName("Check",box);var dash=(Border)box.Template.FindName("Dash",box);bool middleVisible=dash.Visibility==Visibility.Visible&&check.Visibility==Visibility.Collapsed;toggle.Toggle();
            Check(first&&middle&&middleVisible&&box.IsChecked==false,theme+" native three-state toggle shows its intermediate mark and cycles back to unchecked");
            box.IsChecked=true;Layout();var square=(Border)box.Template.FindName("Square",box);
            Check(check.Visibility==Visibility.Visible&&dash.Visibility==Visibility.Collapsed&&ConfiguredContrast(((SolidColorBrush)check.Stroke).Color,((SolidColorBrush)square.Background).Color)>=3,theme+" actual checked template has a visible contrasting glyph");
            box.IsEnabled=false;Layout();bool rejected=false;try{toggle.Toggle();}catch(ElementNotEnabledException){rejected=true;}
            Check(rejected&&box.IsChecked==true&&box.Opacity==1&&ConfiguredContrast(((SolidColorBrush)box.Foreground).Color,((SolidColorBrush)Application.Current.Resources["Card"]).Color)>=4.5,theme+" disabled checkbox refuses toggling and retains readable label contrast");
            Check(PresentationSource.FromVisual(host)==null&&!box.IsMouseCaptured&&!box.IsKeyboardFocused,theme+" own checkbox checks create no native presentation source or real input focus");
            host.Child=null;
            var view=new ScrollViewer{Content=new Border{Width=900,Height=650},HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            for(int pass=0;pass<3;pass++){view.Measure(new Size(240,160));view.Arrange(new Rect(0,0,240,160));view.UpdateLayout();}
            var image=new RenderTargetBitmap(240,160,96,96,PixelFormats.Pbgra32);image.Render(view);var pixel=new byte[4];image.CopyPixels(new Int32Rect(237,157,1,1),pixel,4,0);
            Check(pixel[3]==255&&Color.FromArgb(pixel[3],pixel[2],pixel[1],pixel[0])==((SolidColorBrush)Application.Current.Resources["ScrollTrack"]).Color,theme+" actual both-axis scrollbar corner pixels match their track palette");
            view.Content=null;
        }
        var live=new CheckBox{Content="动态主题",IsChecked=true};var liveHost=new Border{Child=live};var window=new Window{Content=liveHost};liveHost.Measure(new Size(300,60));liveHost.Arrange(new Rect(0,0,300,60));liveHost.UpdateLayout();live.ApplyTemplate();
        ui.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});liveHost.UpdateLayout();
        Check(live.IsChecked==true&&((SolidColorBrush)((Border)live.Template.FindName("Square",live)).Background).Color==((SolidColorBrush)Application.Current.Resources["Accent"]).Color&&((SolidColorBrush)live.Foreground).Color==((SolidColorBrush)Application.Current.Resources["Text"]).Color&&new System.Windows.Interop.WindowInteropHelper(window).Handle==IntPtr.Zero,"Existing checkbox in own never-shown window retains state and resolves new theme colors without a native handle");window.Content=null;liveHost.Child=null;window.Close();
    }

    private static void RenderControlGallery(string directory)
    {
        Directory.CreateDirectory(directory);var rows=new List<object>();
        foreach(string theme in new[]{"浅色","深色"})
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});string suffix=theme=="浅色"?"light":"dark";
            var root=new DockPanel{Background=(Brush)Application.Current.Resources["Page"],Margin=new Thickness(16)};TextElement.SetFontFamily(root,new FontFamily("Microsoft YaHei UI, Segoe UI"));TextElement.SetFontSize(root,14);var options=new StackPanel{Margin=new Thickness(8,0,8,16)};DockPanel.SetDock(options,Dock.Top);root.Children.Add(options);
            options.Children.Add(new TextBlock{Text="控件状态 · 自身离屏检查",FontSize=18,Foreground=(Brush)Application.Current.Resources["Text"],Margin=new Thickness(0,0,0,12)});
            options.Children.Add(new CheckBox{Content="登录 Windows 时启动截图贴",IsChecked=false,Margin=new Thickness(0,3,0,3)});
            options.Children.Add(new CheckBox{Content="记住新位置",IsChecked=true,Margin=new Thickness(0,3,0,3)});
            options.Children.Add(new CheckBox{Content="中间状态（仅控件检查）",IsThreeState=true,IsChecked=null,Margin=new Thickness(0,3,0,3)});
            options.Children.Add(new CheckBox{Content="此选项暂不可用",IsChecked=true,IsEnabled=false,Margin=new Thickness(0,3,0,3)});
            var view=new ScrollViewer{Content=new Border{Width=900,Height=650,Background=(Brush)Application.Current.Resources["Card"]},HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};root.Children.Add(view);
            for(int pass=0;pass<3;pass++){root.Measure(new Size(520,420));root.Arrange(new Rect(0,0,520,420));root.UpdateLayout();}
            var background=new DrawingVisual();using(var dc=background.RenderOpen())dc.DrawRectangle((Brush)Application.Current.Resources["Page"],null,new Rect(0,0,520,420));var image=new RenderTargetBitmap(520,420,96,96,PixelFormats.Pbgra32);image.Render(background);image.Render(root);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));using(var file=File.Create(Path.Combine(directory,"controls-"+suffix+".png")))png.Save(file);
            var sample=view.TranslatePoint(new Point(view.ActualWidth-3,view.ActualHeight-3),root);var pixel=new byte[4];image.CopyPixels(new Int32Rect((int)(sample.X+root.Margin.Left),(int)(sample.Y+root.Margin.Top),1,1),pixel,4,0);var corner=Color.FromArgb(pixel[3],pixel[2],pixel[1],pixel[0]);var track=((SolidColorBrush)Application.Current.Resources["ScrollTrack"]).Color;
            rows.Add(new{theme,cornerColor=corner.ToString(),trackColor=track.ToString(),cornerMatchesTrack=corner==track,nativePresentationSourceAbsent=PresentationSource.FromVisual(root)==null});
        }
        typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});File.WriteAllText(Path.Combine(directory,"SCOPE.json"),JsonSerializer.Serialize(new{scope="Own unattached WPF controls, 96 DPI. Programmatically configured check states and own ScrollViewer. No native window, actual hover/focus, desktop frames, input injection or clipboard.",samples=rows},new JsonSerializerOptions{WriteIndented=true}));
    }
}

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using JieTuTie;

internal static partial class Program
{
    private static void TestThemedScrollBars()
    {
        foreach(string theme in new[]{"浅色","深色"})
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});
            var view=new ScrollViewer{Content=new Border{Width=1000,Height=1400},HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            void Layout(){for(int i=0;i<3;i++){view.Measure(new Size(300,200));view.Arrange(new Rect(0,0,300,200));view.UpdateLayout();}}
            Layout();var vertical=(ScrollBar)view.Template.FindName("PART_VerticalScrollBar",view);var horizontal=(ScrollBar)view.Template.FindName("PART_HorizontalScrollBar",view);vertical.ApplyTemplate();horizontal.ApplyTemplate();var v=(Track)vertical.Template.FindName("PART_Track",vertical);var h=(Track)horizontal.Template.FindName("PART_Track",horizontal);
            Check(vertical.ActualWidth==12&&horizontal.ActualHeight==12&&v.IsDirectionReversed&&!h.IsDirectionReversed,theme+$" themed scrollbars use a compact track with correct vertical and horizontal directions (width={vertical.ActualWidth}, height={horizontal.ActualHeight}, verticalReversed={v.IsDirectionReversed}, horizontalReversed={h.IsDirectionReversed})");
            view.ScrollToVerticalOffset(240);view.ScrollToHorizontalOffset(160);Layout();Check(view.VerticalOffset==240&&view.HorizontalOffset==160&&v.Value==240&&h.Value==160,theme+" actual ScrollViewer offsets stay synchronized with themed track values");
            double before=view.VerticalOffset;var command=(System.Windows.Input.RoutedCommand)v.IncreaseRepeatButton.Command;command.Execute(null,v.IncreaseRepeatButton);Layout();
            Check(view.VerticalOffset>before&&view.VerticalOffset<=view.ScrollableHeight,theme+" vertical page command scrolls the own unshown viewer within bounds");
            before=view.HorizontalOffset;((System.Windows.Input.RoutedCommand)h.IncreaseRepeatButton.Command).Execute(null,h.IncreaseRepeatButton);Layout();Check(view.HorizontalOffset>before&&view.HorizontalOffset<=view.ScrollableWidth,theme+" horizontal page command scrolls the own unshown viewer within bounds");
            var separate=new ScrollBar{Minimum=0,Maximum=100,ViewportSize=25,Value=30};var host=new Border{Child=separate};host.Measure(new Size(12,200));host.Arrange(new Rect(0,0,12,200));host.UpdateLayout();separate.ApplyTemplate();var track=(Track)separate.Template.FindName("PART_Track",separate);track.Value=55;
            Check(separate.Value==55&&track.ViewportSize==25&&track.Maximum==100,theme+" themed standalone track retains two-way value and viewport bindings");
            Color grip=((SolidColorBrush)Application.Current.Resources["ScrollThumb"]).Color,fill=((SolidColorBrush)Application.Current.Resources["ScrollTrack"]).Color;
            Check(ConfiguredContrast(grip,fill)>=3,theme+" configured scroll thumb contrast is at least 3 against its track");view.Content=null;
            v.Thumb.ApplyTemplate();var actual=v.Thumb.Template.FindName("Grip",v.Thumb) as Border;Check(actual?.Background is SolidColorBrush brush&&brush.Color==grip,theme+" the ScrollViewer thumb actually resolves the themed grip template and fill");host.Child=null;
        }
        typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});
    }
}

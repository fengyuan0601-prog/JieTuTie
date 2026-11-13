using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie;
using JieTuTie.Core;

internal static partial class Program
{
    private static void RenderSelectionEvidence(string directory)
    {
        Directory.CreateDirectory(directory);var source=new DrawingVisual();using(var dc=source.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White,null,new Rect(0,0,900,500));
            void Text(string text,double x,double y,double size,string hex)=>dc.DrawText(new FormattedText(text,CultureInfo.GetCultureInfo("zh-CN"),FlowDirection.LeftToRight,new Typeface("Microsoft YaHei UI"),size,new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)),1),new Point(x,y));
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(238,241,249)),null,new Rect(28,24,844,100),12,12);Text("选中之后，每一步都有把握。",50,42,30,"#17233D");Text("清晰的选框 · 易点的手柄 · 与当前对象一致的颜色和线宽",52,87,16,"#586680");
            Text("把重要内容框起来",82,211,24,"#17233D");Text("选中对象后，再调整颜色与线宽。",82,257,17,"#586680");Text("拖动右下角手柄，准确调整大小。",82,290,17,"#586680");
            Text("细节，来自每一步的确定感。",480,190,23,"#17233D");Text("原图与标注保留各自的像素。",480,233,17,"#586680");Text("预览缩放，只改变眼前的视图。",480,267,17,"#586680");Text("截图贴 · 自制标注图片",666,454,15,"#485BC1");
        }
        var image=new RenderTargetBitmap(900,500,96,96,PixelFormats.Pbgra32);image.Render(source);image.Freeze();
        foreach(string theme in new[]{"浅色","深色"})
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});var doc=new CaptureDocument(image,"自制选中状态图片");doc.Add(new Annotation{Kind=AnnotationKind.Arrow,Start=new Point(490,350),End=new Point(786,350),Color=Color.FromRgb(57,169,107),StrokeWidth=3});var selected=new Annotation{Kind=AnnotationKind.Rectangle,Start=new Point(60,184),End=new Point(418,356),Color=Color.FromRgb(72,91,193),StrokeWidth=8};doc.Add(selected);var editor=new EditorWindow(doc);var surface=FieldOrNull(editor,"surface")!;
            try
            {
                Invoke(editor,"SelectTool","选择");SelectAnnotation(surface,doc.Annotations[1]);
                foreach(var size in new[]{(w:1150,h:780,label:"standard"),(w:760,h:500,label:"compact")})
                {
                    ArrangeContent(editor,size.w,size.h);DrainTextLayout(editor);var background=new DrawingVisual();using(var dc=background.RenderOpen())dc.DrawRectangle((Brush)Application.Current.Resources["Page"],null,new Rect(0,0,size.w,size.h));var bitmap=new RenderTargetBitmap(size.w,size.h,96,96,PixelFormats.Pbgra32);bitmap.Render(background);bitmap.Render((FrameworkElement)editor.Content);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));string file="selection-"+size.label+"-"+(theme=="浅色"?"light":"dark")+".png";using(var output=File.Create(Path.Combine(directory,file)))png.Save(output);Console.WriteLine("Rendered own selection content: "+file);
                }
                if(new WindowInteropHelper(editor).Handle!=IntPtr.Zero||((UIElement)surface).IsMouseCaptured)throw new InvalidOperationException("Unexpected native window or mouse capture");
            }
            finally{editor.Close();}
        }
        typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});File.WriteAllText(Path.Combine(directory,"RENDER_SCOPE.txt"),"Own never-shown editor content at 96 DPI, 1150x780 and 760x500, light/dark. Self-authored source pixels and actual selected rectangle/arrow objects; live selection style controls and scale-independent selection chrome. No App.Start/Run, shown/native windows, mouse/keyboard/cursor or desktop access, clipboard, actual IME/physical DPI acceptance. These are offscreen content renders, not real running screenshots.\n");
    }
}

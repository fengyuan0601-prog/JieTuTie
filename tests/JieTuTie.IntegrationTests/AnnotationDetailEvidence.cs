using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Imaging;

internal static partial class Program
{
    private static CaptureDocument AnnotationDetailDocument()
    {
        var visual=new DrawingVisual();using(var dc=visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White,null,new Rect(0,0,1000,500));
            void Text(string text,double x,double y,double size,string hex)=>dc.DrawText(new FormattedText(text,CultureInfo.GetCultureInfo("zh-CN"),FlowDirection.LeftToRight,new Typeface("Microsoft YaHei UI"),size,new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)),1),new Point(x,y));
            Text("清楚编号，准确选中。",38,26,30,"#17233D");Text("颜色有辨识 · 多位数不挤出圆形 · 箭头尖部也能选中",40,76,16,"#586680");
            var labels=new[]{"红色","橙色","绿色","蓝色","白色","深色"};for(int i=0;i<6;i++){double x=30+i*160;dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(243,245,250)),null,new Rect(x,132,140,142),10,10);Text(labels[i],x+52,232,14,"#586680");}
            Text("按住箭头尖部，整支箭头一起移动。",40,300,20,"#17233D");Text("图片上的标注，也应该清晰、整齐、顺手。",40,454,16,"#586680");Text("截图贴 · 自制标注图片",754,458,14,"#485BC1");
        }
        var image=new RenderTargetBitmap(1000,500,96,96,PixelFormats.Pbgra32);image.Render(visual);image.Freeze();var doc=new CaptureDocument(image,"自制编号与箭头细节图片");
        var colors=new[]{"#F05252","#F5A623","#39A96B","#485BC1","#FFFFFF","#17233D"};var numbers=new[]{1,10,100,1000,23,88};for(int i=0;i<6;i++)doc.Add(new Annotation{Kind=AnnotationKind.Number,Start=new Point(100+i*160,188),FontSize=32,Number=numbers[i],Color=(Color)ColorConverter.ConvertFromString(colors[i])});
        doc.Add(new Annotation{Kind=AnnotationKind.Arrow,Start=new Point(70,388),End=new Point(430,358),Color=Color.FromRgb(72,91,193),StrokeWidth=12});doc.Add(new Annotation{Kind=AnnotationKind.Arrow,Start=new Point(600,388),End=new Point(920,358),Color=Color.FromRgb(57,169,107),StrokeWidth=8});return doc;
    }
    private static void RenderAnnotationDetailEvidence(string directory)
    {
        Directory.CreateDirectory(directory);
        void Save(BitmapSource image,string file){var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));using(var output=File.Create(Path.Combine(directory,file)))png.Save(output);Console.WriteLine("Rendered own annotation content: "+file);}
        Save(DocumentRenderer.Render(AnnotationDetailDocument()),"annotation-source.png");
        foreach(string theme in new[]{"浅色","深色"})
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});var doc=AnnotationDetailDocument();var editor=new EditorWindow(doc);var surface=FieldOrNull(editor,"surface")!;
            try
            {
                Invoke(editor,"SelectTool","选择");SelectAnnotation(surface,doc.Annotations[4]);
                foreach(var size in new[]{(w:1150,h:780,label:"standard"),(w:760,h:500,label:"compact")})
                {
                    ArrangeContent(editor,size.w,size.h);DrainTextLayout(editor);var background=new DrawingVisual();using(var dc=background.RenderOpen())dc.DrawRectangle((Brush)Application.Current.Resources["Page"],null,new Rect(0,0,size.w,size.h));var bitmap=new RenderTargetBitmap(size.w,size.h,96,96,PixelFormats.Pbgra32);bitmap.Render(background);bitmap.Render((FrameworkElement)editor.Content);Save(bitmap,"annotation-"+size.label+"-"+(theme=="浅色"?"light":"dark")+".png");
                }
                if(new WindowInteropHelper(editor).Handle!=IntPtr.Zero||((UIElement)surface).IsMouseCaptured)throw new InvalidOperationException("Annotation evidence unexpectedly created a native window or capture");
            }
            finally{editor.Close();}
        }
        typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});
        File.WriteAllText(Path.Combine(directory,"RENDER_SCOPE.txt"),"Actual renderer output of self-authored source pixels plus six numbered annotations and two arrows; four own never-shown editor content renders at 96 DPI, 1150x780/760x500 and light/dark. No App.Start/Run, native/shown windows, computer input, clipboard, desktop capture, actual IME or physical DPI acceptance. These are offscreen renders, not real running screenshots.\n");
    }
}

using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JieTuTie;
using JieTuTie.Core;

internal static partial class Program
{
    private static void RenderGestureEvidence(string directory)
    {
        Directory.CreateDirectory(directory);var drawing=new DrawingVisual();using(var dc=drawing.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White,null,new Rect(0,0,1000,560));
            void Text(string text,double x,double y,double size,Color color)=>dc.DrawText(new FormattedText(text,CultureInfo.GetCultureInfo("zh-CN"),FlowDirection.LeftToRight,new Typeface("Microsoft YaHei UI"),size,new SolidColorBrush(color),1),new Point(x,y));
            Color navy=Color.FromRgb(23,35,61),accent=Color.FromRgb(72,91,193),muted=Color.FromRgb(88,102,128);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(238,241,249)),null,new Rect(28,24,944,100),12,12);Text("让每一笔，都落在想要的位置。",50,42,32,navy);Text("箭头 · 点击落点 · 连续笔迹 · 实色遮挡",52,86,17,muted);
            Text("抬起的位置，就是箭头终点",62,148,22,navy);Text("点击也能画点",140,313,22,navy);Text("笔迹随手绘制，保留完整形状",140,372,20,muted);Text("自制遮挡样例",730,315,23,navy);
            var guide=new Pen(new SolidColorBrush(Color.FromRgb(215,223,239)),2);dc.DrawEllipse(null,guide,new Point(480,220),14,14);dc.DrawEllipse(null,guide,new Point(100,330),14,14);dc.DrawEllipse(null,guide,new Point(570,460),14,14);Text("截图贴 · 自制标注图片",720,510,15,accent);
        }
        var source=new RenderTargetBitmap(1000,560,96,96,PixelFormats.Pbgra32);source.Render(drawing);source.Freeze();
        foreach(string theme in new[]{"浅色","深色"})
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});var doc=new CaptureDocument(source,"自制标注图片");var editor=new EditorWindow(doc);var surface=FieldOrNull(editor,"surface")!;
            try
            {
                Invoke(editor,"SelectTool","箭头");SeedEditorDrawing(editor,"箭头",new Point(85,240));Invoke(surface,"UpdateDraft",new Point(320,210));Invoke(surface,"CompleteGesture",new Point(480,220));
                Invoke(editor,"SelectTool","画笔");Field<ComboBox>(editor,"widthChoice").SelectedItem=12.0;SeedEditorDrawing(editor,"画笔",new Point(100,330));Invoke(surface,"CompleteGesture",new Point(100,330));
                Field<ComboBox>(editor,"widthChoice").SelectedItem=5.0;Set(editor,"color",Color.FromRgb(72,91,193));Invoke(editor,"UpdateColorButtons");SeedEditorDrawing(editor,"画笔",new Point(150,470));foreach(Point p in new[]{new Point(210,427),new Point(280,475),new Point(350,416),new Point(420,473),new Point(495,432)})Invoke(surface,"UpdateDraft",p);Invoke(surface,"CompleteGesture",new Point(570,460));
                Invoke(editor,"SelectTool","遮挡");Set(editor,"color",Colors.Black);SeedEditorDrawing(editor,"遮挡",new Point(710,302));Invoke(surface,"UpdateDraft",new Point(850,335));Invoke(surface,"CompleteGesture",new Point(950,362));Invoke(editor,"SelectTool","画笔");Set(editor,"color",Color.FromRgb(72,91,193));Invoke(editor,"UpdateColorButtons");
                foreach(var size in new[]{(w:1150,h:780,label:"standard"),(w:760,h:500,label:"compact")})
                {
                    ArrangeContent(editor,size.w,size.h);DrainTextLayout(editor);var background=new DrawingVisual();using(var dc=background.RenderOpen())dc.DrawRectangle((Brush)Application.Current.Resources["Page"],null,new Rect(0,0,size.w,size.h));var bitmap=new RenderTargetBitmap(size.w,size.h,96,96,PixelFormats.Pbgra32);bitmap.Render(background);bitmap.Render((FrameworkElement)editor.Content);
                    string file="gesture-"+size.label+"-"+(theme=="浅色"?"light":"dark")+".png";var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var stream=File.Create(Path.Combine(directory,file)))encoder.Save(stream);Console.WriteLine("Rendered own gesture content: "+file);
                }
                if(new WindowInteropHelper(editor).Handle!=IntPtr.Zero||((UIElement)surface).IsMouseCaptured)throw new InvalidOperationException("Unexpected native window or capture");
            }
            finally{Set(surface,"dragging",false);editor.Close();}
        }
        typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});File.WriteAllText(Path.Combine(directory,"RENDER_SCOPE.txt"),"Four own never-shown WPF content renders at 96 DPI, 1150x780 and 760x500, light/dark. Self-authored source image; arrow, dot, freehand and opaque redaction produced by real editor controller methods using explicit synthetic points. No App.Start/Run, native/shown windows, actual mouse capture/input, cursor reads, desktop frames, clipboard, physical DPI, IME or real interaction acceptance.\n");
    }
}

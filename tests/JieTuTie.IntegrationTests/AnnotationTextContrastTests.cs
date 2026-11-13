using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using JieTuTie;
using JieTuTie.Core;

internal static partial class Program
{
    private static void TestAnnotationTextInputContrast()
    {
        var ui=typeof(App).Assembly.GetType("JieTuTie.Ui")!;var samples=new List<object>();
        foreach(string theme in new[]{"浅色","深色"})
        {
            ui.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});var doc=new CaptureDocument(Image(128,128),"合成测试");var editor=new EditorWindow(doc);bool valid=true;
            try
            {
                foreach(Color ink in new[]{Colors.White,Colors.Black,Colors.OrangeRed,Colors.Navy,Colors.LimeGreen,Colors.Gold})
                {
                    var annotation=new Annotation{Kind=AnnotationKind.Text,Color=ink,Start=new Point(10,10)};Invoke(editor,"EditText",annotation);var input=Field<TextBox>(editor,"editingText");input.Text="自制文字";Set(editor,"color",ink);Invoke(editor,"ApplyStyle");
                    var foreground=((SolidColorBrush)input.Foreground).Color;var background=((SolidColorBrush)input.Background).Color;double ratio=ConfiguredContrast(foreground,background);
                    bool committed=(bool)editor.GetType().GetMethod("CommitText",Private)!.Invoke(editor,null)!;valid&=ratio>=4.5&&committed&&doc.Annotations.Single(a=>a.Id==annotation.Id).Color==ink;
                    samples.Add(new{theme,ink=ink.ToString(),inputForeground=foreground.ToString(),inputBackground=background.ToString(),ratio});
                }
                Check(valid,theme+" annotation text entry remains readable for every tested ink and preserves output color");
            }
            finally{editor.Close();}
        }
        ui.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});var switching=new EditorWindow(new CaptureDocument(Image(128,128),"合成测试"));
        try
        {
            var annotation=new Annotation{Kind=AnnotationKind.Text,Color=Colors.White,Text="自制主题切换文字",Start=new Point(10,10)};Invoke(switching,"EditText",annotation);var input=Field<TextBox>(switching,"editingText");bool follows=true;
            foreach(string theme in new[]{"深色","浅色"})
            {
                ui.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});var fg=((SolidColorBrush)input.Foreground).Color;var bg=((SolidColorBrush)input.Background).Color;
                follows&=fg==((SolidColorBrush)Application.Current.Resources["Text"]).Color&&bg==((SolidColorBrush)Application.Current.Resources["Card"]).Color&&ConfiguredContrast(fg,bg)>=4.5;
            }
            switching.Close();Check(follows&&switching.Document.Annotations.Single().Color==Colors.White,"An open annotation input follows theme changes without altering the chosen white ink");
        }
        finally{switching.Close();}
        string evidence=Path.Combine(AppContext.BaseDirectory,"evidence","annotation-text-contrast.json");Directory.CreateDirectory(Path.GetDirectoryName(evidence)!);File.WriteAllText(evidence,JsonSerializer.Serialize(new{scope="Never-shown WPF controls, resolved theme colors and committed annotation model. No physical screen or IME acceptance.",samples},new JsonSerializerOptions{WriteIndented=true}));
    }
}

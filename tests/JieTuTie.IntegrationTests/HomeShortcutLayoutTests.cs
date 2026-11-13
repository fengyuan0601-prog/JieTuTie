using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using JieTuTie;
using JieTuTie.Ocr;

internal static partial class Program
{
    private static void TestHomeShortcutLayout(App app)
    {
        var oldSettings=app.Settings;var oldOcr=app.Ocr;
        using var ocr=new OcrService(@"E:\Codex\Temp\JieTuTie-layout-probe-no-models-"+Guid.NewGuid().ToString("N"));
        typeof(App).GetProperty("Ocr")!.SetValue(app,ocr);
        try
        {
            foreach(string theme in new[]{"浅色","深色"})foreach(int width in new[]{640,890})foreach(bool longKeys in new[]{false,true})
            {
                var draft=new Settings{Theme=theme};if(longKeys){draft.CaptureKey="Ctrl+Alt+Shift+MediaPreviousTrack";draft.PinKey="Ctrl+Alt+Shift+MediaNextTrack";}
                var settings=SettingsValidation.Require(draft);typeof(App).GetProperty("Settings")!.SetValue(app,settings);typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});
                var home=new HomeWindow();
                try
                {
                    ArrangeContent(home,width,560);var root=(FrameworkElement)home.Content;
                    var expected=new Dictionary<string,string>{{"开始截图",settings.CaptureKey},{"导入图片","或 Ctrl+V 粘贴"},{"贴出图片",settings.PinKey}};
                    var actions=LogicalDescendants(home).OfType<Button>().Where(b=>expected.ContainsKey(AutomationProperties.GetName(b))).ToArray();
                    string label=theme+" "+width+" DIP "+(longKeys?"long validated gestures":"default gestures");
                    bool complete=actions.Length==3&&actions.All(button=>
                    {
                        var text=LogicalDescendants(button).OfType<TextBlock>().Single(t=>t.Text==expected[AutomationProperties.GetName(button)]);
                        double available=button.ActualWidth-button.Padding.Left-button.Padding.Right-button.BorderThickness.Left-button.BorderThickness.Right;
                        var end=text.ContentEnd.GetCharacterRect(LogicalDirection.Backward);
                        return text.ActualWidth<=available+.5&&end.Right<=available+.5&&end.Bottom<=text.ActualHeight+.5&&text.ActualHeight>0;
                    });
                    Check(complete&&new WindowInteropHelper(home).Handle==IntPtr.Zero,label+" keeps all original shortcut characters inside each action content box without a native window");
                    var titles=actions.Select(b=>LogicalDescendants(b).OfType<TextBlock>().Single(t=>t.Text==AutomationProperties.GetName(b))).ToArray();
                    var ys=titles.Select(t=>t.TranslatePoint(new Point(0,0),root).Y).ToArray();
                    Check(actions.Length==3&&ys.Max()-ys.Min()<.5&&actions.All(b=>{var p=b.TranslatePoint(new Point(0,0),root);return p.X>=0&&p.X+b.ActualWidth<=root.ActualWidth+.5;}),label+" keeps three aligned action headings and cards inside the measured page");
                }
                finally{home.Close();}
            }
        }
        finally
        {
            typeof(App).GetProperty("Settings")!.SetValue(app,oldSettings);typeof(App).GetProperty("Ocr")!.SetValue(app,oldOcr);typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});
        }
    }
}

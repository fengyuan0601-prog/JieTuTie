using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Ocr;

internal static partial class Program
{
    private static IEnumerable<DependencyObject> LogicalDescendants(DependencyObject node)
    {
        yield return node;
        foreach(var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())foreach(var descendant in LogicalDescendants(child))yield return descendant;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void TestAccessibilityNames(App app)
    {
        var originalOcr=app.Ocr;using var ocr=new OcrService();typeof(App).GetProperty("Ocr")!.SetValue(app,ocr);HomeWindow? home=null;EditorWindow? editor=null;Window? settings=null;var rows=new List<object>();
        string Name(FrameworkElement element,string surface)
        {
            var peer=UIElementAutomationPeer.CreatePeerForElement(element)??throw new InvalidOperationException("Missing control automation peer");string name=peer.GetName();rows.Add(new{surface,control=element.GetType().Name,name,helpText=peer.GetHelpText()});return name;
        }
        try
        {
            home=new HomeWindow();editor=new EditorWindow(new CaptureDocument(Image(128,128),"合成测试"));
            var main=LogicalDescendants(home).OfType<Button>().Where(b=>new[]{"开始截图","导入图片","贴出图片"}.Contains(System.Windows.Automation.AutomationProperties.GetName(b))).ToArray();
            Check(main.Length==3&&main.Select(b=>Name(b,"home")).SequenceEqual(new[]{"开始截图","导入图片","贴出图片"})&&main.All(b=>!string.IsNullOrWhiteSpace(UIElementAutomationPeer.CreatePeerForElement(b)!.GetHelpText())),"Home primary action peers expose distinct action names and descriptions");
            var buttons=LogicalDescendants(editor).OfType<Button>().ToArray();
            var zoom=new[]{("−","缩小视图"),("100%","恢复 100% 视图"),("+","放大视图")};
            Check(zoom.All(z=>Name(buttons.Single(b=>Equals(b.Content,z.Item1)),"editor")==z.Item2),"Editor zoom peers expose action names rather than mathematical symbols");
            var colors=buttons.Where(b=>System.Windows.Automation.AutomationProperties.GetName(b).StartsWith("标注颜色：",StringComparison.Ordinal)).ToArray();var colorNames=colors.Select(b=>Name(b,"editor")).ToArray();
            Check(colors.Length==6&&colorNames.Distinct().Count()==6&&colorNames.All(n=>n.StartsWith("标注颜色：",StringComparison.Ordinal))&&colors.All(b=>UIElementAutomationPeer.CreatePeerForElement(b)!.GetHelpText().Contains('#')),"Each editor color peer exposes a distinct Chinese color name and its value");
            Check(Name(Field<ComboBox>(editor,"widthChoice"),"editor")=="标注线宽"&&Name(Field<TextBox>(editor,"ocrText"),"editor")=="识别结果","Editor width and recognized-text fields expose explicit names");
            Invoke(editor,"EditText",new Annotation{Kind=AnnotationKind.Text,Start=new Point(10,10),Text="SELF AUTHORED NAME TEST"});var input=Field<TextBox>(editor,"editingText");
            Check(Name(input,"editor")=="标注文字"&&UIElementAutomationPeer.CreatePeerForElement(input)!.GetHelpText().Contains("Enter")&&!UIElementAutomationPeer.CreatePeerForElement(input)!.GetName().Contains(input.Text),"Annotation entry has a stable field name and instructions independent of its content");
            // Build the real form without assigning a native owner or querying the user's startup state.
            settings=(Window)home.GetType().GetMethod("CreateSettingsWindow",Private)!.Invoke(home,new object?[]{false,false})!;
            var fields=LogicalDescendants(settings).OfType<TextBox>().ToArray();var theme=LogicalDescendants(settings).OfType<ComboBox>().Single();
            Check(Name(theme,"settings")=="外观主题"&&fields.Select(t=>Name(t,"settings")).SequenceEqual(new[]{"截图快捷键","贴出图片快捷键","隐藏 / 显示贴图快捷键"}),"Settings theme and all shortcut fields expose names from their visible labels");
            Check(new Window[]{home,editor,settings}.All(w=>!w.IsVisible&&new WindowInteropHelper(w).Handle==IntPtr.Zero),"Automation name checks neither show windows nor create native window handles");
            ArrangeContent(settings,500,500);var settingsContent=(FrameworkElement)settings.Content;var actions=LogicalDescendants(settings).OfType<Button>().Where(b=>Equals(b.Content,"保存设置")||Equals(b.Content,"取消")).ToArray();
            Check(actions.Length==2&&actions.All(b=>{var origin=b.TranslatePoint(new Point(0,0),settingsContent);return origin.Y>=0&&origin.Y+b.ActualHeight<=settingsContent.ActualHeight;}),"Settings save and cancel actions stay visible at compact height");
            string oldCapture=app.Settings.CaptureKey,oldPath=app.ConfigPath;fields[0].Text="self-authored unsaved value";actions.Single(b=>Equals(b.Content,"取消")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(app.Settings.CaptureKey==oldCapture&&app.ConfigPath==oldPath,"Cancelling settings discards uncommitted field changes without writing configuration");
        }
        finally{settings?.Close();editor?.Close();home?.Close();typeof(App).GetProperty("Ocr")!.SetValue(app,originalOcr);}
        string evidence=Path.Combine(AppContext.BaseDirectory,"evidence","accessibility-names.json");Directory.CreateDirectory(Path.GetDirectoryName(evidence)!);File.WriteAllText(evidence,JsonSerializer.Serialize(new{scope="Own unshown WPF automation peers; no external UI Automation, actual screen reader, keyboard focus, desktop input or clipboard access.",settingsStartupStateInjected=true,controls=rows},new JsonSerializerOptions{WriteIndented=true}));
    }
}

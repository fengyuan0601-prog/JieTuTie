using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using JieTuTie;
using JieTuTie.Core;

internal static partial class Program
{
    private static void TestStyledControls()
    {
        var ui=typeof(App).Assembly.GetType("JieTuTie.Ui")!;
        foreach(string theme in new[]{"浅色","深色"})
        {
            ui.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});var editor=new EditorWindow(new CaptureDocument(Image(128,128),"合成测试"));
            try
            {
                ArrangeContent(editor,1150,780);var combo=Field<ComboBox>(editor,"widthChoice");combo.ApplyTemplate();var toggle=(ToggleButton)combo.Template.FindName("Toggle",combo);toggle.ApplyTemplate();var frame=(Border)toggle.Template.FindName("Frame",toggle);
                var bg=((SolidColorBrush)frame.Background).Color;var fg=((SolidColorBrush)combo.Foreground).Color;combo.SelectedItem=5.0;
                Check(bg==((SolidColorBrush)Application.Current.Resources["Card"]).Color&&ConfiguredContrast(fg,bg)>=4.5&&Field<double>(editor,"strokeWidth")==5,theme+" themed line-width control resolves its fill and still updates selection");
                var popup=(Popup)combo.Template.FindName("PART_Popup",combo);var text=Field<TextBox>(editor,"ocrText");text.ApplyTemplate();
                Check(!popup.IsOpen&&text.Template.FindName("PART_ContentHost",text) is ScrollViewer,theme+" templates retain the closed popup and text editing host");
                var selected=(SolidColorBrush)Application.Current.Resources["SelectedFill"];var selectedText=(SolidColorBrush)Application.Current.Resources["SelectedText"];var check=new CheckBox{Content="自制检查"};var host=new StackPanel();host.Children.Add(check);host.Measure(new Size(300,100));host.Arrange(new Rect(0,0,300,100));host.UpdateLayout();
                var checkFg=((SolidColorBrush)check.Foreground).Color;var page=((SolidColorBrush)Application.Current.Resources["Page"]).Color;
                Check(ConfiguredContrast(selected.Color,selectedText.Color)>=4.5&&ConfiguredContrast(checkFg,page)>=4.5&&ConfiguredContrast(Colors.White,Color.FromRgb(72,91,193))>=4.5,theme+" selected tools, checkbox labels and primary actions keep readable configured contrast");host.Children.Clear();
                var colors=Field<System.Collections.Generic.Dictionary<Color,Button>>(editor,"colorButtons");Set(editor,"color",Colors.White);Invoke(editor,"ApplyStyle");Check(colors.Count(p=>System.Windows.Automation.AutomationProperties.GetItemStatus(p.Value)=="当前选中")==1&&System.Windows.Automation.AutomationProperties.GetItemStatus(colors[Colors.White])=="当前选中",theme+" color selection exposes one matching visual and accessibility state");
            }
            finally{editor.Close();}
        }
        ui.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});
    }
}

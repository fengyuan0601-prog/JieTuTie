using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using JieTuTie;

internal static partial class Program
{
    private static double ConfiguredContrast(Color a,Color b)
    {
        static double Linear(byte value){double s=value/255.0;return s<=.04045?s/12.92:Math.Pow((s+.055)/1.055,2.4);}
        static double L(Color color)=>.2126*Linear(color.R)+.7152*Linear(color.G)+.0722*Linear(color.B);
        return (Math.Max(L(a),L(b))+.05)/(Math.Min(L(a),L(b))+.05);
    }
    private static void TestUiContrast()
    {
        var ui=typeof(App).Assembly.GetType("JieTuTie.Ui")!;var samples=new List<object>();
        double Ratio(Color a,Color b)=>ConfiguredContrast(a,b);
        Color Resource(FrameworkElement element,string key)=>((SolidColorBrush)element.FindResource(key)).Color;
        foreach(string theme in new[]{"浅色","深色"})
        {
            ui.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});
            var plain=(Button)ui.GetMethod("Button")!.Invoke(null,new object?[]{"普通按钮",(Action)(()=>{}),null,false})!;
            var primary=(Button)ui.GetMethod("Button")!.Invoke(null,new object?[]{"主要按钮",(Action)(()=>{}),null,true})!;
            var host=new StackPanel();host.Children.Add(plain);host.Children.Add(primary);host.Measure(new Size(500,300));host.Arrange(new Rect(0,0,500,300));host.UpdateLayout();
            var textRatios=(from foreground in new[]{"Text","Muted"} from background in new[]{"Page","Card"} select new{foreground,background,ratio=Ratio(Resource(plain,foreground),Resource(plain,background))}).ToArray();
            Check(textRatios.All(p=>p.ratio>=4.5),theme+" body and muted text exceed 4.5 on page and card palettes");
            var buttonRatios=new List<object>();
            foreach(var item in new[]{(button:plain,name:"normal"),(button:primary,name:"primary")})
            {
                var button=item.button;button.ApplyTemplate();var box=(Border)button.Template.FindName("Box",button);Color foreground=((SolidColorBrush)button.Foreground).Color;
                var states=new[]{("default",((SolidColorBrush)button.Background).Color),("hover",Resource(box,"ButtonHover")),("pressed",Resource(box,"ButtonPressed"))};
                Check(states.All(s=>foreground.A==255&&s.Item2.A==255&&Ratio(foreground,s.Item2)>=4.5),theme+" "+item.name+" button text exceeds 4.5 in default, hover and pressed palettes");
                Color focus=Resource(box,"ButtonFocus");
                var surroundings=new[]{Resource(plain,"Page"),Resource(plain,"Card")};Check(surroundings.All(c=>Ratio(focus,c)>=3),theme+" "+item.name+" outer focus ring exceeds 3 against the page and card behind it (VM Q13)");
                foreach(var state in states)buttonRatios.Add(new{button=item.name,state=state.Item1,foreground=foreground.ToString(),background=state.Item2.ToString(),textRatio=Ratio(foreground,state.Item2),focusRatio=surroundings.Min(c=>Ratio(focus,c))});
            }
            var triggers=plain.Template.Triggers.OfType<Trigger>().ToArray();
            bool BackgroundTrigger(DependencyProperty property,string resource)=>triggers.Any(t=>t.Property==property&&Equals(t.Value,true)&&t.Setters.OfType<Setter>().Any(s=>s.TargetName=="Box"&&s.Property==Border.BackgroundProperty&&s.Value is DynamicResourceExtension d&&Equals(d.ResourceKey,resource)));
            var ring=(Border)plain.Template.FindName("FocusRing",plain);bool focusTrigger=ring!=null&&ring.BorderThickness.Left>=2&&ring.Margin.Left<0&&plain.FocusVisualStyle==null&&triggers.Any(t=>t.Property==UIElement.IsKeyboardFocusedProperty&&Equals(t.Value,true)&&t.Setters.OfType<Setter>().Any(s=>s.TargetName=="FocusRing"&&s.Property==UIElement.VisibilityProperty&&Equals(s.Value,Visibility.Visible)));
            Check(BackgroundTrigger(UIElement.IsMouseOverProperty,"ButtonHover")&&BackgroundTrigger(Button.IsPressedProperty,"ButtonPressed")&&focusTrigger&&!triggers.Where(t=>!(t.Property==UIElement.IsEnabledProperty&&Equals(t.Value,false))).SelectMany(t=>t.Setters.OfType<Setter>()).Any(s=>s.Property==UIElement.OpacityProperty),theme+" template changes state fills and focus border without fading active text");
            samples.Add(new{theme,body=textRatios,buttons=buttonRatios});host.Children.Clear();
        }
        ui.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});
        string evidence=Path.Combine(AppContext.BaseDirectory,"evidence","ui-contrast.json");Directory.CreateDirectory(Path.GetDirectoryName(evidence)!);
        File.WriteAllText(evidence,JsonSerializer.Serialize(new{scope="Configured solid theme colors and actual unshown WPF template/resource wiring. No real hover, keyboard focus, screen pixels or screen reader acceptance.",standard="https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum.html",samples},new JsonSerializerOptions{WriteIndented=true}));
    }
}

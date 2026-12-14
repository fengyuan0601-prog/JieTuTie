using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Automation;
using Microsoft.Win32;

namespace JieTuTie;

internal static partial class Ui
{
    public static Brush Brush(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
    public static bool Dark { get; private set; }
    public static void ApplyTheme(string choice)
    {
        Dark = choice == "深色" || choice == "跟随系统" && (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int v && v == 0);
        var r = Application.Current.Resources;
        r["InkSample"] = (DataTemplate)XamlReader.Parse("""
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
              <StackPanel Orientation="Horizontal">
                <Ellipse Width="10" Height="10" Margin="0,0,4,0" Stroke="{DynamicResource SwatchOutline}"
                         Fill="{Binding Tag, RelativeSource={RelativeSource AncestorType=Button}}"/>
                <TextBlock Text="{Binding}"/>
              </StackPanel>
            </DataTemplate>
            """);
        r["Page"] = Brush(Dark ? "#101A2C" : "#EEF1F9"); r["Card"] = Brush(Dark ? "#1B2942" : "#FFFFFF");
        r["Text"] = Brush(Dark ? "#F5F7FF" : "#17233D"); r["Muted"] = Brush(Dark ? "#BAC5DE" : "#586680");
        r["Line"] = Brush(Dark ? "#34435F" : "#D7DFEF"); r["Accent"] = Brush(Dark ? "#A4B4FF" : "#485BC1");
        r["ButtonHover"] = Brush(Dark ? "#263854" : "#E4E9F6"); r["ButtonPressed"] = Brush(Dark ? "#304563" : "#D5DDEE"); r["ButtonFocus"] = Brush(Dark ? "#A4B4FF" : "#485BC1");
        r["Workspace"] = Brush(Dark ? "#0C1423" : "#E4E9F2");r["SelectedFill"] = Brush(Dark ? "#293B60" : "#E8ECFF");r["SelectedText"] = Brush(Dark ? "#D8E1FF" : "#33459F");r["SwatchOutline"] = Brush(Dark ? "#8295B3" : "#7D8BA4");
        r["Error"]=Brush(Dark?"#FFADB7":"#A92036");r["ErrorFill"]=Brush(Dark?"#322336":"#FFF2F4");
        r["OcrLineFill"]=Brush(Dark?"#20A4B4FF":"#18485BC1");r["OcrLineSelectedFill"]=Brush(Dark?"#50A4B4FF":"#3C485BC1");r["OcrLineErrorFill"]=Brush(Dark?"#40FFADB7":"#28A92036");
        r["ScrollTrack"]=Brush(Dark?"#101A2C":"#EEF1F9");r["ScrollThumb"]=Brush(Dark?"#7183A2":"#7D8BA4");r["ScrollThumbHover"]=Brush(Dark?"#A4B4FF":"#485BC1");ApplyScrollBars(r);
        var window = new Style(typeof(Window)); window.Setters.Add(new Setter(Control.FontFamilyProperty,new FontFamily("Microsoft YaHei UI, Segoe UI"))); window.Setters.Add(new Setter(Control.FontSizeProperty,14.0)); window.Setters.Add(new Setter(Control.ForegroundProperty,new DynamicResourceExtension("Text"))); window.Setters.Add(new Setter(Control.BackgroundProperty,new DynamicResourceExtension("Page"))); r[typeof(Window)]=window;
        var button = new Style(typeof(Button)); button.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(12,8,12,8))); button.Setters.Add(new Setter(FrameworkElement.MarginProperty,new Thickness(3))); button.Setters.Add(new Setter(Control.BackgroundProperty,new DynamicResourceExtension("Card"))); button.Setters.Add(new Setter(Control.ForegroundProperty,new DynamicResourceExtension("Text"))); button.Setters.Add(new Setter(Control.BorderBrushProperty,new DynamicResourceExtension("Line"))); button.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(1))); button.Setters.Add(new Setter(Control.CursorProperty,System.Windows.Input.Cursors.Hand)); button.Setters.Add(new Setter(Control.MinHeightProperty,34.0)); button.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty,null)); 
        button.Setters.Add(new Setter(Control.TemplateProperty,(ControlTemplate)XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Grid xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'><Border x:Name='Box' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='8' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center'/></Border><Border x:Name='FocusRing' Margin='-4' CornerRadius='12' BorderThickness='2' BorderBrush='{DynamicResource ButtonFocus}' IsHitTestVisible='False' Visibility='Collapsed'/></Grid><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Box' Property='Background' Value='{DynamicResource ButtonHover}'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='Box' Property='Background' Value='{DynamicResource ButtonPressed}'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='FocusRing' Property='Visibility' Value='Visible'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate>")));
        r[typeof(Button)] = button; var text = new Style(typeof(TextBox)); text.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(8))); text.Setters.Add(new Setter(Control.BackgroundProperty,new DynamicResourceExtension("Card"))); text.Setters.Add(new Setter(Control.ForegroundProperty,new DynamicResourceExtension("Text"))); text.Setters.Add(new Setter(Control.BorderBrushProperty,new DynamicResourceExtension("Line"))); text.Setters.Add(new Setter(TextBox.CaretBrushProperty,new DynamicResourceExtension("Text"))); 
        text.Setters.Add(new Setter(Control.TemplateProperty,(ControlTemplate)XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='TextBox'><Border x:Name='InputFrame' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='6' Padding='{TemplateBinding Padding}'><ScrollViewer x:Name='PART_ContentHost' Focusable='False'/></Border><ControlTemplate.Triggers><Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='InputFrame' Property='BorderBrush' Value='{DynamicResource ButtonFocus}'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate>")));
        r[typeof(TextBox)]=text;
        var combo=new Style(typeof(ComboBox));combo.Setters.Add(new Setter(Control.ForegroundProperty,new DynamicResourceExtension("Text")));combo.Setters.Add(new Setter(Control.BackgroundProperty,new DynamicResourceExtension("Card")));combo.Setters.Add(new Setter(Control.BorderBrushProperty,new DynamicResourceExtension("Line")));combo.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(1)));combo.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(10,7,30,7)));combo.Setters.Add(new Setter(Control.MinHeightProperty,34.0));
        combo.Setters.Add(new Setter(Control.TemplateProperty,(ControlTemplate)XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ComboBox'><Grid><ToggleButton x:Name='Toggle' Focusable='False' IsTabStop='False' ClickMode='Press' IsChecked='{Binding IsDropDownOpen,Mode=TwoWay,RelativeSource={RelativeSource TemplatedParent}}'><ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Border x:Name='Frame' CornerRadius='7' Background='{Binding Background,RelativeSource={RelativeSource AncestorType=ComboBox}}' BorderBrush='{Binding BorderBrush,RelativeSource={RelativeSource AncestorType=ComboBox}}' BorderThickness='1'><Path Data='M 0 0 L 4 4 L 8 0' Stroke='{DynamicResource Muted}' StrokeThickness='1.5' HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,12,0'/></Border></ControlTemplate></ToggleButton.Template></ToggleButton><ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='Left' VerticalAlignment='Center' IsHitTestVisible='False' Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}'/><Popup x:Name='PART_Popup' Placement='Bottom' PlacementTarget='{Binding ElementName=Toggle}' AllowsTransparency='True' Focusable='False' IsOpen='{TemplateBinding IsDropDownOpen}'><Border Background='{DynamicResource Card}' BorderBrush='{DynamicResource Line}' BorderThickness='1' CornerRadius='8' Padding='4' MinWidth='{Binding ActualWidth,ElementName=Toggle}'><ScrollViewer MaxHeight='300' CanContentScroll='True'><ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/></ScrollViewer></Border></Popup><Border x:Name='FocusRing' BorderBrush='{DynamicResource ButtonFocus}' BorderThickness='2' CornerRadius='7' IsHitTestVisible='False' Visibility='Collapsed'/></Grid><ControlTemplate.Triggers><Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='FocusRing' Property='Visibility' Value='Visible'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate>")));
        r[typeof(ComboBox)]=combo;
        ApplyCheckBoxes(r);ApplyTitleBars();
        var item=new Style(typeof(ComboBoxItem));item.Setters.Add(new Setter(Control.ForegroundProperty,new DynamicResourceExtension("Text")));item.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(10,7,10,7)));item.Setters.Add(new Setter(Control.TemplateProperty,(ControlTemplate)XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ComboBoxItem'><Border x:Name='Item' Background='Transparent' CornerRadius='5' Padding='{TemplateBinding Padding}'><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='Item' Property='Background' Value='{DynamicResource ButtonHover}'/></Trigger><Trigger Property='IsSelected' Value='True'><Setter TargetName='Item' Property='Background' Value='{DynamicResource SelectedFill}'/><Setter Property='Foreground' Value='{DynamicResource SelectedText}'/></Trigger></ControlTemplate.Triggers></ControlTemplate>")));r[typeof(ComboBoxItem)]=item;
        var menu=new Style(typeof(ContextMenu));menu.Setters.Add(new Setter(Control.BackgroundProperty,new DynamicResourceExtension("Card")));menu.Setters.Add(new Setter(Control.ForegroundProperty,new DynamicResourceExtension("Text")));menu.Setters.Add(new Setter(Control.BorderBrushProperty,new DynamicResourceExtension("Line")));menu.Setters.Add(new Setter(Control.FontFamilyProperty,new FontFamily("Microsoft YaHei UI, Segoe UI")));menu.Setters.Add(new Setter(Control.FontSizeProperty,14.0));menu.Setters.Add(new Setter(Control.TemplateProperty,(ControlTemplate)XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ContextMenu'><Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='10' Padding='5'><ItemsPresenter KeyboardNavigation.DirectionalNavigation='Cycle'/></Border></ControlTemplate>")));r["PopupMenuStyle"]=menu;
        var menuItem=new Style(typeof(MenuItem));menuItem.Setters.Add(new Setter(Control.ForegroundProperty,new DynamicResourceExtension("Text")));menuItem.Setters.Add(new Setter(Control.MinHeightProperty,34.0));menuItem.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(10,6,12,6)));menuItem.Setters.Add(new Setter(Control.TemplateProperty,(ControlTemplate)XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='MenuItem'><Border x:Name='MenuRow' Background='Transparent' CornerRadius='6' Padding='{TemplateBinding Padding}'><Grid><Grid.ColumnDefinitions><ColumnDefinition Width='22'/><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions><Path x:Name='Mark' Data='M 1 5 L 4 8 L 10 1' Stroke='{TemplateBinding Foreground}' StrokeThickness='1.7' Width='12' Height='12' VerticalAlignment='Center' Visibility='Hidden'/><ContentPresenter Grid.Column='1' ContentSource='Header' RecognizesAccessKey='True' VerticalAlignment='Center'/><TextBlock Grid.Column='2' Text='{TemplateBinding InputGestureText}' Foreground='{DynamicResource Muted}' Margin='20,0,0,0' VerticalAlignment='Center'/></Grid></Border><ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='MenuRow' Property='Background' Value='{DynamicResource SelectedFill}'/><Setter Property='Foreground' Value='{DynamicResource SelectedText}'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='MenuRow' Property='BorderBrush' Value='{DynamicResource ButtonFocus}'/><Setter TargetName='MenuRow' Property='BorderThickness' Value='1'/></Trigger><Trigger Property='IsChecked' Value='True'><Setter TargetName='Mark' Property='Visibility' Value='Visible'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate>")));r["PopupMenuItemStyle"]=menuItem;
    }
    private static bool titleBarHook;
    // The native caption stayed light in the dark theme (VM Q14); ask DWM for the matching immersive caption on every app window.
    private static void ApplyTitleBars()
    {
        if(!titleBarHook){titleBarHook=true;EventManager.RegisterClassHandler(typeof(Window),FrameworkElement.LoadedEvent,new RoutedEventHandler((sender,_)=>ApplyTitleBar((Window)sender)));}
        if(Application.Current!=null)foreach(Window window in Application.Current.Windows)ApplyTitleBar(window);
    }
    internal static bool ApplyTitleBar(Window window)
    {
        var handle=new System.Windows.Interop.WindowInteropHelper(window).Handle;if(handle==IntPtr.Zero)return false;int dark=Dark?1:0;
        try{return JieTuTie.Platform.NativeMethods.DwmSetWindowAttribute(handle,20,ref dark,sizeof(int))==0;}catch(DllNotFoundException){return false;}
    }
    public static Button Button(string text, Action action, string? hint=null, bool primary=false)
    { var b=new Button{Content=text,ToolTip=hint??text}; b.Click+=(_,_)=>action(); if(primary){b.Background=Brush("#485BC1");b.Foreground=Brush("#FFFFFF");b.Resources["ButtonHover"]=Brush("#3F50AC");b.Resources["ButtonPressed"]=Brush("#34428E");b.BorderThickness=new Thickness(0);} return b; }
    public static T Describe<T>(T element,string name,string? help=null) where T:FrameworkElement
    {AutomationProperties.SetName(element,name);if(help!=null)AutomationProperties.SetHelpText(element,help);return element;}
    public static TextBlock Text(string text, double size=14, bool muted=false) {var t=new TextBlock{Text=text,FontSize=size,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,4)};t.SetResourceReference(TextBlock.ForegroundProperty,muted?"Muted":"Text");return t;}
    public static Border Card(UIElement child){var b=new Border{Child=child,Padding=new Thickness(20),CornerRadius=new CornerRadius(12),Margin=new Thickness(0,8,0,8),BorderThickness=new Thickness(1)};b.SetResourceReference(Border.BackgroundProperty,"Card");b.SetResourceReference(Border.BorderBrushProperty,"Line");return b;}
    public static void Select(Button button,bool selected)
    {
        if(selected){button.SetResourceReference(Control.BackgroundProperty,"SelectedFill");button.SetResourceReference(Control.ForegroundProperty,"SelectedText");button.SetResourceReference(Control.BorderBrushProperty,"Accent");button.FontWeight=FontWeights.SemiBold;}
        else{button.ClearValue(Control.BackgroundProperty);button.ClearValue(Control.ForegroundProperty);button.ClearValue(Control.BorderBrushProperty);button.ClearValue(Control.FontWeightProperty);}
        AutomationProperties.SetItemStatus(button,selected?"当前选中":"");
    }
    public static void SelectGroup<T>(System.Collections.Generic.Dictionary<T, Button> buttons, T selected) where T : notnull
    {
        foreach (var (key, button) in buttons)
        {
            bool active = key.Equals(selected);
            Select(button, active);
            if (!active) button.BorderBrush = Brushes.Transparent;
        }
    }
    public static FrameworkElement Glyph(string kind,bool light=false)
    {
        string data = kind switch
        {
            "capture" => "M3 8V3H8 M16 3H21V8 M21 16V21H16 M8 21H3V16 M7 12H17 M12 7V17",
            "import" => "M5 3H15L20 8V21H5Z M15 3V8H20 M8 16L11 13L14 16L17 12",
            "pin" => "M8 3H16 M9 3V8L6 13V15H18V13L15 8V3 M12 15V22",
            "monitor" => "M2 4H22V17H2Z M12 17V21 M8 21H16",
            "desktop" => "M3 9V4H8 M16 4H21V9 M21 15V20H16 M8 20H3V15 M8 9H16V15H8Z",
            "scroll" => "M5 3H19V21H5Z M12 7V17 M9 14L12 17L15 14",
            "eye" => "M2 12Q12 -2 22 12Q12 26 2 12Z M9 12A3 3 0 1 0 15 12A3 3 0 1 0 9 12",
            "shelf" => "M2 4H22 M6 4V9 M17 4V9 M3 9H11V17H3Z M14 9H21V20H14Z",
            "stack" => "M3 15L1 5L16 2L16.5 4 M5 7H22V21H5Z M5 18L10 13L14 17L17 14L22 19 M16 11H16.2",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        var path = new System.Windows.Shapes.Path { Width = 24, Height = 24, Data = Geometry.Parse(data),
            StrokeThickness = kind == "stack" ? 1.1 : 1.75, StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
        if (light) path.Stroke = Brushes.White;
        else path.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Accent");
        return new Viewbox { Child = path, Width = 24, Height = 24 };
    }
    // Separators are their own containers; a MenuItem ItemContainerStyle applied to one throws when the menu opens.
    public static ContextMenu PopupMenu(){var menu=new ContextMenu{ItemContainerStyleSelector=PopupItemStyles.Instance};menu.SetResourceReference(FrameworkElement.StyleProperty,"PopupMenuStyle");return menu;}
    // First-time image dialogs open in Pictures instead of the program folder; Windows still prefers the folder the user last chose.
    public static string ImageFolder=>Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
    private sealed class PopupItemStyles:StyleSelector{public static readonly PopupItemStyles Instance=new();public override Style? SelectStyle(object item,DependencyObject container)=>container is MenuItem element?element.TryFindResource("PopupMenuItemStyle") as Style:null;}
    public static Separator PopupSeparator()=>new(){Margin=new Thickness(8,4,8,4),Height=1,Template=(ControlTemplate)XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Separator'><Border Background='{DynamicResource Line}' Height='1'/></ControlTemplate>")};
    public static void StyleWindow(Window window)=>window.Style=(Style)Application.Current.Resources[typeof(Window)];
    public static void ShowWithoutActivation(Window window){bool original=window.ShowActivated;window.ShowActivated=false;try{window.Show();}finally{window.ShowActivated=original;}}
    public static void Error(Exception ex, Window? owner=null) { if(owner!=null)MessageBox.Show(owner,ex.Message,"截图钉 · 操作未完成",MessageBoxButton.OK,MessageBoxImage.Warning);else MessageBox.Show(ex.Message,"截图钉 · 操作未完成",MessageBoxButton.OK,MessageBoxImage.Warning); }
}




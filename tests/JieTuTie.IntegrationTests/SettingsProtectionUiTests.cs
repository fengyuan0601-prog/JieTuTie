using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using JieTuTie;

internal static partial class Program
{
    private static void TestSettingsProtectedSelection()
    {
        foreach(string theme in new[]{"浅色","深色"})
        {
            typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{theme});var settings=new SettingsWindow(false);
            try
            {
                string before=Field<string>(settings,"selectedPath"),blocked=Path.Combine(AppContext.BaseDirectory,"JieTuTie.runtimeconfig.json");Set(settings,"ChooseConfigPath",(Func<string?>)(()=>blocked));Invoke(settings,"SelectLocation");
                Check(Field<string>(settings,"selectedPath")==before&&!Field<CheckBox>(settings,"rememberLocation").IsEnabled&&Field<TextBlock>(settings,"status").Text.Contains("不能将程序"),theme+" selecting a protected runtime path shows inline feedback without changing the pending location");
                string allowed=Path.Combine(AppContext.BaseDirectory,"data","synthetic-settings.json");Set(settings,"ChooseConfigPath",(Func<string?>)(()=>allowed));Invoke(settings,"SelectLocation");Set(settings,"ChooseConfigPath",(Func<string?>)(()=>blocked));Invoke(settings,"SelectLocation");
                Check(Field<string>(settings,"selectedPath")==allowed&&Field<CheckBox>(settings,"rememberLocation").IsEnabled&&!File.Exists(allowed),theme+" rejecting a subsequent protected choice retains the last valid choice without writing a settings file");
                ArrangeContent(settings,460,460);var root=(FrameworkElement)settings.Content;var save=Field<Button>(settings,"save");var position=save.TranslatePoint(new Point(0,0),root);
                Check(position.Y+save.ActualHeight<=root.ActualHeight+.1&&new WindowInteropHelper(settings).Handle==IntPtr.Zero,theme+" protected-path feedback keeps compact actions visible with no native chooser or window");
            }
            finally{settings.Close();}
        }
        typeof(App).Assembly.GetType("JieTuTie.Ui")!.GetMethod("ApplyTheme")!.Invoke(null,new object[]{"浅色"});
    }
}

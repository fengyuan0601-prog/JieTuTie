using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Input;
using JieTuTie.Core;

namespace JieTuTie;

public sealed record SettingsCheck(Settings? Value,IReadOnlyDictionary<string,string> Errors)
{
    public bool IsValid=>Value!=null;
}
public sealed record SettingsLoad(Settings Value,string? Warning);

/// <summary>One policy for persisted settings, the form and hotkey registration. No native registration.</summary>
public static class SettingsValidation
{
    public const int MaxGestureLength = 128;
    public static SettingsCheck Check(Settings draft)
    {
        var errors=new Dictionary<string,string>();
        if(draft.Theme is not ("跟随系统" or "浅色" or "深色"))errors["theme"]="请选择跟随系统、浅色或深色。";
        var fields=new[]{(Id:"capture",Label:"截图快捷键",Text:draft.CaptureKey),(Id:"pin",Label:"贴出图片快捷键",Text:draft.PinKey),(Id:"toggle",Label:"隐藏 / 显示贴图快捷键",Text:draft.ToggleKey)};
        var parsed=new Dictionary<string,KeyGesture>();var normalized=new Dictionary<string,string>();
        foreach(var field in fields)
        {
            try{var gesture=ParseGesture(field.Text);parsed[field.Id]=gesture;normalized[field.Id]=new KeyGestureConverter().ConvertToInvariantString(new KeyGesture(gesture.Key,gesture.Modifiers))!;}
            catch(ArgumentException ex){errors[field.Id]=ex.Message;}
        }
        for(int i=0;i<fields.Length;i++)for(int j=i+1;j<fields.Length;j++)
        {
            var first=fields[i];var second=fields[j];
            if(parsed.TryGetValue(first.Id,out var a)&&parsed.TryGetValue(second.Id,out var b)&&a.Modifiers==b.Modifiers&&KeyInterop.VirtualKeyFromKey(a.Key)==KeyInterop.VirtualKeyFromKey(b.Key))
            {errors[first.Id]="与“"+second.Label+"”重复，请使用其他组合。";errors[second.Id]="与“"+first.Label+"”重复，请使用其他组合。";}
        }
        return errors.Count>0?new(null,errors):new(new Settings{Theme=draft.Theme,CaptureKey=normalized["capture"],PinKey=normalized["pin"],ToggleKey=normalized["toggle"]},errors);
    }
    public static Settings Require(Settings draft)
    {
        var result=Check(draft);return result.Value??throw new ArgumentException(string.Join(Environment.NewLine,result.Errors.Values.Distinct()));
    }
    public static Settings ParseJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (json.Length > SettingsStorage.MaxJsonFileBytes) throw new FormatException("设置内容过大，请使用不超过 256 KiB 的设置文件。");
        var settings=JsonSerializer.Deserialize<Settings>(json)??throw new JsonException("设置文件为空。");
        var result=Check(settings);return result.Value??throw new FormatException("设置内容包含无效主题、快捷键或重复组合。");
    }
    public static Settings ReadFile(string path) => ParseJson(SettingsStorage.ReadJsonFile(path));
    public static SettingsLoad LoadFile(string path)
    {
        try { return new(ReadFile(path),null); }
        catch(Exception ex) when(ex is FileNotFoundException or DirectoryNotFoundException) { return new(new Settings(),null); }
        catch(InvalidDataException) { return new(new Settings(),"设置文件超过 256 KiB，当前使用默认选项。原文件未改动，请在设置中检查或选择其他位置。"); }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or FormatException)
        { return new(new Settings(),"设置无法读取或内容无效，当前使用默认选项。原文件未改动，可在设置中修正或选择其他位置。"); }
    }
    internal static KeyGesture ParseGesture(string? text)
    {
        if(string.IsNullOrWhiteSpace(text))throw new ArgumentException("请输入组合键，如 Ctrl+Alt+A。");
        if(text.Length>MaxGestureLength)throw new ArgumentException("组合键最多 128 个字符，请使用如 Ctrl+Alt+A 的格式。");
        KeyGesture gesture;
        try{gesture=(KeyGesture)new KeyGestureConverter().ConvertFromInvariantString(text.Trim())!;}
        catch(Exception ex)when(ex is ArgumentException or NotSupportedException or FormatException){throw new ArgumentException("无法识别这个组合键，请使用如 Ctrl+Alt+A 的格式。");}
        if(gesture==null||gesture.Modifiers==ModifierKeys.None)throw new ArgumentException("请至少使用 Ctrl、Alt 或 Shift 中的一种修饰键。");
        if((gesture.Modifiers&~(ModifierKeys.Control|ModifierKeys.Alt|ModifierKeys.Shift))!=0)throw new ArgumentException("暂不支持 Windows 键组合，请改用 Ctrl、Alt 或 Shift。");
        if(gesture.Key is Key.None or Key.System or Key.ImeProcessed or Key.DeadCharProcessed or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin||KeyInterop.VirtualKeyFromKey(gesture.Key)==0)
            throw new ArgumentException("组合键还需要一个字母、数字或其他有效按键。");
        return gesture;
    }
}

/// <summary>Preserve the old startup choice if the settings file cannot be saved.</summary>
internal static class SettingsTransaction
{
    public static void Apply(bool requestedStartup,Func<bool> readStartup,Action<bool> writeStartup,Action save)
    {
        bool before=readStartup();bool changed=before!=requestedStartup;
        if(changed)writeStartup(requestedStartup);
        try{save();}
        catch(Exception saveError)
        {
            if(changed)
            {
                try{writeStartup(before);}
                catch(Exception restoreError){throw new InvalidOperationException("设置保存失败，恢复开机启动选项也未成功。请检查系统启动项后重试。",new AggregateException(saveError,restoreError));}
            }
            throw;
        }
    }
}

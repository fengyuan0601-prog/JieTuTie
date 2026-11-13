using System;
using System.IO;
using Microsoft.Win32;

namespace JieTuTie.Platform;

/// <summary>Explicit, current-user opt-in; never overwrites another installation's entry.</summary>
public sealed class StartupRegistration
{
    private const string DefaultKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "JieTuTie";
    private readonly string command;
    private readonly RegistryKey user;
    private readonly string keyPath;

    public StartupRegistration(string executablePath) : this(executablePath, Registry.CurrentUser, DefaultKeyPath) { }
    internal StartupRegistration(string executablePath, RegistryKey user, string keyPath)
    {
        if (!Path.IsPathFullyQualified(executablePath) || executablePath.Contains('"'))
            throw new ArgumentException("启动程序路径无效。", nameof(executablePath));
        command = '"' + Path.GetFullPath(executablePath) + '"';
        this.user = user;
        this.keyPath = keyPath;
    }
    public bool IsEnabled
    {
        get { using var key = user.OpenSubKey(keyPath); return Matches(key?.GetValue(Name) as string, command); }
    }
    public static bool Matches(string? existing, string expected) => string.Equals(existing, expected, StringComparison.OrdinalIgnoreCase);
    public void SetEnabled(bool enabled)
    {
        using var key = user.OpenSubKey(keyPath, writable: true) ?? throw new InvalidOperationException("无法打开当前用户的启动项设置。");
        var value = key.GetValue(Name);
        var existing = value as string;
        if (enabled)
        {
            if (value != null && !Matches(existing, command)) throw new InvalidOperationException("另一个截图贴安装位置已设置开机启动，请先在该版本中关闭。");
            key.SetValue(Name, command, RegistryValueKind.String);
        }
        else if (Matches(existing, command)) key.DeleteValue(Name, false);
    }
}

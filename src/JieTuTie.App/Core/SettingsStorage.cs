// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace JieTuTie.Core;

public sealed record SettingsLocation(string Path, bool HasOverride, string? Warning);
public sealed record SettingsSave(string Path, bool Remembered, string? Warning);

/// <summary>Only explicit configuration writes. Never silently switches to another directory.</summary>
public static class SettingsStorage
{
    public const string LocationFileName = "settings-location.json";
    public const int MaxJsonFileBytes = 256 * 1024;
    private sealed record LocationRecord(int Version, string ConfigFile);

    public static SettingsLocation ResolveLocation(string programDirectory, string defaultPath)
    {
        string root = Path.GetFullPath(programDirectory);
        string locationFile = Path.Combine(root, LocationFileName);
        try
        {
            var record = JsonSerializer.Deserialize<LocationRecord>(ReadJsonFile(locationFile));
            if (record is null || record.Version != 1 || string.IsNullOrWhiteSpace(record.ConfigFile)) throw new FormatException();
            string path;
            if (Path.IsPathFullyQualified(record.ConfigFile)) path = NormalizePath(record.ConfigFile);
            else
            {
                path = NormalizePath(Path.Combine(root, record.ConfigFile));
                if (!IsWithin(root, path)) throw new FormatException();
            }
            path=ValidateConfigPath(path,root);
            return new(path, true, null);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return new(NormalizePath(defaultPath), false, null);
        }
        catch (InvalidDataException)
        {
            return new(NormalizePath(defaultPath), false, "已记住的设置位置文件超过 256 KiB，当前使用默认位置。原文件未改动，可在设置中重新选择。");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or FormatException or NotSupportedException)
        {
            return new(NormalizePath(defaultPath), false, "已记住的设置位置不可用，当前使用默认位置。可在设置中重新选择。");
        }
    }

    /// <summary>Read configuration without allocating an unbounded string; preserve BOM handling.</summary>
    public static string ReadJsonFile(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return ReadJson(file);
    }

    internal static string ReadJson(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        long remaining = source.CanSeek ? source.Length - source.Position : 0;
        if (remaining > MaxJsonFileBytes) throw JsonTooLarge();
        using var bytes = new MemoryStream((int)Math.Clamp(remaining, 0, MaxJsonFileBytes));
        var buffer = new byte[4096];
        while (true)
        {
            int count = source.Read(buffer, 0, (int)Math.Min(buffer.Length, MaxJsonFileBytes + 1L - bytes.Length));
            if (count == 0) break;
            if (bytes.Length + count > MaxJsonFileBytes) throw JsonTooLarge();
            bytes.Write(buffer, 0, count);
        }
        bytes.Position = 0;
        using var reader = new StreamReader(bytes, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    private static InvalidDataException JsonTooLarge() => new("设置文件超过 256 KiB，未继续读取；原文件未改动。");

    public static SettingsSave Save<T>(T settings, string path, string programDirectory, bool rememberLocation)
    {
        path = ValidateConfigPath(path,programDirectory);
        string root = Path.GetFullPath(programDirectory);
        WriteJsonAtomic(path, settings);
        if (!rememberLocation) return new(path, false, null);
        try
        {
            string recorded = IsWithin(root, path) ? Path.GetRelativePath(root, path) : path;
            WriteJsonAtomic(Path.Combine(root, LocationFileName), new LocationRecord(1, recorded));
            return new(path, true, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(path, false, "设置已保存，但程序目录无法记录新位置；本次进程继续使用所选位置，重启后仍使用原位置。");
        }
    }

    public static void WriteJsonAtomic<T>(string path, T value)
    {
        path = NormalizePath(path);
        string json = JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true });
        string folder = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(folder);
        string temporary = Path.Combine(folder, "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false), leaveOpen: true);
                writer.Write(json); writer.Flush(); stream.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    public static string NormalizePath(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) || !Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("请选择本机绝对路径下的 JSON 设置文件。");
        return Path.GetFullPath(path);
    }

    /// <summary>Configuration may not replace this installation's runtime, model records or listed payloads.</summary>
    public static string ValidateConfigPath(string path,string programDirectory)
    {
        path=NormalizePath(path);string root=Path.GetFullPath(programDirectory);
        foreach(string reserved in new[]{LocationFileName,"JieTuTie.runtimeconfig.json","JieTuTie.deps.json","BUILD_INFO.json",Path.Combine("models","models.lock.json")})
            if(path.Equals(Path.Combine(root,reserved),StringComparison.OrdinalIgnoreCase))throw new ArgumentException("不能将程序文件或位置记录作为设置文件，请选择 data 目录或其他本机 JSON 文件。");
        if(!IsWithin(root,path)||IsWithin(Path.Combine(root,"data"),path))return path;
        string manifest=Path.Combine(root,"PACKAGE_SHA256SUMS.txt");
        if(!File.Exists(manifest))return path;
        try
        {
            if(new FileInfo(manifest).Length>4L*1024*1024)throw new IOException("Program manifest exceeds its verification limit.");
            foreach(string line in File.ReadLines(manifest))
            {
                if(line.Length<=66||line.Substring(64,2)!="  "||!line.Take(64).All(char.IsAsciiHexDigit))continue;
                string relative=line[66..].Replace('/',Path.DirectorySeparatorChar);
                if(Path.IsPathRooted(relative))continue;
                string payload;
                try{payload=Path.GetFullPath(Path.Combine(root,relative));}catch(Exception ex)when(ex is ArgumentException or NotSupportedException){continue;}
                if(IsWithin(root,payload)&&payload.Equals(path,StringComparison.OrdinalIgnoreCase))throw new ArgumentException("所选文件属于程序发行内容，请选择 data 目录或其他本机 JSON 文件。");
            }
        }
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException)
        {throw new ArgumentException("无法核对程序文件清单，请选择 data 目录或程序目录以外的设置位置。",ex);}
        return path;
    }

    private static bool IsWithin(string directory, string path) => path.StartsWith(Path.EndsInDirectorySeparator(directory) ? directory : directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}

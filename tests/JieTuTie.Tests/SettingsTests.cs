// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using JieTuTie.Core;

namespace JieTuTie.Tests;
internal static partial class Program
{
    static partial void RunSettingsTests()
    {
        string Root() { string path=Path.Combine(_scratch,"settings-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(path);return path; }
        Test("settings default location does not create a file or change mode",()=>{
            string root=Root(),path=Path.Combine(root,"data","settings.json");var resolved=SettingsStorage.ResolveLocation(root,path);
            Equal(path,resolved.Path);True(!resolved.HasOverride&&resolved.Warning==null&&!File.Exists(path));
        });
        Test("settings atomic create and overwrite retain valid JSON without temporary files",()=>{
            string root=Root(),path=Path.Combine(root,"settings.json");SettingsStorage.WriteJsonAtomic(path,new{Theme="浅色"});SettingsStorage.WriteJsonAtomic(path,new{Theme="深色"});
            using var json=JsonDocument.Parse(File.ReadAllText(path));Equal("深色",json.RootElement.GetProperty("Theme").GetString());True(!Directory.EnumerateFiles(root,"*.tmp").Any());
        });
        Test("failed settings overwrite preserves old JSON and cleans the temporary file",()=>{
            string root=Root(),path=Path.Combine(root,"settings.json");SettingsStorage.WriteJsonAtomic(path,new{Theme="浅色"});string before=File.ReadAllText(path);
            using(var locked=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.None))Throws<IOException>(()=>SettingsStorage.WriteJsonAtomic(path,new{Theme="深色"}));
            Equal(before,File.ReadAllText(path));True(!Directory.EnumerateFiles(root,"*.tmp").Any());
        });
        Test("unremembered settings selection saves only the explicit target",()=>{
            string root=Root(),program=Path.Combine(root,"app"),original=Path.Combine(program,"data","settings.json"),chosen=Path.Combine(root,"chosen","settings.json");
            SettingsStorage.WriteJsonAtomic(original,new{Theme="浅色"});string before=File.ReadAllText(original);
            var saved=SettingsStorage.Save(new{Theme="深色"},chosen,program,false);
            True(!saved.Remembered&&saved.Warning==null&&File.Exists(chosen));Equal(before,File.ReadAllText(original));Equal(original,SettingsStorage.ResolveLocation(program,original).Path);
        });
        Test("remembered external settings location resolves after a new load",()=>{
            string root=Root(),program=Path.Combine(root,"app"),original=Path.Combine(program,"data","settings.json"),chosen=Path.Combine(root,"chosen","settings.json");
            var saved=SettingsStorage.Save(new{Theme="深色"},chosen,program,true);var resolved=SettingsStorage.ResolveLocation(program,original);
            True(saved.Remembered&&resolved.HasOverride&&resolved.Warning==null);Equal(chosen,resolved.Path);
        });
        Test("remembered in-folder settings remain relative when the portable folder moves",()=>{
            string root=Root(),program=Path.Combine(root,"app"),chosen=Path.Combine(program,"custom","settings.json"),moved=Path.Combine(root,"moved");
            SettingsStorage.Save(new{Theme="深色"},chosen,program,true);Directory.CreateDirectory(Path.Combine(moved,"custom"));File.Copy(chosen,Path.Combine(moved,"custom","settings.json"));File.Copy(Path.Combine(program,SettingsStorage.LocationFileName),Path.Combine(moved,SettingsStorage.LocationFileName));
            var resolved=SettingsStorage.ResolveLocation(moved,Path.Combine(moved,"data","settings.json"));Equal(Path.Combine(moved,"custom","settings.json"),resolved.Path);True(resolved.HasOverride&&resolved.Warning==null);
            using var json=JsonDocument.Parse(File.ReadAllText(resolved.Path));Equal("深色",json.RootElement.GetProperty("Theme").GetString());
        });
        Test("malformed remembered location reports a warning and preserves the original record",()=>{
            string root=Root(),record=Path.Combine(root,SettingsStorage.LocationFileName),fallback=Path.Combine(root,"data","settings.json");File.WriteAllText(record,"invalid-json");
            var result=SettingsStorage.ResolveLocation(root,fallback);Equal(fallback,result.Path);True(!result.HasOverride&&!string.IsNullOrEmpty(result.Warning));Equal("invalid-json",File.ReadAllText(record));
        });
        Test("relative remembered location cannot escape the portable folder",()=>{
            string root=Root(),fallback=Path.Combine(root,"data","settings.json");SettingsStorage.WriteJsonAtomic(Path.Combine(root,SettingsStorage.LocationFileName),new{Version=1,ConfigFile=@"..\outside\settings.json"});
            var result=SettingsStorage.ResolveLocation(root,fallback);Equal(fallback,result.Path);True(!result.HasOverride&&!string.IsNullOrEmpty(result.Warning));
        });
        Test("unreadable location record reports a warning without modifying settings",()=>{
            string root=Root(),chosen=Path.Combine(root,"chosen.json"),fallback=Path.Combine(root,"data","settings.json");SettingsStorage.Save(new{Theme="深色"},chosen,root,true);
            string record=Path.Combine(root,SettingsStorage.LocationFileName),before=File.ReadAllText(record);SettingsLocation resolved;
            using(var locked=new FileStream(record,FileMode.Open,FileAccess.Read,FileShare.None))resolved=SettingsStorage.ResolveLocation(root,fallback);
            Equal(fallback,resolved.Path);True(!resolved.HasOverride&&!string.IsNullOrEmpty(resolved.Warning));Equal(before,File.ReadAllText(record));True(File.Exists(chosen));
        });
        Test("failed location-record update retains the new settings and leaves the old location intact",()=>{
            string root=Root(),program=Path.Combine(root,"app"),original=Path.Combine(program,"data","settings.json"),chosen=Path.Combine(root,"chosen","settings.json");
            SettingsStorage.Save(new{Theme="浅色"},original,program,true);string record=Path.Combine(program,SettingsStorage.LocationFileName),before=File.ReadAllText(record);SettingsSave saved;
            using(var locked=new FileStream(record,FileMode.Open,FileAccess.Read,FileShare.None))saved=SettingsStorage.Save(new{Theme="深色"},chosen,program,true);
            True(File.Exists(chosen)&&!saved.Remembered&&!string.IsNullOrEmpty(saved.Warning));Equal(before,File.ReadAllText(record));Equal(original,SettingsStorage.ResolveLocation(program,original).Path);True(!Directory.EnumerateFiles(program,"*.tmp").Any());
        });
        Test("configuration selection rejects nonlocal paths and its reserved location record",()=>{
            string root=Root(),record=Path.Combine(root,SettingsStorage.LocationFileName);File.WriteAllText(record,"keep");
            Throws<ArgumentException>(()=>SettingsStorage.Save(new{Theme="深色"},record,root,true));Equal("keep",File.ReadAllText(record));
            Throws<ArgumentException>(()=>SettingsStorage.NormalizePath(@"\\server\share\settings.json"));Throws<ArgumentException>(()=>SettingsStorage.NormalizePath("settings.json"));Throws<ArgumentException>(()=>SettingsStorage.NormalizePath(Path.Combine(root,"settings.txt")));
        });
    }
}

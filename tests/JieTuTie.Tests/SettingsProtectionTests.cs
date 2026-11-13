using System;
using System.IO;
using System.Linq;
using JieTuTie.Core;

namespace JieTuTie.Tests;
internal static partial class Program
{
    static partial void RunSettingsProtectionTests()
    {
        string Root(){string path=Path.Combine(_scratch,"protected-settings-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(path);return path;}
        foreach(string relative in new[]{"JieTuTie.runtimeconfig.json","JieTuTie.deps.json","BUILD_INFO.json",Path.Combine("models","models.lock.json"),SettingsStorage.LocationFileName})
        {
            Test("settings cannot replace program-owned JSON: "+relative,()=>{
                string root=Root(),path=Path.Combine(root,relative);Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllText(path,"{\"fixture\":true}");Throws<ArgumentException>(()=>SettingsStorage.Save(new{Theme="深色"},path,root,true));Equal("{\"fixture\":true}",File.ReadAllText(path));True(!Directory.EnumerateFiles(Path.GetDirectoryName(path)!,"*.tmp").Any());
            });
        }
        Test("bundle-manifest JSON is protected while custom JSON remains selectable",()=>{
            string root=Root(),owned=Path.Combine(root,"assets","record.json"),custom=Path.Combine(root,"custom","settings.json");Directory.CreateDirectory(Path.GetDirectoryName(owned)!);File.WriteAllText(owned,"original bundle record");File.WriteAllText(Path.Combine(root,"PACKAGE_SHA256SUMS.txt"),new string('0',64)+"  assets/record.json\n");Throws<ArgumentException>(()=>SettingsStorage.Save(new{Theme="深色"},owned,root,false));Equal("original bundle record",File.ReadAllText(owned));SettingsStorage.Save(new{Theme="深色"},custom,root,false);True(File.Exists(custom));
        });
        Test("protected settings paths are normalized before matching",()=>{
            string root=Root();Directory.CreateDirectory(Path.Combine(root,"assets"));string path=Path.Combine(root,"assets","..","JIETUTIE.RUNTIMECONFIG.JSON");Throws<ArgumentException>(()=>SettingsStorage.ValidateConfigPath(path,root));True(!File.Exists(Path.Combine(root,"JieTuTie.runtimeconfig.json")));
        });
        Test("remembered program-file target falls back without altering its record",()=>{
            string root=Root(),target=Path.Combine(root,"JieTuTie.runtimeconfig.json"),fallback=Path.Combine(root,"data","settings.json"),record=Path.Combine(root,SettingsStorage.LocationFileName);File.WriteAllText(target,"original runtime fixture");SettingsStorage.WriteJsonAtomic(record,new{Version=1,ConfigFile="JieTuTie.runtimeconfig.json"});string before=File.ReadAllText(record);var result=SettingsStorage.ResolveLocation(root,fallback);Equal(fallback,result.Path);True(!result.HasOverride&&!string.IsNullOrWhiteSpace(result.Warning));Equal(before,File.ReadAllText(record));Equal("original runtime fixture",File.ReadAllText(target));
        });
        Test("unreadable program manifest refuses in-bundle custom paths but permits data and external paths",()=>{
            string root=Root(),manifest=Path.Combine(root,"PACKAGE_SHA256SUMS.txt"),target=Path.Combine(root,"settings.json"),data=Path.Combine(root,"data","settings.json"),outside=Path.Combine(Root(),"external.json");File.WriteAllText(manifest,"fixture");File.WriteAllText(target,"keep");using(var held=new FileStream(manifest,FileMode.Open,FileAccess.Read,FileShare.None)){Throws<ArgumentException>(()=>SettingsStorage.Save(new{Theme="深色"},target,root,false));SettingsStorage.Save(new{Theme="深色"},data,root,false);SettingsStorage.Save(new{Theme="深色"},outside,root,false);}Equal("keep",File.ReadAllText(target));True(File.Exists(data)&&File.Exists(outside));
        });
        Test("oversized program manifest is rejected before scanning",()=>{
            string root=Root(),manifest=Path.Combine(root,"PACKAGE_SHA256SUMS.txt");using(var stream=File.Create(manifest))stream.SetLength(4L*1024*1024+1);Throws<ArgumentException>(()=>SettingsStorage.ValidateConfigPath(Path.Combine(root,"custom.json"),root));Equal(Path.Combine(root,"data","settings.json"),SettingsStorage.ValidateConfigPath(Path.Combine(root,"data","settings.json"),root));
        });
        Test("invalid and escaping manifest entries do not reserve unrelated user files",()=>{
            string root=Root(),custom=Path.Combine(root,"settings.json");File.WriteAllText(Path.Combine(root,"PACKAGE_SHA256SUMS.txt"),"invalid\n"+new string('0',64)+"  ../outside.json\n"+new string('0',64)+"  E:/unrelated/settings.json\n");SettingsStorage.Save(new{Theme="浅色"},custom,root,false);True(File.Exists(custom));
        });
    }
}

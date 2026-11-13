using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using JieTuTie.Core;

namespace JieTuTie.Tests;
internal static partial class Program
{
    static void RunSettingsReadTests()
    {
        string Root(){string root=Path.Combine(_scratch,"settings-read-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);return root;}
        foreach(var encoding in new Encoding[]{new UTF8Encoding(false),new UTF8Encoding(true),Encoding.Unicode,Encoding.BigEndianUnicode,Encoding.UTF32,new UTF32Encoding(true,true)})
        {
            var current=encoding;
            Test("bounded settings reader preserves BOM decoding: "+current.WebName+"/"+current.GetPreamble().Length,()=>
            {
                string path=Path.Combine(Root(),"settings.json");const string json="{\"Theme\":\"深色\",\"note\":\"截图贴😀\"}";File.WriteAllText(path,json,current);Equal(json,SettingsStorage.ReadJsonFile(path));
            });
        }
        Test("settings reader accepts a valid JSON file exactly at the byte limit",()=>
        {
            string path=Path.Combine(Root(),"settings.json"),json=new string(' ',SettingsStorage.MaxJsonFileBytes-2)+"{}";File.WriteAllText(path,json,new UTF8Encoding(false));Equal(json,SettingsStorage.ReadJsonFile(path));
        });
        Test("oversized settings file is rejected and preserved",()=>
        {
            string path=Path.Combine(Root(),"settings.json");using(var file=File.Create(path))file.SetLength(SettingsStorage.MaxJsonFileBytes+1);Throws<InvalidDataException>(()=>SettingsStorage.ReadJsonFile(path));Equal(SettingsStorage.MaxJsonFileBytes+1,new FileInfo(path).Length);True(!Directory.EnumerateFiles(Path.GetDirectoryName(path)!,"*.tmp").Any());
        });
        Test("settings reader checks the opened stream length before reading any bytes",()=>
        {
            using var source=new CountingSettingsStream(new byte[1],true,SettingsStorage.MaxJsonFileBytes+1);Throws<InvalidDataException>(()=>SettingsStorage.ReadJson(source));Equal(0,source.BytesRead);
        });
        Test("non-seekable settings input cannot exceed the byte limit",()=>
        {
            using var source=new CountingSettingsStream(new byte[SettingsStorage.MaxJsonFileBytes+100],false,0);Throws<InvalidDataException>(()=>SettingsStorage.ReadJson(source));Equal(SettingsStorage.MaxJsonFileBytes+1,source.BytesRead);True(source.CanRead);
        });
        Test("settings input whose length understates its data is still bounded",()=>
        {
            using var source=new CountingSettingsStream(new byte[SettingsStorage.MaxJsonFileBytes+100],true,2);Throws<InvalidDataException>(()=>SettingsStorage.ReadJson(source));Equal(SettingsStorage.MaxJsonFileBytes+1,source.BytesRead);
        });
        Test("small non-seekable settings input is decoded without taking ownership",()=>
        {
            using var source=new CountingSettingsStream(Encoding.UTF8.GetBytes("{\"Theme\":\"浅色\"}"),false,0);Equal("{\"Theme\":\"浅色\"}",SettingsStorage.ReadJson(source));True(source.CanRead);
        });
        Test("settings reader starts at the supplied stream position",()=>
        {
            using var source=new MemoryStream(Encoding.UTF8.GetBytes("prefix{}"));source.Position=6;Equal("{}",SettingsStorage.ReadJson(source));True(source.CanRead);
        });
        Test("missing and exclusively locked settings files retain their IO error behavior",()=>
        {
            string path=Path.Combine(Root(),"settings.json");Throws<FileNotFoundException>(()=>SettingsStorage.ReadJsonFile(path));File.WriteAllText(path,"{}");using var held=new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None);Throws<IOException>(()=>SettingsStorage.ReadJsonFile(path));
        });
        Test("settings reader releases file handles after both success and size rejection",()=>
        {
            string path=Path.Combine(Root(),"settings.json");File.WriteAllText(path,"{}");Equal("{}",SettingsStorage.ReadJsonFile(path));using(var held=new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None))held.SetLength(SettingsStorage.MaxJsonFileBytes+1);Throws<InvalidDataException>(()=>SettingsStorage.ReadJsonFile(path));using(var held=new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None))Equal(SettingsStorage.MaxJsonFileBytes+1,held.Length);
        });
        Test("oversized remembered location falls back without changing either file",()=>
        {
            string root=Root(),fallback=Path.Combine(root,"data","settings.json"),record=Path.Combine(root,SettingsStorage.LocationFileName);string json=new string(' ',SettingsStorage.MaxJsonFileBytes)+JsonSerializer.Serialize(new{Version=1,ConfigFile="other.json"});File.WriteAllText(record,json,new UTF8Encoding(false));var result=SettingsStorage.ResolveLocation(root,fallback);Equal(fallback,result.Path);True(!result.HasOverride&&!string.IsNullOrWhiteSpace(result.Warning));Equal(json,File.ReadAllText(record));True(!File.Exists(fallback));
        });
        Test("normal remembered relative and absolute settings locations still resolve",()=>
        {
            string root=Root(),fallback=Path.Combine(root,"fallback.json");foreach(string target in new[]{"data/settings.json",Path.Combine(Root(),"elsewhere.json")}){SettingsStorage.WriteJsonAtomic(Path.Combine(root,SettingsStorage.LocationFileName),new{Version=1,ConfigFile=target});var result=SettingsStorage.ResolveLocation(root,fallback);True(result.HasOverride&&result.Warning==null);Equal(Path.GetFullPath(Path.Combine(root,target)),result.Path);}
        });
    }
    sealed class CountingSettingsStream:Stream
    {
        readonly MemoryStream inner;readonly bool seek;readonly long reportedLength;public int BytesRead{get;private set;}
        public CountingSettingsStream(byte[] data,bool seek,long reportedLength){inner=new MemoryStream(data);this.seek=seek;this.reportedLength=reportedLength;}
        public override bool CanRead=>inner.CanRead;public override bool CanSeek=>seek;public override bool CanWrite=>false;public override long Length=>reportedLength;public override long Position{get=>inner.Position;set=>inner.Position=value;}
        public override int Read(byte[] buffer,int offset,int count){int read=inner.Read(buffer,offset,count);BytesRead+=read;return read;}
        public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();public override void Flush()=>throw new NotSupportedException();public override void SetLength(long value)=>throw new NotSupportedException();public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();protected override void Dispose(bool disposing){if(disposing)inner.Dispose();base.Dispose(disposing);}
    }
}

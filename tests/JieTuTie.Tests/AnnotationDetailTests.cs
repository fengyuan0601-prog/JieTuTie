using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using JieTuTie.Core;
using JieTuTie.Imaging;

namespace JieTuTie.Tests;
internal static partial class Program
{
    static partial void RunAnnotationDetailTests()
    {
        static double Linear(byte value){double s=value/255.0;return s<=.04045?s/12.92:Math.Pow((s+.055)/1.055,2.4);}
        static double Light(Color color)=>.2126*Linear(color.R)+.7152*Linear(color.G)+.0722*Linear(color.B);
        foreach(string hex in new[]{"#F05252","#F5A623","#39A96B","#485BC1","#FFFFFF","#17233D"})
        {
            Test("number ink stays readable on palette fill "+hex,()=>
            {
                var fill=(Color)ColorConverter.ConvertFromString(hex);var annotation=new Annotation{Kind=AnnotationKind.Number,Start=new Point(64,64),Number=1000,Color=fill};
                var label=DocumentRenderer.CreateNumberLabel(annotation);var ink=DocumentRenderer.NumberInk(fill);double high=Math.Max(Light(fill),Light(ink)),low=Math.Min(Light(fill),Light(ink));True((high+.05)/(low+.05)>=4.5);
                True(label.WidthIncludingTrailingWhitespace<=annotation.Bounds.Width*.71&&label.Height<=annotation.Bounds.Height*.71);
                var doc=new CaptureDocument(Solid(128,128,Colors.Transparent));doc.Add(annotation);var pixels=Pixels(DocumentRenderer.Render(doc));double radius=annotation.Bounds.Width/2;
                for(int y=0;y<128;y++)for(int x=0;x<128;x++)if((new Point(x+.5,y+.5)-annotation.Start).Length>radius+1.5)True(pixels[(y*128+x)*4+3]<=32);
            });
        }
        Test("white number badge exports visible dark glyphs",()=>
        {
            var doc=new CaptureDocument(Solid(128,128,Colors.White));doc.Add(new Annotation{Kind=AnnotationKind.Number,Start=new Point(64,64),Color=Colors.White});var bytes=Pixels(DocumentRenderer.Render(doc));
            int glyphs=0;for(int y=50;y<78;y++)for(int x=50;x<78;x++){int i=(y*128+x)*4;if(bytes[i]<180&&bytes[i+1]<180&&bytes[i+2]<180)glyphs++;}True(glyphs>15);
        });
        foreach(double size in new[]{6.0,24,512})Test("number labels retain their source badge size at font "+size,()=>
        {
            var a=new Annotation{Kind=AnnotationKind.Number,Start=new Point(64,64),FontSize=size,Number=1000};var before=a.Bounds;var label=DocumentRenderer.CreateNumberLabel(a);
            Equal(before,a.Bounds);Equal(size,a.FontSize);True(label.WidthIncludingTrailingWhitespace<=before.Width*.71&&label.Height<=before.Height*.71);
            foreach(int number in new[]{1,10,100,1000,int.MaxValue,int.MinValue}){label=DocumentRenderer.CreateNumberLabel(a with{Number=number});True(double.IsFinite(label.Width)&&label.Width>0&&label.WidthIncludingTrailingWhitespace<=before.Width*.71&&label.Height<=before.Height*.71);}
        });
        foreach(var direction in new[]{new Vector(1,0),new Vector(-1,0),new Vector(0,1),new Vector(0,-1)})Test("painted arrow head is selectable in direction "+direction,()=>
        {
            Point end=new(180,180);var across=new Vector(-direction.Y,direction.X);var a=new Annotation{Kind=AnnotationKind.Arrow,Start=end-direction*120,End=end,StrokeWidth=12};var doc=new CaptureDocument(Solid(360,360,Colors.White));doc.Add(a);
            Point inside=end-direction*42+across*18;Equal(a.Id,DocumentRenderer.HitTest(doc,inside,0)?.Id);True(DocumentRenderer.HitTest(doc,end-direction*42+across*25,0)==null);
            Equal(a.Id,DocumentRenderer.HitTest(doc,end-direction*42+across*25,8)?.Id);True(DocumentRenderer.HitTest(doc,end-direction*42+across*40,8)==null);
        });
        Test("short arrow can be selected behind its shaft",()=>
        {
            var a=new Annotation{Kind=AnnotationKind.Arrow,Start=new Point(100,100),End=new Point(105,100),StrokeWidth=12};var doc=new CaptureDocument(Solid(160,160,Colors.White));doc.Add(a);Equal(a.Id,DocumentRenderer.HitTest(doc,new Point(65,112),0)?.Id);True(DocumentRenderer.HitTest(doc,new Point(60,140),0)==null);
        });
        Test("overlapping arrow heads preserve topmost object order",()=>
        {
            var a=new Annotation{Kind=AnnotationKind.Arrow,Start=new Point(40,100),End=new Point(140,100),StrokeWidth=12};var doc=new CaptureDocument(Solid(180,160,Colors.White));doc.Add(a);var b=a with{Id=Guid.NewGuid(),Color=Colors.Blue};doc.Add(b);Equal(b.Id,DocumentRenderer.HitTest(doc,new Point(98,118),0)?.Id);doc.Undo();Equal(a.Id,DocumentRenderer.HitTest(doc,new Point(98,118),0)?.Id);
        });
        foreach(var direction in new[]{new Vector(1,0),new Vector(-1,0),new Vector(0,1),new Vector(0,-1)})Test("arrow tip has no rounded shaft beyond its endpoint "+direction,()=>
        {
            Point end=new(120,120);var doc=new CaptureDocument(Solid(240,240,Colors.Transparent));var a=new Annotation{Kind=AnnotationKind.Arrow,Start=end-direction*80,End=end,StrokeWidth=12};doc.Add(a);Point outside=end+direction*3;var pixel=Pixel(DocumentRenderer.Render(doc),(int)outside.X,(int)outside.Y);True(pixel.A==0);True(DocumentRenderer.HitTest(doc,outside,0)==null);Equal(a.Id,DocumentRenderer.HitTest(doc,outside,8)?.Id);
        });
        Test("redaction remains opaque above improved badge ink",()=>
        {
            var doc=new CaptureDocument(Solid(128,128,Colors.Red));doc.Add(new Annotation{Kind=AnnotationKind.SolidRedaction,Start=new Point(25,25),End=new Point(100,100),Color=Colors.Black});doc.Add(new Annotation{Kind=AnnotationKind.Number,Start=new Point(64,64),Number=1000,Color=Colors.White});var bytes=Pixels(DocumentRenderer.Render(doc));for(int y=25;y<100;y++)for(int x=25;x<100;x++){int i=(y*128+x)*4;True(bytes[i]==0&&bytes[i+1]==0&&bytes[i+2]==0&&bytes[i+3]==255);}
        });
    }
}

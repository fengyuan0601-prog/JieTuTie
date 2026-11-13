using System;
using System.Windows;
using JieTuTie.Core;

namespace JieTuTie.Tests;
internal static partial class Program
{
    private static void RunPinRecoveryTests()
    {
        var work=new Rect(0,0,1920,1080);
        Test("pin recovery rejects a one-pixel right-edge sliver",()=>True(!Coordinates.HasUsableVisibleArea(new Rect(1919,200,400,300),work,96,96)));
        Test("pin recovery rejects a one-pixel bottom-edge sliver",()=>True(!Coordinates.HasUsableVisibleArea(new Rect(200,1079,400,300),work,96,96)));
        Test("pin recovery retains a usable body even when its top-left anchor is off the left edge",()=>True(Coordinates.HasUsableVisibleArea(new Rect(-300,200,400,300),work,96,96)));
        Test("pin recovery retains a usable body below an offscreen top-left anchor",()=>True(Coordinates.HasUsableVisibleArea(new Rect(200,-250,400,300),work,96,96)));
        Test("pin recovery retains a fully visible pin",()=>True(Coordinates.HasUsableVisibleArea(new Rect(200,200,400,300),work,96,96)));
        Test("pin recovery treats fully outside and edge-only contact as unusable",()=>{True(!Coordinates.HasUsableVisibleArea(new Rect(2200,200,400,300),work,96,96));True(!Coordinates.HasUsableVisibleArea(new Rect(-400,200,400,300),work,96,96));});
        Test("pin recovery handles negative work-area coordinates without treating a sliver as usable",()=>{var secondary=new Rect(-1920,0,1920,1080);True(!Coordinates.HasUsableVisibleArea(new Rect(-1,100,400,300),secondary,96,96));True(Coordinates.HasUsableVisibleArea(new Rect(-1800,100,400,300),secondary,96,96));});
        Test("pin recovery grip uses per-area DPI models rather than a fixed physical-pixel threshold",()=>{var pin=new Rect(1872,100,400,300);True(Coordinates.HasUsableVisibleArea(pin,work,96,96));True(Coordinates.HasUsableVisibleArea(pin,work,144,144));True(!Coordinates.HasUsableVisibleArea(pin,work,192,192));True(!Coordinates.HasUsableVisibleArea(new Rect(100,1032,400,300),work,96,192));});
        Test("pin recovery keeps a small window whole instead of accepting a clipped fragment",()=>{True(Coordinates.HasUsableVisibleArea(new Rect(1904,100,16,16),work,96,96));True(!Coordinates.HasUsableVisibleArea(new Rect(1912,100,16,16),work,96,96));});
        Test("pin recovery places into positive and negative work areas using the same inset",()=>{var pin=new Rect(3000,2000,400,300);Equal(new Point(24,24),Coordinates.RecoveryOrigin(pin,work,96,96));Equal(new Point(-1896,-1056),Coordinates.RecoveryOrigin(pin,new Rect(-1920,-1080,1920,1040),96,96));});
        Test("pin recovery clamps inset for nearly full-size and oversized windows",()=>{Equal(new Point(10,20),Coordinates.RecoveryOrigin(new Rect(3000,2000,1910,1060),work,96,96));Equal(new Point(0,0),Coordinates.RecoveryOrigin(new Rect(3000,2000,2200,1200),work,96,96));Equal(new Point(36,48),Coordinates.RecoveryOrigin(new Rect(3000,2000,400,300),work,144,192));});
        Test("pin recovery rejects invalid areas, DPI and insets before returning a position",()=>{var pin=new Rect(100,100,400,300);Throws<ArgumentException>(()=>Coordinates.HasUsableVisibleArea(Rect.Empty,work,96,96));Throws<ArgumentException>(()=>Coordinates.HasUsableVisibleArea(pin,new Rect(0,0,0,100),96,96));Throws<ArgumentException>(()=>Coordinates.HasUsableVisibleArea(pin,work,0,96));Throws<ArgumentException>(()=>Coordinates.RecoveryOrigin(pin,work,96,double.NaN));Throws<ArgumentException>(()=>Coordinates.RecoveryOrigin(pin,work,96,96,-1));Throws<ArgumentException>(()=>Coordinates.RecoveryOrigin(pin,new Rect(double.MaxValue,0,double.MaxValue,100),96,96));});
    }
}

using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Platform;

internal static partial class Program
{
    private static void TestOverlayGestureRecovery()
    {
        const BindingFlags hidden=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        var type=typeof(CaptureOverlay).GetNestedType("Session",BindingFlags.NonPublic)!;var windowType=typeof(CaptureOverlay).GetNestedType("OverlayWindow",BindingFlags.NonPublic)!;
        var session=Activator.CreateInstance(type,hidden,null,new object[]{true},null)!;
        Set(session,"Frame",new CaptureResult(Image(640,480),new Int32Rect(-100,-100,640,480)));var before=new Int32Rect(-80,-80,120,80);Set(session,"Selection",before);Set(session,"HasSelection",true);
        var monitor=new MonitorInfo(IntPtr.Zero,new Int32Rect(-100,-100,640,480),new Int32Rect(-100,-100,640,480),1,1,true);
        var window=(Window)Activator.CreateInstance(windowType,hidden,null,new[]{session,(object)monitor},null)!;
        void Lost()=>window.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.LostMouseCaptureEvent});
        try
        {
            Invoke(session,"Begin",new Point(-70,-70));Invoke(session,"Move",new Point(100,100));Lost();
            Check(!Field<bool>(session,"Dragging")&&Field<bool>(session,"HasSelection")&&Field<Int32Rect>(session,"Selection")==before,"Own overlay routed capture loss restores the previously accepted selection");
            Set(session,"HasSelection",false);Invoke(session,"Begin",new Point(-60,-60));Invoke(session,"Move",new Point(90,90));Lost();
            Check(!Field<bool>(session,"HasSelection")&&Field<Int32Rect>(session,"Selection")==before,"Interrupted initial selection does not accept a partial drag");
            Set(session,"HasSelection",true);Invoke(session,"SetTool","矩形");Invoke(session,"Begin",new Point(-70,-70));Invoke(session,"End",new Point(-30,-30));var doc=Field<CaptureDocument>(session,"Document");long revision=doc.Revision;Lost();
            Check(doc.Annotations.Count==1&&doc.Revision==revision,"Normal own overlay completion remains committed when capture is subsequently released");
            Invoke(session,"SetTool","选择");Invoke(session,"Begin",new Point(-70,-55));Invoke(session,"Move",new Point(-60,-45));Lost();
            Check(!Field<bool>(session,"Dragging")&&FieldOrNull(session,"Draft")==null&&ReferenceEquals(FieldOrNull(session,"Selected"),doc.Annotations[0])&&doc.Revision==revision,"Interrupted inline movement discards its draft and restores the original selected object");
            Check(new WindowInteropHelper(window).Handle==IntPtr.Zero&&!window.IsMouseCaptured&&Field<string>(session,"Message").Contains("取消"),"Overlay cancellation evidence uses no native window, actual capture or cursor reads");
            var small=(CaptureDocument)Activator.CreateInstance(typeof(CaptureDocument),hidden,null,new object[]{Image(120,80),"预算拒绝",192L,4096L},null)!;small.Add(new Annotation{Start=new Point(1,1),End=new Point(10,10)});Set(session,"Document",small);Invoke(session,"SetTool","矩形");Invoke(session,"Begin",new Point(-60,-60));Invoke(session,"End",new Point(-20,-20));
            Check(small.Annotations.Count==1&&small.Revision==1&&!Field<bool>(session,"Dragging")&&FieldOrNull(session,"Draft")==null&&Field<string>(session,"Message").Contains("容量预算"),"Inline capacity rejection clears the draft, preserves the document and reports failure without escaping its controller");
            Invoke(session,"SetTool","编号");Invoke(session,"Begin",new Point(-60,-60));Check(small.Revision==1&&Field<string>(session,"Message").Contains("容量预算"),"Inline one-click number capacity rejection remains recoverable");
            var editor=new EditorWindow(small);try{Invoke(FieldOrNull(editor,"surface")!,"AddNumber",new Point(30,30));Check(small.Revision==1&&Field<TextBlock>(editor,"status").Text.Contains("容量预算")&&new WindowInteropHelper(editor).Handle==IntPtr.Zero,"Editor one-click number capacity rejection reports failure and preserves its never-shown document");}finally{editor.Close();}
        }
        finally{Set(session,"Done",true);window.Close();}
    }
}

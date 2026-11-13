using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using JieTuTie;
using JieTuTie.Core;
using JieTuTie.Ocr;

internal static partial class Program
{
    private static void TestPinInputState()
    {
        var document=new CaptureDocument(Image(200,100),"自制按键回归");var pin=new PinWindow(document);int edits=0;CaptureDocument? edited=null;
        Set(pin,"OpenEditor",(Func<CaptureDocument,bool>)(doc=>{edits++;edited=doc;return true;}));
        var source=new SyntheticPresentationSource();KeyEventArgs Input(Key key,bool handled=false)=>new(Keyboard.PrimaryDevice,source,0,key){RoutedEvent=Keyboard.KeyDownEvent,Source=pin,Handled=handled};
        try
        {
            var ocr=new OcrResult(document.Revision,"自制文本",new[]{new OcrLine("自制文本",new Rect(4,4,160,24),.99)});Set(pin,"ocr",ocr);Set(pin,"selecting",true);Invoke(pin,"DrawLines");
            var selectionSpace=Input(Key.Space);pin.RaiseEvent(selectionSpace);
            Check(edits==0&&Field<bool>(pin,"selecting")&&ReferenceEquals(FieldOrNull(pin,"ocr"),ocr)&&!Field<bool>(pin,"closed")&&!selectionSpace.Handled,"Pin Space in OCR selection preserves the mode/result and never requests an editor");
            var selectionEscape=Input(Key.Escape);pin.RaiseEvent(selectionEscape);
            Check(!Field<bool>(pin,"selecting")&&FieldOrNull(pin,"ocr")==null&&Field<Canvas>(pin,"textOverlay").Children.Count==0&&!Field<bool>(pin,"closed")&&selectionEscape.Handled,"Pin Escape first exits OCR selection and consumes the event without closing the pin");
            var ordinarySpace=Input(Key.Space);pin.RaiseEvent(ordinarySpace);
            Check(edits==1&&ReferenceEquals(edited,document)&&ordinarySpace.Handled&&!Field<bool>(pin,"closed"),"Pin ordinary Space requests editing once through the safe callback and consumes the command");
            var handled=Input(Key.Space,true);Invoke(pin,"OnKey",pin,handled);
            Check(edits==1&&handled.Handled&&!Field<bool>(pin,"closed"),"Pin controller respects a Space event already handled by a child control");
            var ime=Input(Key.ImeProcessed);pin.RaiseEvent(ime);
            Check(edits==1&&!ime.Handled&&!Field<bool>(pin,"closed"),"Pin ignores a synthetic IME-processed key value; this is not a real IME acceptance test");
            Set(pin,"OpenEditor",(Func<CaptureDocument,bool>)(doc=>{edits++;return false;}));long revision=document.Revision;var refused=Input(Key.Space);pin.RaiseEvent(refused);
            Check(edits==2&&refused.Handled&&!Field<bool>(pin,"closed")&&ReferenceEquals(pin.Document,document)&&document.Revision==revision,"Pin editor admission refusal keeps the original pin and document intact");
            var close=Input(Key.Escape);pin.RaiseEvent(close);
            Check(Field<bool>(pin,"closed")&&close.Handled&&new WindowInteropHelper(pin).Handle==IntPtr.Zero,"Pin Escape outside selection closes only its never-shown window and consumes the command");
            var late=Input(Key.Space);Invoke(pin,"OnKey",pin,late);
            Check(edits==2&&!late.Handled&&Field<bool>(pin,"closed")&&new WindowInteropHelper(pin).Handle==IntPtr.Zero,"Closed pin ignores a late edit-key callback without reopening any window");
        }
        finally{pin.Close();}
    }
}

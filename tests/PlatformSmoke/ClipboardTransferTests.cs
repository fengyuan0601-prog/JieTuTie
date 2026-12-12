using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using JieTuTie.Platform;

internal static partial class Program
{
    private static void TestClipboardTransfer(Action<bool, string> check)
    {
        var items = new[] { (0xC001u, new byte[] { 1 }), (8u, new byte[] { 2 }) };
        var handles = new[] { new IntPtr(1), new IntPtr(2) };
        var outcome = ClipboardService.TransferFormats(items, handles, (_, handle) =>
            handle == new IntPtr(2) ? IntPtr.Zero : handle);

        Console.WriteLine($"Synthetic DIB write refused after PNG: outcome {outcome}; retained handles {string.Join(",", handles)}");
        check(outcome == ClipboardService.WriteOutcome.Partial && handles.SequenceEqual(new[] { IntPtr.Zero, new IntPtr(2) }),
            "second-format failure reports partial success and retains only the unowned handle");

        handles = new[] { new IntPtr(1), new IntPtr(2) };
        outcome = ClipboardService.TransferFormats(items, handles, (_, handle) =>
            handle == new IntPtr(1) ? IntPtr.Zero : handle);
        check(outcome == ClipboardService.WriteOutcome.Partial && handles.SequenceEqual(new[] { new IntPtr(1), IntPtr.Zero }),
            "PNG failure still attempts the DIB fallback and keeps its transferred handle");

        handles = new[] { new IntPtr(1), new IntPtr(2) };
        outcome = ClipboardService.TransferFormats(items, handles, (_, _) => IntPtr.Zero);
        check(outcome == ClipboardService.WriteOutcome.Failed && handles.All(handle => handle != IntPtr.Zero),
            "failure of both formats keeps both allocations available for cleanup");

        handles = new[] { new IntPtr(1), new IntPtr(2) };
        outcome = ClipboardService.TransferFormats(items, handles, (_, handle) => handle);
        check(outcome == ClipboardService.WriteOutcome.Written && handles.All(handle => handle == IntPtr.Zero),
            "writing both formats transfers ownership of both allocations");

        int calls = 0, waits = 0;
        bool partialReported = false;
        try
        {
            ClipboardService.RetryWriteAsync(() => true, () =>
            {
                calls++;
                return ClipboardService.WriteOutcome.Partial;
            }, _ => { waits++; return Task.CompletedTask; }).GetAwaiter().GetResult();
        }
        catch (InvalidOperationException error) when (error.Message.Contains("部分图片格式"))
        {
            partialReported = true;
        }
        check(partialReported && calls == 1 && waits == 0,
            "partial writes surface as such without retrying a destructive clipboard operation");
        check(typeof(ClipboardService).GetField("owner", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null) == null,
            "format-transfer tests never create a native clipboard owner");
    }
}

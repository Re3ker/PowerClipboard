using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace PowerClipboard;

internal sealed class ClipboardListener : IDisposable
{
    private readonly Dispatcher ui;
    private readonly Func<Settings> options;
    private readonly Action<ClipEntry> receive;
    private readonly Dispatcher worker;
    private volatile bool disposed;
    private long notification;
    private bool captureQueued;
    private bool capturing;

    [DllImport("ole32.dll")]
    private static extern int OleInitialize(nint reserved);

    [DllImport("ole32.dll")]
    private static extern void OleUninitialize();

    internal ClipboardListener(Dispatcher ui, Func<Settings> options, Action<ClipEntry> receive)
    {
        this.ui = ui;
        this.options = options;
        this.receive = receive;
        var ready = new TaskCompletionSource<Dispatcher>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => Listen(ready)) { IsBackground = true, Name = "PowerClipboard clipboard reader" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        worker = ready.Task.GetAwaiter().GetResult();
    }

    private void Listen(TaskCompletionSource<Dispatcher> ready)
    {
        try
        {
            Marshal.ThrowExceptionForHR(OleInitialize(0));
            try
            {
                using var source = new HwndSource(new HwndSourceParameters("PowerClipboard Clipboard")
                {
                    ParentWindow = new nint(-3)
                });
                source.AddHook(OnMessage);
                var handle = source.Handle;
                if (!WindowsNative.AddClipboardFormatListener(handle))
                    throw new Win32Exception(Marshal.GetLastPInvokeError());
                ready.SetResult(source.Dispatcher);
                try { Dispatcher.Run(); }
                finally { WindowsNative.RemoveClipboardFormatListener(handle); }
            }
            finally { OleUninitialize(); }
        }
        catch (Exception error) when (!ready.Task.IsCompleted)
        {
            ready.SetException(error);
        }
    }

    private nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (!disposed && message == WindowsNative.ClipboardUpdate)
        {
            notification++;
            Trace.WriteLine($"Clipboard {notification}: notified at {Stopwatch.GetTimestamp()}");
            if (!capturing && !captureQueued)
                Capture(attempt: 0);
        }
        return 0;
    }

    private void QueueCapture(int attempt)
    {
        if (disposed || captureQueued || capturing)
            return;
        captureQueued = true;
        var request = notification;
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Normal,
            () => Capture(request == notification ? attempt : 0));
    }

    private void Capture(int attempt)
    {
        captureQueued = false;
        if (disposed)
            return;
        var request = notification;
        var sequence = WindowsNative.GetClipboardSequenceNumber();
        capturing = true;
        try
        {
            var entry = ClipboardFormats.Capture(options());
            Trace.WriteLine($"Clipboard {request}: {(entry is null ? "skipped" : "read")} at {Stopwatch.GetTimestamp()}");
            if (entry is not null)
                ui.BeginInvoke(DispatcherPriority.Background, () =>
                {
                    if (disposed)
                        return;
                    receive(entry);
                    Trace.WriteLine($"Clipboard {request}: history processed at {Stopwatch.GetTimestamp()}");
                });
        }
        catch (Exception error) when (error is ExternalException or ArgumentException or InvalidOperationException
            or OutOfMemoryException)
        {
            Trace.WriteLine($"Clipboard {request}: read failed ({error.HResult:X8}) at {Stopwatch.GetTimestamp()}");
            if (attempt < 4)
                _ = Retry(request, sequence, attempt + 1);
        }
        finally
        {
            capturing = false;
            if (notification != request)
                QueueCapture(attempt: 0);
        }
    }

    private async Task Retry(long request, uint sequence, int attempt)
    {
        await Task.Delay(20 << (attempt - 1));
        if (!disposed && request == notification)
            QueueCapture(sequence == WindowsNative.GetClipboardSequenceNumber() ? attempt : 0);
    }

    public void Dispose()
    {
        disposed = true;
        worker.BeginInvokeShutdown(DispatcherPriority.Send);
    }
}

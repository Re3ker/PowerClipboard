using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace PowerClipboard;

internal sealed class ClipboardListener : IDisposable
{
    private readonly HwndSource source;
    private readonly Func<Settings> options;
    private readonly Action<ClipEntry> receive;
    private readonly Dispatcher worker;
    private bool disposed;
    private int captureQueued;

    [DllImport("ole32.dll")]
    private static extern int OleInitialize(nint reserved);

    [DllImport("ole32.dll")]
    private static extern void OleUninitialize();

    internal ClipboardListener(HwndSource source, Func<Settings> options, Action<ClipEntry> receive)
    {
        this.source = source;
        this.options = options;
        this.receive = receive;
        var ready = new TaskCompletionSource<Dispatcher>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            int result = OleInitialize(0);
            if (result < 0)
            {
                ready.SetException(Marshal.GetExceptionForHR(result)!);
                return;
            }
            ready.SetResult(Dispatcher.CurrentDispatcher);
            try { Dispatcher.Run(); }
            finally { OleUninitialize(); }
        }) { IsBackground = true, Name = "PowerClipboard clipboard reader" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        worker = ready.Task.GetAwaiter().GetResult();

        source.AddHook(OnMessage);
        if (!WindowsNative.AddClipboardFormatListener(source.Handle))
        {
            int error = Marshal.GetLastPInvokeError();
            Dispose();
            throw new System.ComponentModel.Win32Exception(error);
        }
    }

    private nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        // A delayed clipboard source may signal an update before advancing the sequence number.
        if (message == WindowsNative.ClipboardUpdate && Interlocked.Exchange(ref captureQueued, 1) == 0)
            worker.BeginInvoke(DispatcherPriority.Normal, Capture);
        return 0;
    }

    private void Capture()
    {
        Interlocked.Exchange(ref captureQueued, 0);
        var settings = options();
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (ClipboardFormats.Capture(settings) is { } entry)
                    source.Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
                    {
                        if (!disposed) receive(entry);
                    });
                return;
            }
            catch (Exception error) when (error is ExternalException or ArgumentException or InvalidOperationException)
            {
                Thread.Sleep(20);
            }
        }
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        WindowsNative.RemoveClipboardFormatListener(source.Handle);
        source.RemoveHook(OnMessage);
        worker.BeginInvokeShutdown(DispatcherPriority.Send);
    }
}

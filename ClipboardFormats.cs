using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;
using System.Security.Cryptography;
using System.Windows.Media;
using ComDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace PowerClipboard;

internal enum ClipKind { Text, Image, RichText, Files, Other }

internal sealed record ClipFormat(ushort Id, string? Name, int Index, ClipKind Kind, byte[] Data)
{
    internal ushort NativeId => Name is null ? Id : ClipboardFormats.Register(Name);
}

internal sealed record ClipEntry(DateTimeOffset Time, string Text, ClipKind Kind, ClipFormat[] Formats, int FileCount)
{
    public string Title => Kind switch
    {
        ClipKind.Image => Localizer.Get("Image"),
        ClipKind.Files => FileCount == 1 ? Localizer.Get("File") : Localizer.Format("FileCount", FileCount),
        ClipKind.RichText => Localizer.Get("RichText"),
        ClipKind.Text => Localizer.Get("Text"),
        _ => Formats[0].Name ?? Localizer.Get("ClipboardContent")
    };
    internal long Size => Formats.Sum(format => (long)format.Data.Length);
    internal string Fingerprint()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(Text));
        foreach (var format in Formats.Where(item => item.Kind != ClipKind.Text)
                     .OrderBy(item => item.Name ?? item.Id.ToString(), StringComparer.OrdinalIgnoreCase)
                     .ThenBy(item => item.Index))
        {
            hash.AppendData(Encoding.UTF8.GetBytes(format.Name ?? format.Id.ToString()));
            hash.AppendData(BitConverter.GetBytes(format.Index));
            hash.AppendData(SHA256.HashData(format.Data));
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }
}

internal static partial class ClipboardFormats
{
    private const ushort UnicodeText = 13;
    internal const ushort Bitmap = 2;
    private const ushort Dib = 8;
    private const ushort DibV5 = 17;
    private const ushort DropFiles = 15;
    private const string PowerClipboardMarker = "PowerClipboard.Replay";
    private const string ExcludeFromMonitoring = "ExcludeClipboardContentFromMonitorProcessing";
    private const string IncludeInHistory = "CanIncludeInClipboardHistory";
    private const int ClipboardBusy = unchecked((int)0x800401D0);
    private const int OleOutOfMemory = unchecked((int)0x8007000E);
    private static readonly byte[] ReplayId = Guid.NewGuid().ToByteArray();
    internal const int EntryByteLimit = 32 * 1024 * 1024;
    private const int MaxBitmapPixels = 16_777_216;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterClipboardFormat(string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClipboardFormatName(uint format, StringBuilder name, int maxCount);
    [DllImport("user32.dll")]
    private static extern bool OpenClipboard(nint owner);
    [DllImport("user32.dll")]
    private static extern bool CloseClipboard();
    [DllImport("user32.dll")]
    private static extern bool IsClipboardFormatAvailable(uint format);
    [DllImport("user32.dll")]
    private static extern nint GetClipboardData(uint format);
    [DllImport("user32.dll")]
    private static extern int CountClipboardFormats();
    [DllImport("ole32.dll")]
    private static extern int OleGetClipboard(out ComDataObject? value);
    [DllImport("ole32.dll")]
    private static extern int OleSetClipboard([MarshalAs(UnmanagedType.Interface)] ComDataObject? value);
    [DllImport("ole32.dll")]
    private static extern int OleIsCurrentClipboard([MarshalAs(UnmanagedType.Interface)] ComDataObject value);
    [DllImport("ole32.dll")]
    internal static extern int OleFlushClipboard();
    [DllImport("ole32.dll")]
    private static extern void ReleaseStgMedium(ref STGMEDIUM medium);
    [DllImport("kernel32.dll")]
    internal static extern nint GlobalAlloc(uint flags, nuint bytes);
    [DllImport("kernel32.dll")]
    internal static extern nint GlobalLock(nint memory);
    [DllImport("kernel32.dll")]
    internal static extern bool GlobalUnlock(nint memory);
    [DllImport("kernel32.dll")]
    internal static extern nuint GlobalSize(nint memory);
    [DllImport("kernel32.dll")]
    internal static extern nint GlobalFree(nint memory);
    [DllImport("gdi32.dll")]
    private static extern nint CreateDIBSection(nint dc, ref BitmapInfo header, uint colorUse, out nint bits, nint section, uint offset);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint handle);
    internal static ushort Register(string name) => (ushort)RegisterClipboardFormat(name);

    private static ComDataObject? currentReplay;
    private static TemporaryPaste? currentTemporaryPaste;

    internal static void Replay(ClipEntry entry, ClipFormat[]? imageFile = null)
    {
        var data = CreateReplay(entry, imageFile, temporary: false);
        Marshal.ThrowExceptionForHR(OleSetClipboard(data));
        currentReplay = data;
    }

    private static ClipboardDataObject CreateReplay(ClipEntry entry, ClipFormat[]? imageFile, bool temporary)
    {
        var formats = entry.Formats.AsEnumerable();
        if (imageFile is not null)
            formats = formats.Concat(imageFile);
        if (imageFile is not null || entry.Formats.Any(format => format.Kind == ClipKind.Files))
            formats = formats.Append(new ClipFormat(0, "Preferred DropEffect", -1, ClipKind.Files, [1, 0, 0, 0]));
        if (temporary)
            formats = formats.Append(new ClipFormat(0, ExcludeFromMonitoring, -1, ClipKind.Other, [1, 0, 0, 0]));
        return new ClipboardDataObject(formats.Append(ReplayMarker()), entry, trackReads: temporary);
    }

    private static ClipFormat ReplayMarker() => new(0, PowerClipboardMarker, -1, ClipKind.Other, ReplayId);
    internal static bool IsPastePayload(string? name) => name is not (PowerClipboardMarker or ExcludeFromMonitoring);

    internal static void FlushReplay()
    {
        currentTemporaryPaste?.Restore();
        if (currentReplay is not null && OleIsCurrentClipboard(currentReplay) == 0)
            OleFlushClipboard();
        currentReplay = null;
    }

    internal static bool IsReplayCurrent() =>
        currentReplay is not null && OleIsCurrentClipboard(currentReplay) == 0;

    internal static TemporaryPaste BeginTemporaryPaste(ClipEntry entry, ClipFormat[]? imageFile)
    {
        if (currentTemporaryPaste?.Restore() == false)
            throw new COMException(null, ClipboardBusy);
        var sequence = WindowsNative.GetClipboardSequenceNumber();
        var original = Snapshot();
        var data = CreateReplay(entry, imageFile, temporary: true);
        if (WindowsNative.GetClipboardSequenceNumber() != sequence)
            throw new COMException(null, ClipboardBusy);

        Marshal.ThrowExceptionForHR(OleSetClipboard(data));
        return currentTemporaryPaste = new TemporaryPaste(data, original);
    }

    internal sealed class TemporaryPaste(ClipboardDataObject temporary, ClipboardDataObject? original)
    {
        internal async Task WaitForPaste()
        {
            long start = Environment.TickCount64;
            while (OleIsCurrentClipboard(temporary) == 0)
            {
                var now = Environment.TickCount64;
                var lastRead = temporary.LastRead;
                if (now - start >= 1500 ||
                    (lastRead != 0 && now - start >= 250 && now - lastRead >= 180))
                    return;
                await Task.Delay(30);
            }
        }

        internal bool Restore()
        {
            // A newer copy belongs to the user. Only replace our own temporary clipboard contents.
            int current = OleIsCurrentClipboard(temporary);
            if (current < 0 || current == 0 && OleSetClipboard(original) < 0)
                return false;
            if (current == 0)
            {
                currentReplay = original;
                // Materialize ordinary clipboard formats for native readers and apps that paste after we exit.
                if (original?.CanFlush == true && OleIsCurrentClipboard(original) == 0 && OleFlushClipboard() == 0)
                    currentReplay = null;
            }
            if (ReferenceEquals(currentTemporaryPaste, this))
                currentTemporaryPaste = null;
            return true;
        }
    }

    internal static ClipEntry? Capture(Settings settings)
    {
        try { return CaptureOle(settings); }
        catch (OutOfMemoryException error) when (error.HResult == OleOutOfMemory)
        {
            // A clipboard provider can return E_OUTOFMEMORY while enumerating OLE formats.
            System.Diagnostics.Trace.WriteLine("Clipboard OLE read returned E_OUTOFMEMORY; trying Unicode text.");
            return settings.Text ? CaptureNativeText() : null;
        }
    }

    private static ClipEntry? CaptureOle(Settings settings)
    {
        Marshal.ThrowExceptionForHR(OleGetClipboard(out var clipboard));
        if (clipboard is null)
            return null;

        try
        {
            if (ReadNamed(clipboard, PowerClipboardMarker, 32) is { } marker && marker.AsSpan().SequenceEqual(ReplayId))
                return null;
            if (Present(clipboard, ExcludeFromMonitoring) ||
                ReadNamed(clipboard, IncludeInHistory, 16) is { Length: >= 4 } consent &&
                BinaryPrimitives.ReadUInt32LittleEndian(consent) == 0)
                return null;

            var formats = ReadFormats(clipboard, settings, out var fileNames);
            return CreateEntry(DateTimeOffset.Now, formats.ToArray(), fileNames);
        }
        finally
        {
            if (Marshal.IsComObject(clipboard))
                Marshal.ReleaseComObject(clipboard);
        }
    }

    private static ClipEntry? CaptureNativeText()
    {
        var exclude = Register(ExcludeFromMonitoring);
        var include = Register(IncludeInHistory);
        var replay = Register(PowerClipboardMarker);
        if (exclude == 0 || include == 0 || replay == 0)
            return null;
        if (!OpenClipboard(0))
            throw new COMException("The clipboard is busy.", ClipboardBusy);

        byte[]? bytes;
        try
        {
            if (IsClipboardFormatAvailable(exclude) || !IsClipboardFormatAvailable(UnicodeText))
                return null;
            if (IsClipboardFormatAvailable(replay))
            {
                var marker = CopyGlobal(GetClipboardData(replay), 32);
                if (marker is null || marker.AsSpan().SequenceEqual(ReplayId))
                    return null;
            }
            if (IsClipboardFormatAvailable(include))
            {
                var consent = CopyGlobal(GetClipboardData(include), 16);
                if (consent is not { Length: >= 4 } || BinaryPrimitives.ReadUInt32LittleEndian(consent) == 0)
                    return null;
            }
            nint text = GetClipboardData(UnicodeText);
            if (text == 0)
                throw new COMException("Clipboard text is temporarily unavailable.", ClipboardBusy);
            bytes = CopyGlobal(text, EntryByteLimit);
        }
        finally { CloseClipboard(); }

        return bytes is null ? null : CreateEntry(DateTimeOffset.Now,
            [new ClipFormat(UnicodeText, null, -1, ClipKind.Text, TrimUnicodeText(bytes))]);
    }

    private static bool Present(ComDataObject clipboard, string name)
    {
        var request = Request(Register(name), -1, TYMED.TYMED_HGLOBAL);
        int query = clipboard.QueryGetData(ref request);
        if (IsTemporaryClipboardError(query))
            Marshal.ThrowExceptionForHR(query);
        return query == 0;
    }

    private static byte[]? ReadNamed(ComDataObject clipboard, string name, int limit) =>
        Read(clipboard, Request(Register(name), -1, TYMED.TYMED_HGLOBAL), limit);

    private static List<FORMATETC> AvailableFormats(ComDataObject clipboard, bool snapshot = false)
    {
        var available = new List<FORMATETC>();
        var enumerator = clipboard.EnumFormatEtc(DATADIR.DATADIR_GET);
        try
        {
            var buffer = new FORMATETC[1];
            var fetched = new int[1];
            for (int count = 0; count < 512 && enumerator.Next(1, buffer, fetched) == 0; count++)
            {
                if (buffer[0].ptd != 0)
                {
                    Marshal.FreeCoTaskMem(buffer[0].ptd);
                    if (snapshot)
                        throw new InvalidDataException();
                    continue;
                }
                if (buffer[0].dwAspect == DVASPECT.DVASPECT_CONTENT)
                    available.Add(buffer[0]);
                else if (snapshot)
                    throw new InvalidDataException();
            }
            if (snapshot && enumerator.Next(1, buffer, fetched) == 0)
            {
                if (buffer[0].ptd != 0)
                    Marshal.FreeCoTaskMem(buffer[0].ptd);
                throw new InvalidDataException();
            }
        }
        finally
        {
            if (Marshal.IsComObject(enumerator))
                Marshal.ReleaseComObject(enumerator);
        }
        return available;
    }

    private static ClipboardDataObject? Snapshot()
    {
        Marshal.ThrowExceptionForHR(OleGetClipboard(out var clipboard));
        try
        {
            var snapshot = clipboard is null ? null : ReadSnapshot(clipboard);
            return snapshot is null && CountClipboardFormats() != 0 ? throw new InvalidDataException() : snapshot;
        }
        finally
        {
            if (clipboard is not null && Marshal.IsComObject(clipboard))
                Marshal.ReleaseComObject(clipboard);
        }
    }

    private static ClipboardDataObject? ReadSnapshot(ComDataObject clipboard)
    {
        var available = AvailableFormats(clipboard, snapshot: true);
        var formats = new List<ClipFormat>();
        var restoredMedia = new Dictionary<(ushort Id, int Index), TYMED>();
        int remaining = EntryByteLimit;
        bool bitmap = false;
        foreach (var descriptor in available.OrderBy(format =>
                     IsNamed(FormatName((ushort)format.cfFormat), "FileContents")))
        {
            ushort id = (ushort)descriptor.cfFormat;
            string? name = FormatName(id);
            if (IsNamed(name, PowerClipboardMarker, "Ole Private Data", "DataObject"))
                continue;
            if (id == Bitmap)
            {
                bitmap = true;
                continue;
            }
            if (IsNamed(name, "FileContents") && descriptor.lindex < 0)
            {
                int count = formats.Where(format => IsFileGroup(format.Name))
                    .Select(format => ReadFileGroup(format).Count).DefaultIfEmpty(0).Max();
                if (count == 0)
                    throw new InvalidDataException();
                for (int index = 0; index < count; index++)
                    ReadFormat(id, name, index);
            }
            else
                ReadFormat(id, name, descriptor.lindex);
        }
        if (bitmap && !formats.Any(format => format.Id is Dib or DibV5))
            ReadFormat(Dib, null, -1);

        var entry = bitmap ? new ClipEntry(DateTimeOffset.Now, "", ClipKind.Image, formats.ToArray(), 0) : null;
        if (bitmap)
        {
            nint handle = CreateBitmap(entry!);
            if (handle == 0)
                throw new InvalidDataException();
            DeleteObject(handle);
        }
        return formats.Count == 0 ? null :
            new ClipboardDataObject(formats.Append(ReplayMarker()), entry, restoredMedia: restoredMedia);

        void ReadFormat(ushort id, string? name, int index)
        {
            if (formats.Any(format => format.Id == id && format.Index == index))
                return;
            if (id is 3 or 9 or 14 or 0x80 or 0x81 or 0x82 or 0x83 or 0x8E || id >= 0x0200 && name is null)
                throw new InvalidDataException();
            var medium = TYMED.TYMED_HGLOBAL;
            var bytes = Read(clipboard, Request(id, index, medium), remaining);
            if (bytes is null)
            {
                medium = TYMED.TYMED_ISTREAM;
                bytes = Read(clipboard, Request(id, index, medium), remaining) ?? throw new InvalidDataException();
            }
            formats.Add(new ClipFormat(id, name, index, Classify(id, name), bytes));
            restoredMedia.Add((id, index), medium);
            remaining -= bytes.Length;
        }
    }

    private static List<ClipFormat> ReadFormats(ComDataObject clipboard, Settings settings, out List<string> fileNames)
    {
        var available = AvailableFormats(clipboard);
        if (settings.Text && !available.Any(format => (ushort)format.cfFormat == UnicodeText))
            available.Add(Request(UnicodeText, -1, TYMED.TYMED_HGLOBAL));
        if (settings.Images && available.Any(format => (ushort)format.cfFormat == Bitmap) &&
            !available.Any(format => (ushort)format.cfFormat is Dib or DibV5))
            available.Add(Request(Dib, -1, TYMED.TYMED_HGLOBAL));

        var captured = new List<ClipFormat>();
        fileNames = [];
        int remaining = EntryByteLimit;
        int virtualFiles = 0;
        foreach (var descriptor in available.OrderBy(format => FormatName((ushort)format.cfFormat)
                     ?.Equals("FileContents", StringComparison.OrdinalIgnoreCase) == true))
        {
            var id = (ushort)descriptor.cfFormat;
            var name = FormatName(id);
            var kind = Classify(id, name);
            if (!settings.Includes(kind) || Ignore(id, name))
                continue;

            if (name?.Equals("FileContents", StringComparison.OrdinalIgnoreCase) == true)
            {
                if (descriptor.lindex < 0)
                {
                    for (int index = 0; index < virtualFiles; index++)
                        CaptureFormat(id, name, index, kind);
                }
                else
                    CaptureFormat(id, name, descriptor.lindex, kind);
            }
            else
                CaptureFormat(id, name, descriptor.lindex, kind);
        }

        foreach (var format in captured.Where(item => item.Id == DropFiles))
            fileNames.AddRange(ReadFilePaths(format.Data));
        if (!captured.Any(format => format.Id is 1 or 7 or UnicodeText))
            captured.RemoveAll(format => format.Id == 16);
        bool hasCompleteVirtualFiles = virtualFiles > 0 &&
            captured.Where(format => string.Equals(format.Name, "FileContents", StringComparison.OrdinalIgnoreCase))
                .Select(format => format.Index).Order().SequenceEqual(Enumerable.Range(0, virtualFiles));
        if (!hasCompleteVirtualFiles)
            captured.RemoveAll(format => IsFileGroup(format.Name) ||
                string.Equals(format.Name, "FileContents", StringComparison.OrdinalIgnoreCase));
        fileNames.AddRange(captured.Where(item => IsFileGroup(item.Name)).SelectMany(ReadFileGroup));
        return captured;

        void CaptureFormat(ushort id, string? name, int index, ClipKind kind)
        {
            if (remaining <= 0 || captured.Any(item => item.Id == id && item.Index == index))
                return;

            var firstMedium = index >= 0 ? TYMED.TYMED_ISTREAM : TYMED.TYMED_HGLOBAL;
            var secondMedium = index >= 0 ? TYMED.TYMED_HGLOBAL : TYMED.TYMED_ISTREAM;
            var bytes = Read(clipboard, Request(id, index, firstMedium), remaining) ??
                Read(clipboard, Request(id, index, secondMedium), remaining);
            if (bytes is null)
                return;

            if (id == UnicodeText)
                bytes = TrimUnicodeText(bytes);
            var format = new ClipFormat(id, name, index, kind, bytes);
            captured.Add(format);
            remaining -= bytes.Length;
            if (IsFileGroup(name))
                virtualFiles = Math.Max(virtualFiles, ReadFileGroup(format).Count);
        }
    }

    private static byte[] TrimUnicodeText(byte[] bytes)
    {
        int end = 0;
        while (end + 1 < bytes.Length && (bytes[end] != 0 || bytes[end + 1] != 0))
            end += 2;
        int length = Math.Min(end + 2, bytes.Length);
        return length == bytes.Length ? bytes : bytes[..length];
    }

    internal static ClipEntry? CreateEntry(DateTimeOffset time, ClipFormat[] formats, IReadOnlyList<string>? paths = null)
    {
        if (formats.Length == 0)
            return null;

        paths ??= formats.Where(item => item.Id == DropFiles).SelectMany(item => ReadFilePaths(item.Data))
            .Concat(formats.Where(item => IsFileGroup(item.Name)).SelectMany(ReadFileGroup)).ToArray();
        var plain = formats.FirstOrDefault(item => item.Id == UnicodeText);
        var text = plain is null ? "" : Decode(plain.Data, Encoding.Unicode);
        var html = formats.FirstOrDefault(item => string.Equals(item.Name, "HTML Format", StringComparison.OrdinalIgnoreCase));
        var rich = formats.FirstOrDefault(item => item.Kind == ClipKind.RichText);
        if (string.IsNullOrWhiteSpace(text) && html is not null)
            text = HtmlToText(Decode(html.Data, Encoding.UTF8));
        if (string.IsNullOrWhiteSpace(text) && rich is not null && rich.Name?.StartsWith("Rich Text Format", StringComparison.OrdinalIgnoreCase) == true)
            text = RtfToText(rich.Data);
        if (string.IsNullOrWhiteSpace(text))
        {
            var ansi = formats.FirstOrDefault(item => item.Id is 1 or 7);
            if (ansi is not null)
                text = Decode(ansi.Data, Encoding.Latin1);
        }

        var kind = paths.Count > 0 ? ClipKind.Files :
            formats.Any(item => item.Kind == ClipKind.Image) ? ClipKind.Image :
            rich is not null ? ClipKind.RichText :
            formats.Any(item => item.Kind == ClipKind.Text) ? ClipKind.Text : ClipKind.Other;
        if (kind == ClipKind.Files)
        {
            var names = paths.Select(path => Path.GetFileName(path.TrimEnd('\\', '/'))).ToArray();
            text = string.Join("\n", new[] { text, string.Join("\n", names) }.Where(part => part.Length > 0));
        }

        return new ClipEntry(time, text, kind, formats, paths.Count);
    }

    internal static BitmapSource? Thumbnail(ClipEntry entry) => DecodeImage(entry, 360);

    internal static ClipFormat[]? ImageFile(ClipEntry entry)
    {
        var original = entry.Formats.Where(format => format.Kind == ClipKind.Image)
            .Select(format => (format.Data, Extension: ImageExtension(format.Data)))
            .FirstOrDefault(format => format.Extension is not null);
        var bytes = original.Data ?? EncodePng(entry);
        if (bytes is null)
            return null;

        var name = "Bild-" + entry.Time.ToLocalTime().ToString("yyyy-MM-dd_HH-mm-ss-fff", CultureInfo.InvariantCulture) +
            (original.Extension ?? ".png");
        const int groupHeader = 4;
        const int descriptorSize = 592;
        var group = new byte[groupHeader + descriptorSize];
        BinaryPrimitives.WriteUInt32LittleEndian(group, 1);
        var descriptor = group.AsSpan(groupHeader);
        const uint fileSizeAndUnicode = 0x80000040;
        BinaryPrimitives.WriteUInt32LittleEndian(descriptor, fileSizeAndUnicode);
        BinaryPrimitives.WriteUInt32LittleEndian(descriptor[68..], (uint)bytes.Length);
        Encoding.Unicode.GetBytes(name, descriptor[72..]);
        return
        [
            new ClipFormat(0, "FileGroupDescriptorW", -1, ClipKind.Files, group),
            new ClipFormat(0, "FileContents", 0, ClipKind.Files, bytes)
        ];
    }

    private static byte[]? EncodePng(ClipEntry entry)
    {
        try
        {
            var source = DecodeImage(entry, 0);
            if (source is null || (long)source.PixelWidth * source.PixelHeight > MaxBitmapPixels)
                return null;
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(source));
            using var stream = new MemoryStream();
            encoder.Save(stream);
            return stream.ToArray();
        }
        catch (Exception error) when (error is IOException or ArgumentException or InvalidOperationException
            or NotSupportedException or COMException)
        {
            return null;
        }
    }

    private static string? ImageExtension(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith<byte>([0x89, 0x50, 0x4E, 0x47, 13, 10, 26, 10])) return ".png";
        if (bytes.StartsWith<byte>([0xFF, 0xD8, 0xFF])) return ".jpg";
        if (bytes.StartsWith("GIF87a"u8) || bytes.StartsWith("GIF89a"u8)) return ".gif";
        if (bytes.StartsWith("II*\0"u8) || bytes.StartsWith("MM\0*"u8)) return ".tif";
        if (bytes.StartsWith("BM"u8)) return ".bmp";
        if (bytes.StartsWith<byte>([0, 0, 1, 0])) return ".ico";
        if (bytes.Length >= 12 && bytes.StartsWith("RIFF"u8) && bytes[8..].StartsWith("WEBP"u8)) return ".webp";
        if (bytes.Length >= 12 && bytes[4..].StartsWith("ftyp"u8))
        {
            var brand = bytes.Slice(8, 4);
            if (brand.SequenceEqual("avif"u8) || brand.SequenceEqual("avis"u8)) return ".avif";
            if (brand.SequenceEqual("heic"u8) || brand.SequenceEqual("heix"u8) ||
                brand.SequenceEqual("hevc"u8) || brand.SequenceEqual("hevx"u8)) return ".heic";
            if (brand.SequenceEqual("mif1"u8) || brand.SequenceEqual("msf1"u8)) return ".heif";
        }
        return null;
    }

    internal static nint CreateBitmap(ClipEntry entry)
    {
        var source = DecodeImage(entry, 0);
        if (source is null || (long)source.PixelWidth * source.PixelHeight > MaxBitmapPixels)
            return 0;

        var bitmap = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var header = new BitmapInfo
        {
            HeaderSize = 40,
            Width = bitmap.PixelWidth,
            Height = -bitmap.PixelHeight,
            Planes = 1,
            BitsPerPixel = 32
        };
        var handle = CreateDIBSection(0, ref header, 0, out var bits, 0, 0);
        if (handle == 0)
            return 0;

        try
        {
            int stride = bitmap.PixelWidth * 4;
            bitmap.CopyPixels(System.Windows.Int32Rect.Empty, bits, stride * bitmap.PixelHeight, stride);
            return handle;
        }
        catch
        {
            DeleteObject(handle);
            throw;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        internal uint HeaderSize;
        internal int Width;
        internal int Height;
        internal ushort Planes;
        internal ushort BitsPerPixel;
        internal uint Compression;
        internal uint ImageSize;
        internal int HorizontalResolution;
        internal int VerticalResolution;
        internal uint ColorCount;
        internal uint ImportantColors;
        internal uint FirstColor;
    }

    private static BitmapSource? DecodeImage(ClipEntry entry, int width)
    {
        foreach (var representation in entry.Formats.Where(format => format.Kind == ClipKind.Image))
        {
            try
            {
                using var stream = new MemoryStream(representation.Id is Dib or DibV5
                    ? WithBitmapHeader(representation.Data) : representation.Data);
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                if (width > 0)
                    bitmap.DecodePixelWidth = width;
                bitmap.StreamSource = stream;
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
            catch (Exception error) when (error is FileFormatException or ArgumentException or NotSupportedException or IOException or OverflowException)
            {
            }
        }
        return null;
    }

    private static byte[] WithBitmapHeader(byte[] dib)
    {
        if (dib.Length < 40)
            throw new FileFormatException();
        int header = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(dib));
        int bits = BinaryPrimitives.ReadUInt16LittleEndian(dib.AsSpan(14));
        uint compression = BinaryPrimitives.ReadUInt32LittleEndian(dib.AsSpan(16));
        uint colors = BinaryPrimitives.ReadUInt32LittleEndian(dib.AsSpan(32));
        int masks = header == 40 && compression is 3 or 6 ? compression == 3 ? 12 : 16 : 0;
        int palette = checked((int)(colors != 0 ? colors : bits is >= 1 and <= 8 ? 1u << bits : 0u) * 4);
        var result = new byte[dib.Length + 14];
        result[0] = (byte)'B';
        result[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(2), result.Length);
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(10), checked(header + masks + palette + 14));
        dib.CopyTo(result, 14);
        return result;
    }

    private static string Decode(byte[] bytes, Encoding encoding) => encoding.GetString(bytes).TrimEnd('\0');

    private static string HtmlToText(string html)
    {
        int start = html.IndexOf("<!--StartFragment-->", StringComparison.OrdinalIgnoreCase);
        int end = html.IndexOf("<!--EndFragment-->", StringComparison.OrdinalIgnoreCase);
        if (start >= 0 && end > start + 20)
            html = html[(start + 20)..end];
        else
        {
            int firstTag = html.IndexOf('<');
            if (firstTag >= 0) html = html[firstTag..];
        }
        html = HtmlHidden().Replace(html, "");
        html = HtmlBreak().Replace(html, "\n");
        return System.Net.WebUtility.HtmlDecode(HtmlTags().Replace(html, "")).Trim();
    }

    private static string RtfToText(byte[] bytes)
    {
        try
        {
            var document = new System.Windows.Documents.FlowDocument();
            var range = new System.Windows.Documents.TextRange(document.ContentStart, document.ContentEnd);
            using var stream = new MemoryStream(bytes);
            range.Load(stream, System.Windows.DataFormats.Rtf);
            return range.Text.Trim();
        }
        catch (ArgumentException)
        {
            return "";
        }
    }

    private static string? FormatName(ushort id)
    {
        if (id < 0xC000)
            return null;
        var name = new StringBuilder(256);
        return GetClipboardFormatName(id, name, name.Capacity) == 0 ? null : name.ToString();
    }

    private static ClipKind Classify(ushort id, string? name)
    {
        if (id is 1 or 7 or UnicodeText or 16) return ClipKind.Text;
        if (id is Bitmap or Dib or DibV5 or 6 or 14 ||
            IsNamed(name, "PNG", "JFIF", "JPEG", "GIF", "TIFF", "BMP", "WebP", "AVIF", "HEIC", "HEIF", "ICO",
                "image/png", "image/jpeg", "image/gif", "image/tiff", "image/bmp", "image/webp", "image/avif",
                "image/heic", "image/heif", "image/x-icon", "image/vnd.microsoft.icon"))
            return ClipKind.Image;
        if (id is 4 or 5 or 12 ||
            IsNamed(name, "HTML Format", "Rich Text Format", "Rich Text Format Without Objects", "CSV", "XML Spreadsheet", "text/html"))
            return ClipKind.RichText;
        if (id == DropFiles || IsFileGroup(name) ||
            IsNamed(name, "FileContents", "FileName", "FileNameW", "FileNameMap", "FileNameMapW", "Shell IDList Array", "Shell Object Offsets", "MountedVolume"))
            return ClipKind.Files;
        return ClipKind.Other;
    }

    private static bool IsFileGroup(string? name) => IsNamed(name, "FileGroupDescriptor", "FileGroupDescriptorW");

    private static bool Ignore(ushort id, string? name) =>
        id is Bitmap or 3 or 9 or 14 or 0x80 or 0x81 or 0x82 or 0x83 or 0x8E ||
        id >= 0x0200 && name is null ||
        IsNamed(name, "OwnerLink", "ObjectLink", PowerClipboardMarker, "Preferred DropEffect",
            "Performed DropEffect", "Logical Performed DropEffect", "Paste Succeeded", "InShellDragLoop",
            "ExcludeClipboardContentFromMonitorProcessing", "CanIncludeInClipboardHistory", "CanUploadToCloudClipboard",
            "UntrustedDragDrop", "DragWindow", "TargetCLSID", "Ole Private Data", "DataObject");

    private static bool IsNamed(string? name, params string[] values) =>
        name is not null && values.Contains(name, StringComparer.OrdinalIgnoreCase);

    internal static FORMATETC Request(ushort id, int index, TYMED medium) => new()
    {
        cfFormat = unchecked((short)id),
        dwAspect = DVASPECT.DVASPECT_CONTENT,
        lindex = index,
        tymed = medium
    };

    private static byte[]? Read(ComDataObject clipboard, FORMATETC format, int maxBytes)
    {
        int query = clipboard.QueryGetData(ref format);
        if (IsTemporaryClipboardError(query))
            Marshal.ThrowExceptionForHR(query);
        if (query != 0)
            return null;
        try
        {
            clipboard.GetData(ref format, out var medium);
            try
            {
                return medium.tymed switch
                {
                    TYMED.TYMED_HGLOBAL => CopyGlobal(medium.unionmember, maxBytes),
                    TYMED.TYMED_ISTREAM => CopyStream(medium.unionmember, maxBytes),
                    _ => null
                };
            }
            finally { ReleaseStgMedium(ref medium); }
        }
        catch (COMException error) when (!IsTemporaryClipboardError(error.HResult)) { return null; }
    }

    private static bool IsTemporaryClipboardError(int hresult) =>
        (uint)hresult is 0x800401D0 or 0x80010001 or 0x8001010A; // Clipboard busy, call rejected, retry later.

    private static byte[]? CopyGlobal(nint handle, int maxBytes)
    {
        nuint size = GlobalSize(handle);
        if (size == 0 || size > (nuint)maxBytes)
            return null;
        nint pointer = GlobalLock(handle);
        if (pointer == 0)
            return null;
        try
        {
            var bytes = new byte[(int)size];
            Marshal.Copy(pointer, bytes, 0, bytes.Length);
            return bytes;
        }
        finally { GlobalUnlock(handle); }
    }

    private static byte[]? CopyStream(nint pointer, int maxBytes)
    {
        if (pointer == 0)
            return null;
        var input = (IStream)Marshal.GetObjectForIUnknown(pointer);
        nint count = Marshal.AllocCoTaskMem(sizeof(int));
        try
        {
            using var output = new MemoryStream();
            var buffer = new byte[Math.Min(65536, maxBytes + 1)];
            while (output.Length <= maxBytes)
            {
                int requested = Math.Min(buffer.Length, maxBytes + 1 - (int)output.Length);
                Marshal.WriteInt32(count, 0);
                input.Read(buffer, requested, count);
                int read = Marshal.ReadInt32(count);
                if (read <= 0) return output.ToArray();
                if (read > requested) return null;
                output.Write(buffer, 0, read);
            }
            return null;
        }
        finally
        {
            Marshal.FreeCoTaskMem(count);
            if (Marshal.IsComObject(input)) Marshal.ReleaseComObject(input);
        }
    }

    private static IReadOnlyList<string> ReadFilePaths(byte[] drop)
    {
        if (drop.Length < 20)
            return [];
        uint offset = BinaryPrimitives.ReadUInt32LittleEndian(drop);
        if (offset >= drop.Length)
            return [];
        var encoding = BinaryPrimitives.ReadInt32LittleEndian(drop.AsSpan(16)) != 0 ? Encoding.Unicode : Encoding.Latin1;
        return encoding.GetString(drop, (int)offset, drop.Length - (int)offset)
            .Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    private static IReadOnlyList<string> ReadFileGroup(ClipFormat group)
    {
        if (group.Data.Length < 4)
            return [];
        bool wide = string.Equals(group.Name, "FileGroupDescriptorW", StringComparison.OrdinalIgnoreCase);
        int nameLength = wide ? 520 : 260;
        int stride = 72 + nameLength;
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(group.Data);
        if (count > 512 || count > (group.Data.Length - 4) / stride)
            return [];
        var encoding = wide ? Encoding.Unicode : Encoding.Latin1;
        return Enumerable.Range(0, (int)count)
            .Select(index => encoding.GetString(group.Data, 4 + index * stride + 72, nameLength).Split('\0')[0]).ToArray();
    }

    [GeneratedRegex(@"<(script|style|head)\b[^>]*>.*?</\1>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex HtmlHidden();
    [GeneratedRegex(@"</?(br|p|div|tr|li|h[1-6])\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlBreak();
    [GeneratedRegex(@"<[^>]*>")]
    private static partial Regex HtmlTags();
}

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace PowerClipboard;

[ComVisible(true)]
[ClassInterface(ClassInterfaceType.None)]
internal sealed class ClipboardDataObject(IEnumerable<ClipFormat> formats, ClipEntry? entry, bool trackReads = false,
    IReadOnlyDictionary<(ushort Id, int Index), TYMED>? restoredMedia = null) : IDataObject
{
    private const int UnsupportedFormat = unchecked((int)0x80040064);
    private const int UnsupportedMedium = unchecked((int)0x80040069);
    private const int NotImplemented = unchecked((int)0x80004001);
    private const int AdvisesUnsupported = unchecked((int)0x80040003);
    private const TYMED Media = TYMED.TYMED_HGLOBAL | TYMED.TYMED_ISTREAM;

    [DllImport("shlwapi.dll")]
    private static extern nint SHCreateMemStream(byte[] bytes, uint length);

    private readonly (FORMATETC Descriptor, byte[] Bytes, bool IsPayload)[] items = Describe(formats, entry, restoredMedia);

    internal long LastRead { get; private set; }
    internal bool CanFlush => items.All(item => item.Descriptor.lindex < 0 &&
        item.Descriptor.tymed is TYMED.TYMED_HGLOBAL or TYMED.TYMED_GDI);

    private static (FORMATETC, byte[], bool)[] Describe(IEnumerable<ClipFormat> formats, ClipEntry? value,
        IReadOnlyDictionary<(ushort Id, int Index), TYMED>? restoredMedia)
    {
        var data = formats.Select(format => (ClipboardFormats.Request(format.NativeId, format.Index,
            restoredMedia is not null && restoredMedia.TryGetValue((format.Id, format.Index), out var medium)
                ? medium
                : format.Index >= 0 ? Media : TYMED.TYMED_HGLOBAL), format.Data,
            ClipboardFormats.IsPastePayload(format.Name)));
        if (value?.Formats.Any(format => format.Kind == ClipKind.Image) == true)
            data = data.Append((ClipboardFormats.Request(ClipboardFormats.Bitmap, -1, TYMED.TYMED_GDI), [], true));
        return data.ToArray();
    }

    public void GetData(ref FORMATETC format, out STGMEDIUM medium)
    {
        int index = Find(format);
        if (index < 0)
            throw new COMException(null, UnsupportedFormat);

        var accepted = format.tymed & items[index].Descriptor.tymed;
        if (accepted == 0)
            throw new COMException(null, UnsupportedMedium);

        if (accepted == TYMED.TYMED_GDI)
        {
            nint handle = ClipboardFormats.CreateBitmap(entry!);
            if (handle == 0)
                throw new COMException(null, UnsupportedFormat);
            medium = new STGMEDIUM { tymed = TYMED.TYMED_GDI, unionmember = handle };
            RecordRead(index);
            return;
        }

        var bytes = items[index].Bytes;
        bool stream = accepted.HasFlag(TYMED.TYMED_ISTREAM) &&
            (format.lindex >= 0 || !accepted.HasFlag(TYMED.TYMED_HGLOBAL));
        medium = new STGMEDIUM();
        if (stream)
        {
            nint pointer = SHCreateMemStream(bytes, (uint)bytes.Length);
            if (pointer == 0)
                throw new OutOfMemoryException();
            medium.tymed = TYMED.TYMED_ISTREAM;
            medium.unionmember = pointer;
            RecordRead(index);
            return;
        }
        medium.tymed = TYMED.TYMED_HGLOBAL;
        medium.unionmember = Allocate(bytes);
        RecordRead(index);
    }

    private void RecordRead(int index)
    {
        if (trackReads && items[index].IsPayload)
            LastRead = Environment.TickCount64;
    }

    public int QueryGetData(ref FORMATETC format)
    {
        int index = Find(format);
        return index < 0 ? UnsupportedFormat :
            (format.tymed & items[index].Descriptor.tymed) == 0 ? UnsupportedMedium : 0;
    }

    private int Find(FORMATETC request)
    {
        if (request.dwAspect != DVASPECT.DVASPECT_CONTENT || request.ptd != 0)
            return -1;
        return Array.FindIndex(items, item => item.Descriptor.cfFormat == request.cfFormat &&
            (item.Descriptor.lindex == request.lindex || item.Descriptor.lindex == 0 && request.lindex == -1));
    }

    public IEnumFORMATETC EnumFormatEtc(DATADIR direction) =>
        direction == DATADIR.DATADIR_GET
            ? new FormatEnumerator(items.Select(item => item.Descriptor).ToArray())
            : throw new COMException(null, NotImplemented);

    public void GetDataHere(ref FORMATETC format, ref STGMEDIUM medium) => throw new COMException(null, NotImplemented);

    public int GetCanonicalFormatEtc(ref FORMATETC input, out FORMATETC output)
    {
        output = input;
        output.ptd = 0;
        return 0x00040130;
    }

    public void SetData(ref FORMATETC formatIn, ref STGMEDIUM medium, bool release) =>
        throw new COMException(null, NotImplemented);

    public int DAdvise(ref FORMATETC format, ADVF flags, IAdviseSink sink, out int connection)
    {
        connection = 0;
        return AdvisesUnsupported;
    }

    public void DUnadvise(int connection) => throw new COMException(null, AdvisesUnsupported);

    public int EnumDAdvise(out IEnumSTATDATA? enumerator)
    {
        enumerator = null;
        return AdvisesUnsupported;
    }

    private static nint Allocate(byte[] bytes)
    {
        nint memory = ClipboardFormats.GlobalAlloc(0x0042, (nuint)Math.Max(1, bytes.Length));
        if (memory == 0)
            throw new OutOfMemoryException();
        nint pointer = ClipboardFormats.GlobalLock(memory);
        if (pointer == 0)
        {
            ClipboardFormats.GlobalFree(memory);
            throw new OutOfMemoryException();
        }
        try { Marshal.Copy(bytes, 0, pointer, bytes.Length); }
        finally { ClipboardFormats.GlobalUnlock(memory); }
        return memory;
    }

    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.None)]
    private sealed class FormatEnumerator(FORMATETC[] values, int index = 0) : IEnumFORMATETC
    {
        private int position = index;

        public int Next(int count, FORMATETC[] result, int[]? fetched)
        {
            int copied = Math.Min(count, values.Length - position);
            Array.Copy(values, position, result, 0, copied);
            position += copied;
            if (fetched is { Length: > 0 }) fetched[0] = copied;
            return copied == count ? 0 : 1;
        }

        public int Skip(int count)
        {
            int skipped = Math.Min(count, values.Length - position);
            position += skipped;
            return skipped == count ? 0 : 1;
        }

        public int Reset()
        {
            position = 0;
            return 0;
        }

        public void Clone(out IEnumFORMATETC result) => result = new FormatEnumerator(values, position);
    }
}

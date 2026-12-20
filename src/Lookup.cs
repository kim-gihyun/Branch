using System;
using System.Text;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Buffers.Binary;

partial class Snapshot
{
    byte[] raw;
    readonly object rawGate = new();
    public void Warm()
    {
        lock (rawGate)
        {
            if (raw != null) return;
            var a = GC.AllocateUninitializedArray<byte>(Root.Region.End);
            int offset = 0;
            while (offset < a.Length)
            {
                int n;
                lock (reader) n = RandomAccess.Read(stream.SafeFileHandle, a.AsSpan(offset, Math.Min(1048576, a.Length - offset)), offset);
                if (n == 0) throw new EndOfStreamException();
                offset += n;
            }
            raw = a;
        }
    }
    static int Length(byte[] a, ref int p)
    {
        int b = a[p++]; if (b < 128) return b; int length = b & 127;
        for (int s = 7; s < 32; s += 7) { b = a[p++]; length |= (b & 127) << s; if (b < 128) return length; }
        throw new InvalidDataException();
    }
    static bool Match(byte[] data, int pos, int length, byte[] q, string text)
    {
        if (q == null) return Encoding.UTF8.GetString(data, pos, length).Contains(text, StringComparison.OrdinalIgnoreCase);
        if (length < q.Length) return false; if (q.Length == 0) return true;
        byte c = q[0], c2 = c >= 97 && c <= 122 ? (byte)(c - 32) : c;
        var span = data.AsSpan(pos, length);
        while (span.Length >= q.Length)
        {
            int at = span.IndexOfAny(c, c2);
            if (at < 0 || at + q.Length > span.Length) return false;
            if (Ascii.EqualsIgnoreCase(span.Slice(at, q.Length), q)) return true;
            span = span.Slice(at + 1);
        }
        return false;
    }
    public IEnumerable<Entry> Search(Entry dir, string text, bool onlyDirs, CancellationToken ct)
    {
        int origin = 0; byte[] a;
        if (raw == null && dir.Region.End - dir.Region.Start < 8000000)
        {
            origin = dir.Region.Start; a = new byte[dir.Region.End - origin]; int n = 0;
            while (n < a.Length) { int count; lock (reader) count = RandomAccess.Read(stream.SafeFileHandle, a.AsSpan(n), origin + n); if (count == 0) throw new EndOfStreamException(); n += count; }
        }
        else { Warm(); a = raw; }
        byte[] q = Ascii.IsValid(text) ? Encoding.ASCII.GetBytes(text.ToLowerInvariant()) : null;
        int pos = dir.Region.Start - origin, limit = dir.Region.End - origin;
        while (pos < limit)
        {
            ct.ThrowIfCancellationRequested();
            int parent = origin + pos; pos += 8;
            int len = Length(a, ref pos);
            if ((onlyDirs || text.Length > 0) && parent != dir.Region.Start && Match(a, pos, len, q, text)) yield return DirectoryAt(parent);
            pos += len + 28; int files = BinaryPrimitives.ReadInt32LittleEndian(a.AsSpan(pos, 4)); pos += 4;
            Entry owner = null;
            for (int j = 0; j < files; j++)
            {
                int record = origin + pos; len = Length(a, ref pos);
                if (!onlyDirs && Match(a, pos, len, q, text))
                {
                    owner ??= DirectoryAt(parent);
                    yield return new Entry
                    {
                        Parent = owner,
                        ContentStart = record,
                        Label = Encoding.UTF8.GetString(a, pos, len),
                        Count = 1,
                        Stamp = new DateTime(BitConverter.ToInt64(a, pos + len), DateTimeKind.Utc),
                        Bytes = BitConverter.ToInt64(a, pos + len + 8)
                    };
                }
                pos += len + 16;
            }
        }
    }
}

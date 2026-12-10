using System.Text;

namespace Astro.FishTTS;

/// <summary>
/// A tiny MessagePack encoder/decoder, just enough for the Fish Audio realtime protocol (maps with string keys,
/// strings, binary blobs, numbers, booleans and nil), so we don't have to ship a whole serialization library.
/// Maps decode to Dictionary&lt;string, object&gt;, arrays to List&lt;object&gt;, and binary to byte[].
/// </summary>
internal static class MsgPack {

    public static byte[] Pack(object value) {
        using var ms = new MemoryStream();
        Write(ms, value);
        return ms.ToArray();
    }

    public static object Unpack(byte[] data) {
        int pos = 0;
        return Read(data, ref pos);
    }

    #region Writer

    private static void Write(Stream s, object value) {
        switch (value) {
            case null: s.WriteByte(0xc0); break;
            case bool b: s.WriteByte(b ? (byte)0xc3 : (byte)0xc2); break;
            case string str: WriteString(s, str); break;
            case byte[] bin: WriteBinary(s, bin); break;
            case float f: s.WriteByte(0xca); WriteBigEndian(s, BitConverter.GetBytes(f)); break;
            case double d: s.WriteByte(0xcb); WriteBigEndian(s, BitConverter.GetBytes(d)); break;
            case int or long or short or byte or sbyte or ushort or uint: WriteInteger(s, Convert.ToInt64(value)); break;
            case IDictionary<string, object> map: WriteMap(s, map); break;
            case IList<object> list: WriteArray(s, list); break;
            default: throw new NotSupportedException($"Cannot MessagePack a {value.GetType().Name}");
        }
    }

    private static void WriteInteger(Stream s, long v) {
        if (v >= 0) {
            if (v <= 0x7f) s.WriteByte((byte)v);
            else if (v <= byte.MaxValue) { s.WriteByte(0xcc); s.WriteByte((byte)v); }
            else if (v <= ushort.MaxValue) { s.WriteByte(0xcd); WriteBigEndian(s, BitConverter.GetBytes((ushort)v)); }
            else if (v <= uint.MaxValue) { s.WriteByte(0xce); WriteBigEndian(s, BitConverter.GetBytes((uint)v)); }
            else { s.WriteByte(0xd3); WriteBigEndian(s, BitConverter.GetBytes(v)); }
        }
        else {
            if (v >= -32) s.WriteByte((byte)(sbyte)v);
            else if (v >= sbyte.MinValue) { s.WriteByte(0xd0); s.WriteByte((byte)(sbyte)v); }
            else if (v >= short.MinValue) { s.WriteByte(0xd1); WriteBigEndian(s, BitConverter.GetBytes((short)v)); }
            else if (v >= int.MinValue) { s.WriteByte(0xd2); WriteBigEndian(s, BitConverter.GetBytes((int)v)); }
            else { s.WriteByte(0xd3); WriteBigEndian(s, BitConverter.GetBytes(v)); }
        }
    }

    private static void WriteString(Stream s, string str) {
        byte[] bytes = Encoding.UTF8.GetBytes(str);
        int len = bytes.Length;
        if (len < 32) s.WriteByte((byte)(0xa0 | len));
        else if (len <= byte.MaxValue) { s.WriteByte(0xd9); s.WriteByte((byte)len); }
        else if (len <= ushort.MaxValue) { s.WriteByte(0xda); WriteBigEndian(s, BitConverter.GetBytes((ushort)len)); }
        else { s.WriteByte(0xdb); WriteBigEndian(s, BitConverter.GetBytes((uint)len)); }
        s.Write(bytes, 0, len);
    }

    private static void WriteBinary(Stream s, byte[] bin) {
        int len = bin.Length;
        if (len <= byte.MaxValue) { s.WriteByte(0xc4); s.WriteByte((byte)len); }
        else if (len <= ushort.MaxValue) { s.WriteByte(0xc5); WriteBigEndian(s, BitConverter.GetBytes((ushort)len)); }
        else { s.WriteByte(0xc6); WriteBigEndian(s, BitConverter.GetBytes((uint)len)); }
        s.Write(bin, 0, len);
    }

    private static void WriteArray(Stream s, IList<object> list) {
        int len = list.Count;
        if (len < 16) s.WriteByte((byte)(0x90 | len));
        else if (len <= ushort.MaxValue) { s.WriteByte(0xdc); WriteBigEndian(s, BitConverter.GetBytes((ushort)len)); }
        else { s.WriteByte(0xdd); WriteBigEndian(s, BitConverter.GetBytes((uint)len)); }
        foreach (object item in list) Write(s, item);
    }

    private static void WriteMap(Stream s, IDictionary<string, object> map) {
        int len = map.Count;
        if (len < 16) s.WriteByte((byte)(0x80 | len));
        else if (len <= ushort.MaxValue) { s.WriteByte(0xde); WriteBigEndian(s, BitConverter.GetBytes((ushort)len)); }
        else { s.WriteByte(0xdf); WriteBigEndian(s, BitConverter.GetBytes((uint)len)); }
        foreach (var pair in map) {
            WriteString(s, pair.Key);
            Write(s, pair.Value);
        }
    }

    private static void WriteBigEndian(Stream s, byte[] littleEndianBytes) {
        if (BitConverter.IsLittleEndian) Array.Reverse(littleEndianBytes);
        s.Write(littleEndianBytes, 0, littleEndianBytes.Length);
    }

    #endregion

    #region Reader

    private static object Read(byte[] d, ref int pos) {
        byte b = Take(d, ref pos, 1)[0];

        if (b <= 0x7f) return (long)b;                                  // positive fixint
        if (b >= 0xe0) return (long)(sbyte)b;                           // negative fixint
        if (b >= 0xa0 && b <= 0xbf) return ReadString(d, ref pos, b & 0x1f);
        if (b >= 0x90 && b <= 0x9f) return ReadArray(d, ref pos, b & 0x0f);
        if (b >= 0x80 && b <= 0x8f) return ReadMap(d, ref pos, b & 0x0f);

        switch (b) {
            case 0xc0: return null;
            case 0xc2: return false;
            case 0xc3: return true;
            case 0xc4: return Take(d, ref pos, Take(d, ref pos, 1)[0]);
            case 0xc5: return Take(d, ref pos, (int)ReadUInt(d, ref pos, 2));
            case 0xc6: return Take(d, ref pos, (int)ReadUInt(d, ref pos, 4));
            case 0xc7: SkipExt(d, ref pos, (int)ReadUInt(d, ref pos, 1)); return null;
            case 0xc8: SkipExt(d, ref pos, (int)ReadUInt(d, ref pos, 2)); return null;
            case 0xc9: SkipExt(d, ref pos, (int)ReadUInt(d, ref pos, 4)); return null;
            case 0xca: return (double)BitConverter.ToSingle(TakeBigEndian(d, ref pos, 4), 0);
            case 0xcb: return BitConverter.ToDouble(TakeBigEndian(d, ref pos, 8), 0);
            case 0xcc: return (long)ReadUInt(d, ref pos, 1);
            case 0xcd: return (long)ReadUInt(d, ref pos, 2);
            case 0xce: return (long)ReadUInt(d, ref pos, 4);
            case 0xcf: return (long)ReadUInt(d, ref pos, 8);
            case 0xd0: return (long)(sbyte)Take(d, ref pos, 1)[0];
            case 0xd1: return (long)BitConverter.ToInt16(TakeBigEndian(d, ref pos, 2), 0);
            case 0xd2: return (long)BitConverter.ToInt32(TakeBigEndian(d, ref pos, 4), 0);
            case 0xd3: return BitConverter.ToInt64(TakeBigEndian(d, ref pos, 8), 0);
            case 0xd4: SkipExt(d, ref pos, 1); return null;
            case 0xd5: SkipExt(d, ref pos, 2); return null;
            case 0xd6: SkipExt(d, ref pos, 4); return null;
            case 0xd7: SkipExt(d, ref pos, 8); return null;
            case 0xd8: SkipExt(d, ref pos, 16); return null;
            case 0xd9: return ReadString(d, ref pos, (int)ReadUInt(d, ref pos, 1));
            case 0xda: return ReadString(d, ref pos, (int)ReadUInt(d, ref pos, 2));
            case 0xdb: return ReadString(d, ref pos, (int)ReadUInt(d, ref pos, 4));
            case 0xdc: return ReadArray(d, ref pos, (int)ReadUInt(d, ref pos, 2));
            case 0xdd: return ReadArray(d, ref pos, (int)ReadUInt(d, ref pos, 4));
            case 0xde: return ReadMap(d, ref pos, (int)ReadUInt(d, ref pos, 2));
            case 0xdf: return ReadMap(d, ref pos, (int)ReadUInt(d, ref pos, 4));
            default: throw new FormatException($"Unknown MessagePack type 0x{b:x2}");
        }
    }

    private static string ReadString(byte[] d, ref int pos, int len) => Encoding.UTF8.GetString(Take(d, ref pos, len));

    private static List<object> ReadArray(byte[] d, ref int pos, int count) {
        var list = new List<object>(count);
        for (int i = 0; i < count; i++) list.Add(Read(d, ref pos));
        return list;
    }

    private static Dictionary<string, object> ReadMap(byte[] d, ref int pos, int count) {
        var map = new Dictionary<string, object>(count);
        for (int i = 0; i < count; i++) {
            object key = Read(d, ref pos);
            map[key as string ?? throw new FormatException("Only string map keys are supported")] = Read(d, ref pos);
        }
        return map;
    }

    // Extension types carry a type byte followed by the payload, we have no use for them but need to step over them
    private static void SkipExt(byte[] d, ref int pos, int len) => Take(d, ref pos, len + 1);

    private static ulong ReadUInt(byte[] d, ref int pos, int size) {
        byte[] bytes = Take(d, ref pos, size);
        ulong v = 0;
        foreach (byte x in bytes) v = (v << 8) | x;
        return v;
    }

    private static byte[] TakeBigEndian(byte[] d, ref int pos, int len) {
        byte[] bytes = Take(d, ref pos, len);
        if (BitConverter.IsLittleEndian) Array.Reverse(bytes);
        return bytes;
    }

    private static byte[] Take(byte[] d, ref int pos, int len) {
        if (len < 0 || pos + len > d.Length) throw new FormatException("Truncated MessagePack data");
        byte[] result = new byte[len];
        Buffer.BlockCopy(d, pos, result, 0, len);
        pos += len;
        return result;
    }

    #endregion
}

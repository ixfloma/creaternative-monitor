namespace CreaternativeMonitor.Core;

/// Big-endian helpers. The DeepCool report stores U16 and F32 fields
/// most-significant-byte first (matches the Rust to_be_bytes() calls).
public static class ByteEncoding
{
    public static void WriteU16BigEndian(byte[] buffer, int offset, ushort value)
    {
        buffer[offset] = (byte)(value >> 8);
        buffer[offset + 1] = (byte)(value & 0xFF);
    }

    public static void WriteF32BigEndian(byte[] buffer, int offset, float value)
    {
        var bytes = BitConverter.GetBytes(value);
        if (BitConverter.IsLittleEndian)
            Array.Reverse(bytes);
        buffer[offset] = bytes[0];
        buffer[offset + 1] = bytes[1];
        buffer[offset + 2] = bytes[2];
        buffer[offset + 3] = bytes[3];
    }

    public static ushort ReadU16BigEndian(byte[] buffer, int offset)
        => (ushort)((buffer[offset] << 8) | buffer[offset + 1]);

    public static float ReadF32BigEndian(byte[] buffer, int offset)
    {
        Span<byte> tmp = stackalloc byte[4];
        tmp[0] = buffer[offset];
        tmp[1] = buffer[offset + 1];
        tmp[2] = buffer[offset + 2];
        tmp[3] = buffer[offset + 3];
        if (BitConverter.IsLittleEndian)
            tmp.Reverse();
        return BitConverter.ToSingle(tmp);
    }
}

using CreaternativeMonitor.Core;
using Xunit;

namespace CreaternativeMonitor.Core.Tests;

public class ByteEncodingTests
{
    [Fact]
    public void WriteU16BigEndian_SplitsHighThenLow()
    {
        var buf = new byte[4];
        ByteEncoding.WriteU16BigEndian(buf, 1, 300); // 300 = 0x012C
        Assert.Equal(new byte[] { 0, 0x01, 0x2C, 0 }, buf);
    }

    [Fact]
    public void WriteF32BigEndian_Writes45AsIeee754BigEndian()
    {
        var buf = new byte[4];
        ByteEncoding.WriteF32BigEndian(buf, 0, 45f); // 45.0f = 0x42340000
        Assert.Equal(new byte[] { 0x42, 0x34, 0x00, 0x00 }, buf);
    }

    [Fact]
    public void ReadU16BigEndian_RoundTrips()
    {
        var buf = new byte[2];
        ByteEncoding.WriteU16BigEndian(buf, 0, 64000);
        Assert.Equal((ushort)64000, ByteEncoding.ReadU16BigEndian(buf, 0));
    }

    [Fact]
    public void ReadF32BigEndian_RoundTrips()
    {
        var buf = new byte[4];
        ByteEncoding.WriteF32BigEndian(buf, 0, 73f);
        Assert.Equal(73f, ByteEncoding.ReadF32BigEndian(buf, 0));
    }
}

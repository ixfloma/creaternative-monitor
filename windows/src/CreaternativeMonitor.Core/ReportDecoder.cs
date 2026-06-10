namespace CreaternativeMonitor.Core;

public readonly record struct DecodedReport(
    Mode Mode,
    bool Fahrenheit,
    ushort CpuPower,
    float CpuTemp,
    byte CpuUsage,
    ushort CpuFrequency,
    ushort CpuFan,
    ushort GpuPower,
    float GpuTemp,
    byte GpuUsage,
    ushort GpuFrequency,
    bool ChecksumValid);

/// Inverse of ReportBuilder — used by the mock device to render reports.
public static class ReportDecoder
{
    public static DecodedReport Decode(byte[] data)
    {
        var mode = data[6] switch
        {
            2 => Mode.CpuFrequency,
            3 => Mode.CpuFan,
            4 => Mode.Gpu,
            5 => Mode.Psu,
            _ => Mode.Default,
        };

        int sum = 0;
        for (int i = 1; i <= 39; i++) sum += data[i];
        bool checksumValid = data[40] == (byte)(sum % 256) && data[41] == 22;

        return new DecodedReport(
            Mode: mode,
            Fahrenheit: data[9] == 1,
            CpuPower: ByteEncoding.ReadU16BigEndian(data, 7),
            CpuTemp: ByteEncoding.ReadF32BigEndian(data, 10),
            CpuUsage: data[14],
            CpuFrequency: ByteEncoding.ReadU16BigEndian(data, 15),
            CpuFan: ByteEncoding.ReadU16BigEndian(data, 17),
            GpuPower: ByteEncoding.ReadU16BigEndian(data, 19),
            GpuTemp: ByteEncoding.ReadF32BigEndian(data, 21),
            GpuUsage: data[25],
            GpuFrequency: ByteEncoding.ReadU16BigEndian(data, 26),
            ChecksumValid: checksumValid);
    }
}

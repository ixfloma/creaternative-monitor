namespace CreaternativeMonitor.Core;

/// Packs a SensorSnapshot into the 64-byte CH-series-gen2 HID report.
/// Byte layout matches Rust src/devices/ch_series_gen2.rs::status_message
/// so the same report drives the real device unchanged in Phase 2.
public static class ReportBuilder
{
    public const int ReportLength = 64;

    public static byte[] Build(Mode mode, SensorSnapshot s, bool fahrenheit)
    {
        var data = new byte[ReportLength];

        // Report ID + fixed header (D0..D5)
        data[0] = 16;
        data[1] = 104;
        data[2] = 1;
        data[3] = 6;
        data[4] = 35;
        data[5] = 1;

        // Mode byte (D6)
        data[6] = mode switch
        {
            Mode.CpuFrequency => 2,
            Mode.CpuFan => 3,
            Mode.Gpu => 4,
            Mode.Psu => 5,
            _ => 0,
        };

        // Temperature unit (D9)
        data[9] = (byte)(fahrenheit ? 1 : 0);

        switch (mode)
        {
            case Mode.CpuFrequency:
            case Mode.CpuFan:
                ByteEncoding.WriteU16BigEndian(data, 7, RoundU16(s.CpuPowerWatts));
                ByteEncoding.WriteF32BigEndian(data, 10, ConvertTemp(s.CpuTempCelsius, fahrenheit));
                data[14] = RoundByte(s.CpuUsagePercent);
                if (mode == Mode.CpuFrequency)
                    ByteEncoding.WriteU16BigEndian(data, 15, RoundU16(s.CpuFrequencyMhz));
                if (mode == Mode.CpuFan)
                    ByteEncoding.WriteU16BigEndian(data, 17, RoundU16(s.CpuFanRpm));
                break;

            case Mode.Gpu:
                ByteEncoding.WriteU16BigEndian(data, 19, RoundU16(s.GpuPowerWatts));
                ByteEncoding.WriteF32BigEndian(data, 21, ConvertTemp(s.GpuTempCelsius, fahrenheit));
                data[25] = RoundByte(s.GpuUsagePercent);
                ByteEncoding.WriteU16BigEndian(data, 26, RoundU16(s.GpuFrequencyMhz));
                break;
        }

        // Checksum (D40) = sum(D1..D39) % 256, then termination (D41)
        int sum = 0;
        for (int i = 1; i <= 39; i++) sum += data[i];
        data[40] = (byte)(sum % 256);
        data[41] = 22;

        return data;
    }

    /// Rust stores temperature as an integer (u8) cast to f32. Round to a
    /// whole degree in the chosen unit and clamp to the 0..255 u8 range.
    private static float ConvertTemp(float celsius, bool fahrenheit)
    {
        float t = fahrenheit ? celsius * 9f / 5f + 32f : celsius;
        double r = Math.Round(t, MidpointRounding.AwayFromZero);
        if (r < 0) r = 0;
        if (r > 255) r = 255;
        return (float)r;
    }

    private static ushort RoundU16(float v)
    {
        double r = Math.Round(v, MidpointRounding.AwayFromZero);
        if (r < 0) r = 0;
        if (r > ushort.MaxValue) r = ushort.MaxValue;
        return (ushort)r;
    }

    private static byte RoundByte(float v)
    {
        double r = Math.Round(v, MidpointRounding.AwayFromZero);
        if (r < 0) r = 0;
        if (r > 255) r = 255;
        return (byte)r;
    }
}

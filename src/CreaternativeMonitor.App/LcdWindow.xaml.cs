using System.Windows;
using CreaternativeMonitor.Core;

namespace CreaternativeMonitor.App;

public partial class LcdWindow : Window
{
    public LcdWindow() => InitializeComponent();

    /// Marshals onto the UI thread and renders the decoded report.
    public void Render(DecodedReport r)
    {
        Dispatcher.Invoke(() =>
        {
            string unit = r.Fahrenheit ? "F" : "C";
            switch (r.Mode)
            {
                case Mode.CpuFrequency:
                case Mode.CpuFan:
                    HeaderText.Text = "CPU";
                    Line1.Text = $"TEMP   {r.CpuTemp,5:0} °{unit}";
                    Line2.Text = $"POWER  {r.CpuPower,5} W";
                    Line3.Text = $"USAGE  {r.CpuUsage,5} %";
                    Line4.Text = r.Mode == Mode.CpuFrequency
                        ? $"FREQ   {r.CpuFrequency,5} MHz"
                        : $"FAN    {r.CpuFan,5} RPM";
                    break;
                case Mode.Gpu:
                    HeaderText.Text = "GPU";
                    Line1.Text = $"TEMP   {r.GpuTemp,5:0} °{unit}";
                    Line2.Text = $"POWER  {r.GpuPower,5} W";
                    Line3.Text = $"USAGE  {r.GpuUsage,5} %";
                    Line4.Text = $"FREQ   {r.GpuFrequency,5} MHz";
                    break;
                default:
                    HeaderText.Text = r.Mode.ToString();
                    Line1.Text = Line2.Text = Line3.Text = Line4.Text = "";
                    break;
            }
            StatusText.Text = $"checksum: {(r.ChecksumValid ? "OK" : "BAD")}   mode: {r.Mode}";
        });
    }
}

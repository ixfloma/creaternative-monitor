using System.Collections.Generic;
using System.Windows;
using CreaternativeMonitor.Sensors;

namespace CreaternativeMonitor.App;

/// Startup dialog: pick which fan to display and how fast the CPU screen
/// toggles between frequency and fan speed.
public partial class FanConfigWindow : Window
{
    public FanSensor? SelectedFan { get; private set; }
    public int SwitchIntervalMs { get; private set; }

    public FanConfigWindow(IReadOnlyList<FanSensor> fans, int defaultIntervalMs)
    {
        InitializeComponent();
        FanCombo.ItemsSource = fans;
        FanCombo.DisplayMemberPath = nameof(FanSensor.Label);
        if (fans.Count > 0)
            FanCombo.SelectedIndex = 0;
        IntervalBox.Text = defaultIntervalMs.ToString();
    }

    private void Start_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(IntervalBox.Text, out var ms) || ms < 500 || ms > 60000)
        {
            MessageBox.Show("Switch interval must be 500–60000 ms.", "Invalid interval");
            return;
        }

        SwitchIntervalMs = ms;
        SelectedFan = FanCombo.SelectedItem is FanSensor f ? f : (FanSensor?)null;
        DialogResult = true;
    }
}

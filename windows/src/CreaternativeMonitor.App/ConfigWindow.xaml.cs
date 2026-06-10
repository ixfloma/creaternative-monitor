using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using CreaternativeMonitor.Core;
using CreaternativeMonitor.Sensors;

namespace CreaternativeMonitor.App;

public partial class ConfigWindow : Window
{
    private sealed record ModeItem(string Label, Mode Mode);
    private sealed record IntervalItem(string Label, int Ms);

    private readonly LhmSensorMonitor _sensors = new();

    public ConfigWindow()
    {
        InitializeComponent();

        ModeCombo.ItemsSource = new[]
        {
            new ModeItem("CPU (freq ⇄ fan)", Mode.Cpu),
            new ModeItem("Auto (freq → fan → gpu)", Mode.Auto),
            new ModeItem("GPU", Mode.Gpu),
        };
        ModeCombo.DisplayMemberPath = nameof(ModeItem.Label);

        IntervalCombo.ItemsSource = new[]
        {
            new IntervalItem("3 s", 3000),
            new IntervalItem("5 s", 5000),
            new IntervalItem("7 s", 7000),
        };
        IntervalCombo.DisplayMemberPath = nameof(IntervalItem.Label);

        FanCombo.ItemsSource = _sensors.ListFans();
        FanCombo.DisplayMemberPath = nameof(FanSensor.Label);

        LoadConfig(ConfigStore.Load());
        RefreshStatus();
    }

    private void LoadConfig(AppConfig c)
    {
        ModeCombo.SelectedItem =
            ((ModeItem[])ModeCombo.ItemsSource).FirstOrDefault(m => m.Mode == c.Mode)
            ?? ((ModeItem[])ModeCombo.ItemsSource)[0];
        IntervalCombo.SelectedItem =
            ((IntervalItem[])IntervalCombo.ItemsSource).FirstOrDefault(i => i.Ms == c.SwitchIntervalMs)
            ?? ((IntervalItem[])IntervalCombo.ItemsSource)[1];
        UpdateBox.Text = c.UpdateMs.ToString();
        FahrenheitCheck.IsChecked = c.Fahrenheit;
        if (c.FanId is not null)
            FanCombo.SelectedItem = _sensors.ListFans().FirstOrDefault(f => f.Id == c.FanId);
    }

    private AppConfig? BuildConfig()
    {
        if (!int.TryParse(UpdateBox.Text, out var update) || update < 100 || update > 2000)
        {
            MessageBox.Show("Update interval must be 100–2000 ms.", "Invalid value");
            return null;
        }
        var mode = ((ModeItem)ModeCombo.SelectedItem).Mode;
        var ms = ((IntervalItem)IntervalCombo.SelectedItem).Ms;
        string? fanId = FanCombo.SelectedItem is FanSensor f ? f.Id : null;
        return new AppConfig
        {
            Mode = mode,
            UpdateMs = update,
            SwitchIntervalMs = ms,
            Fahrenheit = FahrenheitCheck.IsChecked == true,
            FanId = fanId,
        };
    }

    private void Preview_Click(object sender, RoutedEventArgs e)
    {
        var cfg = BuildConfig();
        if (cfg is null) return;

        _sensors.SelectedFanId = cfg.FanId;
        var mock = new MockDevice();
        var lcd = new LcdWindow();
        mock.ReportReceived += lcd.Render;
        var cts = new CancellationTokenSource();
        lcd.Closed += (_, _) => cts.Cancel();
        lcd.Show();

        var loop = new MonitorLoop(_sensors, mock, cfg);
        _ = PreviewLoopAsync(loop, cts.Token);
    }

    private static async Task PreviewLoopAsync(MonitorLoop loop, CancellationToken token)
    {
        try { await loop.RunAsync(token); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Preview error"); }
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        var cfg = BuildConfig();
        if (cfg is null) return;
        try
        {
            ConfigStore.Save(cfg);
            ServiceManager.InstallOrUpdate();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Apply failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        RefreshStatus();
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        try { ServiceManager.Remove(); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Remove failed", MessageBoxButton.OK, MessageBoxImage.Error); }
        RefreshStatus();
    }

    private void RefreshStatus() => StatusText.Text = $"Service: {ServiceManager.Status()}";

    protected override void OnClosed(EventArgs e)
    {
        _sensors.Dispose();
        base.OnClosed(e);
        System.Windows.Application.Current.Shutdown();
    }
}

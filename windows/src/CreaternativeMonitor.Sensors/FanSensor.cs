namespace CreaternativeMonitor.Sensors;

/// A discoverable fan-speed sensor: a human-readable label and its stable id.
public readonly record struct FanSensor(string Label, string Id);

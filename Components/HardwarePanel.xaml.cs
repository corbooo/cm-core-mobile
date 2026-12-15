using CMCore.Mobile.Models;

namespace CMCore.Mobile.Components;

public partial class HardwarePanel : ContentView
{
    public event EventHandler? RefreshRequested;

    public HardwarePanel()
    {
        InitializeComponent();
    }

    private void Refresh_Clicked(object? sender, EventArgs e) { RefreshRequested?.Invoke(this, EventArgs.Empty); }
    public void ShowRefreshing() { HardwareUpdatedText.Text = "Refreshing..."; }
    public void ShowError() { HardwareUpdatedText.Text = "Refresh failed. Readings may be outdated."; }

    public void Update(HardwareSnapshot hardware)
    {
        CpuText.Text = FormatUsage(hardware.CpuPercent, hardware.CpuTemp);

        MemoryText.Text = $"{hardware.MemoryUsedGiB:F1} / {hardware.MemoryTotalGiB:F1} GiB · {hardware.MemoryPercent:F0}%";

        GpuText.Text = FormatUsage( hardware.GpuPercent, hardware.GpuTemp);

        StorageText.Text = $"{hardware.StorageUsedGiB:F0} / {hardware.StorageTotalGiB:F0} GiB · {hardware.StoragePercent:F0}%";

        CpuBar.Progress = ToProgress(hardware.CpuPercent);
        MemoryBar.Progress = ToProgress(hardware.MemoryPercent);
        GpuBar.Progress = ToProgress(hardware.GpuPercent);
        StorageBar.Progress = ToProgress(hardware.StoragePercent);

        HardwareUpdatedText.Text = $"Last updated: {DateTime.Now:h:mm:ss tt}";
    }

    private static double ToProgress(double? percent) { return percent is double value && double.IsFinite(value) ? Math.Clamp(value / 100, 0, 1) : 0; }

    private static string FormatUsage(double? percent, double? temperature)
    {
        string usage = percent is double value ? $"{value:F0}%" : "";
        string temp = temperature is double degrees ? $"{degrees:F0}°C" : "";

        if (usage.Length == 0 && temp.Length == 0) return "Unavailable";
        if (usage.Length == 0) return temp;
        if (temp.Length == 0) return usage;

        return $"{usage} · {temp}";
    }
}
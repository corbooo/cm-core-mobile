
using CMCore.Mobile.Services;

namespace CMCore.Mobile.Views;

public partial class OpenBenchPage : ContentPage
{
    private readonly OpenBenchService _service = new();
    private bool _busy;

    public OpenBenchPage()
    {
        InitializeComponent();
    }

    private async void Back_Clicked(object? sender, EventArgs e) { if (!_busy) await Navigation.PopAsync(); }
    protected override bool OnBackButtonPressed() { return _busy || base.OnBackButtonPressed(); }
    private void More_Clicked(object? sender, EventArgs e)
    {
        ExtraControls.IsVisible = !ExtraControls.IsVisible;
        MoreButton.Text = ExtraControls.IsVisible ? "Fewer controls  ⌃" : "More controls  ⌄";
    }

    private async void Refresh_Clicked(object? sender, EventArgs e)
    {
        await RunAsync(async () =>
        {
            StatusText.Text = "Checking...";
            StatusText.TextColor = Color.FromArgb("#98A3AD");

            try
            {
                string hostname = await _service.GetStatusAsync();

                StatusText.Text = "● Connected";
                StatusText.TextColor = Color.FromArgb("#90EE90");

                return $"Connected to {hostname}.";
            }
            catch
            {
                StatusText.Text = "● Not connected";
                StatusText.TextColor = Color.FromArgb("#FF6347");
                throw;
            }
        });
    }

    private async void Wake_Clicked(object? sender, EventArgs e)
    {
        await RunAsync(async () =>
        {
            await _service.WakeAsync();

            StatusText.Text = "Wake requested";
            StatusText.TextColor = Color.FromArgb("#98A3AD");

            return "Wake packet sent. Refresh once booted.";
        });
    }

    private async void Shutdown_Clicked(object? sender, EventArgs e) { await PowerAsync(false); }
    private async void Restart_Clicked(object? sender, EventArgs e) { await PowerAsync(true); }

    private Task PowerAsync(bool restart)
    {
        return RunAsync(async () =>
        {
            string action = restart ? "Restart" : "Shutdown";

            bool confirmed = await DisplayAlertAsync(action, $"{action} OpenBench?", "Confirm", "Cancel");

            if (!confirmed) return "Cancelled.";

            StatusText.Text = "Power state unknown";
            StatusText.TextColor = Color.FromArgb("#98A3AD");

            if (restart) await _service.RestartAsync();
            else await _service.ShutdownAsync();

            StatusText.Text = $"{action} requested";

            return $"{action} command sent.";
        });
    }

    private async void ShareKey_Clicked(object? sender, EventArgs e)
    {
        await RunAsync(async () =>
        {
            string publicKey = await _service.GetPublicKeyAsync();

            await Share.Default.RequestAsync(new ShareTextRequest
            {
                Title = "CM Core SSH public key",
                Text = publicKey
            });

            return "Authorize the public key on OpenBench.";
        });
    }

    private async Task RunAsync(Func<Task<string>> action)
    {
        if (_busy) return;

        _busy = true;
        Controls.IsEnabled = false;
        MoreButton.IsEnabled = false;

        FeedbackText.Text = "Working...";
        FeedbackText.TextColor = Color.FromArgb("#98A3AD");

        try
        {
            FeedbackText.Text = await action();
            FeedbackText.TextColor = Color.FromArgb("#90EE90");
        }
        catch (Exception ex)
        {
            FeedbackText.Text = ex.Message;
            FeedbackText.TextColor = Color.FromArgb("#FF6347");
        }
        finally
        {
            _busy = false;
            Controls.IsEnabled = true;
            MoreButton.IsEnabled = true;
        }
    }

    private async void MediaRefresh_Clicked(object? sender, EventArgs e) { await UpdateMediaAsync(); }
    private async void Media_Clicked(object? sender, EventArgs e)
    {
        if (sender is Button button && button.CommandParameter is string action) { await UpdateMediaAsync(action); }
    }
    private Task UpdateMediaAsync(string? action = null)
    {
        return RunAsync(async () =>
        {
            try
            {
                var media = await _service.GetMediaAsync(action);

                TrackText.Text = media.Track;
                MediaStatusText.Text = media.Status;
                MediaStatusText.TextColor = Color.FromArgb("#03D0D0");

                PlayPauseButton.Text = media.Status == "Playing" ? "\u23F8\uFE0E" : "\u25B6\uFE0E";

                return "Media information updated.";
            }
            catch
            {
                TrackText.Text = "Media unavailable";
                MediaStatusText.Text = "Not confirmed";
                MediaStatusText.TextColor = Color.FromArgb("#98A3AD");

                throw;
            }
        });
    }

    private async void HardwareRefresh_Clicked(object? sender, EventArgs e)
    {
        await RunAsync(async () =>
        {
            HardwareUpdatedText.Text = "Refreshing...";

            try
            {
                var hardware = await _service.GetHardwareAsync();

                CpuText.Text = $"{hardware.CpuPercent:F0}% · {FormatTemperature(hardware.CpuTemp)}";
                MemoryText.Text = $"{hardware.MemoryUsedGiB:F1} / {hardware.MemoryTotalGiB:F1} GiB · {hardware.MemoryPercent:F0}%";
                GpuText.Text = hardware.GpuPercent is double gpu ? $"{gpu:F0}% · {FormatTemperature(hardware.GpuTemp)}" : "Unavailable";
                StorageText.Text = $"{hardware.StorageUsedGiB:F0} / {hardware.StorageTotalGiB:F0} GiB · {hardware.StoragePercent:F0}%";

                CpuBar.Progress = Math.Clamp(hardware.CpuPercent / 100, 0, 1);
                MemoryBar.Progress = Math.Clamp(hardware.MemoryPercent / 100, 0, 1);
                GpuBar.Progress = Math.Clamp((hardware.GpuPercent ?? 0) / 100, 0, 1);
                StorageBar.Progress = Math.Clamp(hardware.StoragePercent / 100, 0, 1);

                HardwareUpdatedText.Text = $"Last updated: {DateTime.Now:h:mm:ss tt}";

                return "Hardware information updated.";
            }
            catch
            {
                HardwareUpdatedText.Text = "Refresh failed. Readings may be outdated.";
                throw;
            }
        });
    }
    private static string FormatTemperature(double? temperature) { return temperature.HasValue ? $"{temperature.Value:F0}°C" : "—"; }

    private async void Console_Clicked(object? sender, EventArgs e)
    {
        await RunAsync(async () =>
        {
            bool authenticated = await DeviceAuthenticationService.AuthenticateAsync("OpenBench");
            if (!authenticated) return "Console access cancelled or unavailable.";

            await Navigation.PushModalAsync( new CommandConsolePage());

            return "Console opened.";
        });
    }
}

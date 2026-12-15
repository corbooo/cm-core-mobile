using CMCore.Mobile.Services;

namespace CMCore.Mobile.Views;

public partial class WindowsPage : ContentPage
{
    private readonly WindowsService _service = new();

    private bool _busy;

    public WindowsPage()
    {
        InitializeComponent();
    }
    
    private async void Back_Clicked(object? sender, EventArgs e) { if (!_busy) await Navigation.PopAsync(); }
    protected override bool OnBackButtonPressed() { return _busy || base.OnBackButtonPressed(); }

    private async void Refresh_Clicked(object? sender, EventArgs e)
    {
        await RunAsync(async () =>
        {
            SetStatus("Checking...", "#98A3AD");

            try
            {
                string username = await _service.GetStatusAsync();

                SetStatus("● Connected", "#90EE90");

                return $"Connected as {username}.";
            }
            catch
            {
                SetStatus("● Not connected", "#FF6347");
                throw;
            }
        });
    }

    private async void Wake_Clicked(object? sender, EventArgs e)
    {
        await RunAsync(async () =>
        {
            await _service.WakeAsync();

            SetStatus("Wake requested", "#98A3AD");

            return "Wake packet sent. Refresh once awake.";
        });
    }

    private async void Sleep_Clicked(object? sender, EventArgs e)
    {
        await RunAsync(async () =>
        {
            bool confirmed = await DisplayAlertAsync("Sleep", "Put your Windows workstation to sleep?", "Confirm", "Cancel");

            if (!confirmed) return "Cancelled.";

            SetStatus("Power state unknown", "#98A3AD");

            try
            {
                await _service.SleepAsync();
            }
            catch (Renci.SshNet.Common.SshOperationTimeoutException)
            {
                SetStatus("Sleep not confirmed", "#98A3AD");
                throw new InvalidOperationException("Sleep may have started. Refresh or use Wake.");
            }
            catch (Renci.SshNet.Common.SshConnectionException)
            {
                SetStatus("Sleep not confirmed", "#98A3AD");
                throw new InvalidOperationException("Connection lost. Sleep not confirmed; refresh or use Wake.");
            }

            SetStatus("Sleep requested", "#98A3AD");

            return "Sleep command sent.";
        });
    }

    private void SetStatus(string text, string color)
    {
        StatusText.Text = text;
        StatusText.TextColor = Color.FromArgb(color);
    }

    private async Task RunAsync(Func<Task<string>> action)
    {
        if (_busy) return;

        _busy = true;
        Controls.IsEnabled = false;

        FeedbackText.Text = "Working...";
        FeedbackText.TextColor = Color.FromArgb("#98A3AD");

        try
        {
            FeedbackText.Text = await action();
            FeedbackText.TextColor = Color.FromArgb("#90EE90");
        }
        catch (Exception ex)
        {
            FeedbackText.Text = UserFeedback.Message(ex);
            FeedbackText.TextColor = Color.FromArgb("#FF6347");
        }
        finally
        {
            _busy = false;
            Controls.IsEnabled = true;
        }
    }

    private async void HardwareRefresh_Clicked(object? sender, EventArgs e)
    {
        await RunAsync(async () =>
        {
            HardwareUpdatedText.Text = "Refreshing...";

            try
            {
                var hardware = await _service.GetHardwareAsync();
                CpuText.Text = $"{hardware.CpuPercent:F0}%";
                MemoryText.Text = $"{hardware.MemoryUsedGiB:F1} / {hardware.MemoryTotalGiB:F1} GiB · {hardware.MemoryPercent:F0}%";

                string gpuTemp = hardware.GpuTemp is double temp ? $"{temp:F0}°C" : "—";
                GpuText.Text = hardware.GpuPercent is double gpu ? $"{gpu:F0}% · {gpuTemp}" : "Unavailable";
                StorageText.Text =  $"{hardware.StorageUsedGiB:F0} / {hardware.StorageTotalGiB:F0} GiB · {hardware.StoragePercent:F0}%";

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
    private async void Console_Clicked(object? sender, EventArgs e)
    {
        await RunAsync(async () =>
        {
            bool authenticated = await DeviceAuthenticationService.AuthenticateAsync("Windows");

            if (!authenticated) return "Console access cancelled or unavailable.";

            await Navigation.PushModalAsync(new CommandConsolePage(isWindows: true));

            return "Console opened.";
        });
    }
}

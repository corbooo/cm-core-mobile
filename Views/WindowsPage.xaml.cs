using CMCore.Mobile.Services;

namespace CMCore.Mobile.Views;

public partial class WindowsPage : ContentPage
{
    private readonly WindowsService _service = new();

    private bool _busy;
    private bool _sleepPending;
    private bool _wakePending;
    private bool _wakeRequestedDuringSleep;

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
        if (_wakePending || (_busy && !_sleepPending)) return;

        if (!_sleepPending)
        {
            await RunAsync(async () =>
            {
                await _service.WakeAsync();

                SetStatus("Wake requested", "#98A3AD");

                return "Wake packet sent. Refresh once awake.";
            });

            return;
        }

        _wakePending = true;
        _wakeRequestedDuringSleep = true;
        WakeButton.IsEnabled = false;

        try
        {
            await _service.WakeAsync();

            SetStatus("Wake requested", "#98A3AD");

            FeedbackText.Text = "Wake packet sent.";
            FeedbackText.TextColor = Color.FromArgb("#90EE90");
        }
        catch (Exception ex)
        {
            _wakeRequestedDuringSleep = false;

            FeedbackText.Text = UserFeedback.Message(ex);
            FeedbackText.TextColor = Color.FromArgb("#FF6347");
        }
        finally
        {
            _wakePending = false;
            WakeButton.IsEnabled = true;
        }
    }

    private async void Sleep_Clicked(object? sender, EventArgs e)
    {
        if (_busy || _wakePending) return;

        _busy = true;

        try
        {
            bool confirmed = await DisplayAlertAsync("Sleep", "Put your Windows workstation to sleep?", "Confirm", "Cancel");

            if (!confirmed) return;

            _sleepPending = true;
            _wakeRequestedDuringSleep = false;

            SleepButton.IsEnabled = false;
            StatusRefreshButton.IsEnabled = false;
            HardwareRefreshButton.IsEnabled = false;
            ConsoleButton.IsEnabled = false;

            SetStatus("Sleep requested", "#98A3AD");

            FeedbackText.Text = "Sending sleep command...";
            FeedbackText.TextColor = Color.FromArgb("#98A3AD");

            await _service.SleepAsync();

            if (!_wakeRequestedDuringSleep) FeedbackText.Text = "Sleep command completed.";
        }
        catch (Exception ex)
        {
            if (!_wakeRequestedDuringSleep)
            {
                SetStatus("Power state unknown", "#98A3AD");

                FeedbackText.Text = ex is Renci.SshNet.Common.SshOperationTimeoutException or Renci.SshNet.Common.SshConnectionException ? "Sleep may have started. Refresh or use Wake." : UserFeedback.Message(ex);
                FeedbackText.TextColor = Color.FromArgb("#98A3AD");
            }
        }
        finally
        {
            _sleepPending = false;
            _busy = false;

            SleepButton.IsEnabled = true;
            StatusRefreshButton.IsEnabled = true;
            HardwareRefreshButton.IsEnabled = true;
            ConsoleButton.IsEnabled = true;
        }
    }

    private void SetStatus(string text, string color)
    {
        StatusText.Text = text;
        StatusText.TextColor = Color.FromArgb(color);
    }

    private async Task RunAsync(Func<Task<string>> action)
    {
        if (_busy || _wakePending) return;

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

using CMCore.Mobile.Services;
using CMCore.Mobile.Components;

namespace CMCore.Mobile;

public partial class MainPage : ContentPage
{
    private readonly WindowsService _windowsService = new();
    private readonly OpenBenchService _openBenchService = new();
    private readonly SamsungTvService _tvService = new();
    private readonly OperationRunner _operations = new();

    public MainPage()
    {
        InitializeComponent();
    }

    private async void Refresh_Clicked(object? sender, EventArgs e)
    {
        await _operations.RunAsync(
            DashboardControls,
            DashboardFeedback,
            async () =>
            {
                foreach (var status in new[] { WindowsStatus, OpenBenchStatus, TvStatus })
                {
                    status.Text = "Checking...";
                    status.TextColor = StatusColors.Neutral;
                }

                if (!DeviceDiscoveryService.IsOnHomeNetwork())
                {
                    foreach (var status in new[] { WindowsStatus, OpenBenchStatus, TvStatus }) status.Text = "Not checked";

                    throw new InvalidOperationException("Connect to your home Wi-Fi.");
                }

                await Task.WhenAll(
                    RefreshDeviceAsync(WindowsStatus, async () => { await _windowsService.GetStatusAsync(); return true; }),
                    RefreshDeviceAsync(OpenBenchStatus, async () => { await _openBenchService.GetStatusAsync(); return true; }),
                    RefreshDeviceAsync(TvStatus, _tvService.IsAvailableAsync)
                );

                return $"Last checked: {DateTime.Now:h:mm:ss tt}";
            });
    }

    private async Task RefreshDeviceAsync(Label label, Func<Task<bool>> check)
    {
        try { SetStatus(label, await check()); }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Device check failed: {ex.GetType().Name}");
            SetStatus(label, false);
        }
    }

    private void SetStatus(Label label, bool reachable)
    {
        label.Text = reachable ? "● Available" : "● Unavailable";
        label.TextColor = Color.FromArgb(reachable ? "#90EE90" : "#FF6347");
    }

    private async void Settings_Clicked(object? sender, EventArgs e) { await Navigation.PushAsync( new Views.SettingsPage(_tvService)); }

    private async void Windows_Clicked(object? sender, EventArgs e) { await Navigation.PushAsync(new Views.WindowsPage()); }
    private async void OpenBench_Clicked(object? sender, EventArgs e) { await Navigation.PushAsync(new Views.OpenBenchPage()); }
    private async void OpenTvRemote_Clicked(object? sender, EventArgs e) { await Navigation.PushAsync(new Views.TvRemotePage(_tvService)); }

    private async void StartupAll_Clicked(object? sender, EventArgs e) { await RunPowerGroupAsync(true); }
    private async void ShutdownAll_Clicked(object? sender, EventArgs e) { await RunPowerGroupAsync(false); }

    private Task RunPowerGroupAsync(bool startup)
    {
        return _operations.RunAsync(
            DashboardControls,
            DashboardFeedback,
            async () =>
            {
                if (!DeviceDiscoveryService.IsOnHomeNetwork()) throw new InvalidOperationException("Connect to your home Wi-Fi.");

                if (!startup)
                {
                    bool confirmed = await DisplayAlertAsync("Shutdown All", "Sleep Windows, shut down OpenBench and toggle the TV if reachable? If the TV just turned off, wait before repeating.", "Shutdown All", "Cancel");

                    if (!confirmed) return "Cancelled.";
                }

                await Task.WhenAll(
                    RequestPowerAsync(WindowsStatus, startup ? _windowsService.WakeAsync : _windowsService.SleepAsync, startup ? "Wake requested" : "Sleep requested"),
                    RequestPowerAsync( OpenBenchStatus, startup ? _openBenchService.WakeAsync : _openBenchService.ShutdownAsync, startup ? "Wake requested" : "Shutdown requested"),
                    startup
                        ? RequestPowerAsync(TvStatus, _tvService.WakeAsync, "Wake requested")
                        : RequestPowerAsync(TvStatus, async () => await _tvService.PowerOffAsync() ? "Power toggle sent" : "Unavailable — not sent")
                );

                return "Power operations finished. Refresh to verify.";
            });
    }
    private Task RequestPowerAsync(Label status, Func<Task> action, string requestedStatus)
    {
        return RequestPowerAsync(status, async () =>
        {
            await action();
            return requestedStatus;
        });
    }

    private async Task RequestPowerAsync(Label status, Func<Task<string>> action)
    {
        status.Text = "Sending request...";
        status.TextColor = StatusColors.Neutral;

        try
        {
            status.Text = await action();
            status.TextColor = StatusColors.Neutral;
        }
        catch (Exception ex)
        {
            status.Text = $"Unconfirmed: {UserFeedback.Message(ex)}";
            status.TextColor = StatusColors.Error;
        }
    }
}
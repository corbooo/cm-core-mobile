using CMCore.Mobile.Services;

namespace CMCore.Mobile;

public partial class MainPage : ContentPage
{
    private readonly WindowsService _windowsService = new();
    private readonly OpenBenchService _openBenchService = new();
    private readonly SamsungTvService _tvService = new();

    public MainPage()
    {
        InitializeComponent();
    }

    private async void Refresh_Clicked(object? sender, EventArgs e)
    {
        RefreshButton.IsEnabled = false;

        WindowsStatus.Text = "Checking...";
        OpenBenchStatus.Text = "Checking...";
        TvStatus.Text = "Checking...";

        try
        {
            await Task.WhenAll(
                RefreshDeviceAsync(WindowsStatus, async () => { await _windowsService.GetStatusAsync(); return true; }),
                RefreshDeviceAsync(OpenBenchStatus, async () => { await _openBenchService.GetStatusAsync(); return true; }),
                RefreshDeviceAsync(TvStatus, _tvService.IsAvailableAsync)
            );
        }
        finally { RefreshButton.IsEnabled = true; }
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

    private async void Settings_Clicked(object? sender, EventArgs e) { await Navigation.PushAsync(new Views.SettingsPage()); }

    private async void Windows_Clicked(object? sender, EventArgs e) { await Navigation.PushAsync(new Views.WindowsPage()); }
    private async void OpenBench_Clicked(object? sender, EventArgs e) { await Navigation.PushAsync(new Views.OpenBenchPage()); }
    private async void OpenTvRemote_Clicked(object? sender, EventArgs e) { await Navigation.PushAsync(new Views.TvRemotePage(_tvService)); }
}
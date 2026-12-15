using CMCore.Mobile.Services;

using CMCore.Mobile.Models;

namespace CMCore.Mobile;

public partial class MainPage : ContentPage
{
    private readonly NetworkService _networkService = new();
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
            var tv = _networkService.IsReachableAsync( DeviceSettings.TvHost, 8002);
            bool windows = await CheckComputerAsync( _windowsService.GetStatusAsync);

            SetStatus(WindowsStatus, windows);

            bool linux = await CheckComputerAsync(_openBenchService.GetStatusAsync);

            SetStatus(OpenBenchStatus, linux);
            SetStatus(TvStatus, await tv);
        }
        finally { RefreshButton.IsEnabled = true; }
    }

    private static async Task<bool> CheckComputerAsync(Func<Task<string>> check)
    {
        try { await check(); return true; }
        catch { return false; }
    }

    private void SetStatus(Label label, bool reachable)
    {
        label.Text = reachable ? "● Available" : "● Unavailable";
        label.TextColor = Color.FromArgb(reachable ? "#90EE90" : "#FF6347");
    }

    private async void Windows_Clicked(object? sender, EventArgs e) { await Navigation.PushAsync(new Views.WindowsPage()); }
    private async void OpenBench_Clicked(object? sender, EventArgs e) { await Navigation.PushAsync(new Views.OpenBenchPage()); }
    private async void OpenTvRemote_Clicked(object? sender, EventArgs e) { await Navigation.PushAsync(new Views.TvRemotePage(_tvService)); }
}
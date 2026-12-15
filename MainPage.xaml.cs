using CMCore.Mobile.Services;

using CMCore.Mobile.Models;

namespace CMCore.Mobile;

public partial class MainPage : ContentPage
{
    private readonly NetworkService _networkService = new();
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
        var windows = _networkService.IsReachableAsync(DeviceSettings.WindowsHost, 22);
        var linux = _networkService.IsReachableAsync(DeviceSettings.OpenBenchHost, 22);
        var tv = _networkService.IsReachableAsync(DeviceSettings.TvHost, 8002);

        await Task.WhenAll(windows, linux, tv);

        SetStatus(WindowsStatus, await windows);
        SetStatus(OpenBenchStatus, await linux);
        SetStatus(TvStatus, await tv);
    }
    finally { RefreshButton.IsEnabled = true; }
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
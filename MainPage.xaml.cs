using CMCore.Mobile.Services;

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

        OpenBenchStatus.Text = "Checking...";
        TvStatus.Text = "Checking...";

        try
        {
            var linux = _networkService.IsReachableAsync("10.0.13.220", 22);
            var tv = _networkService.IsReachableAsync("10.0.13.219", 8002);

            await Task.WhenAll(linux, tv);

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

    private async void TvKey_Clicked(object? sender, EventArgs e)
    {
        if (sender is not Button button || button.CommandParameter is not string key) return;

        button.IsEnabled = false;

        try { await _tvService.SendKeyAsync(key); }
        catch (Exception ex) { await DisplayAlertAsync("TV Error", ex.Message, "OK"); }
        finally { button.IsEnabled = true; }
    }
}
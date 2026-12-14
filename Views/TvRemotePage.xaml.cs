
using CMCore.Mobile.Services;

namespace CMCore.Mobile.Views;

public partial class TvRemotePage : ContentPage
{
    private readonly SamsungTvService _tvService;
    private bool _busy;

    public TvRemotePage(SamsungTvService tvService)
    {
        InitializeComponent();
        _tvService = tvService;
    }

    private async void Back_Clicked(object? sender, EventArgs e) { if (!_busy) await Navigation.PopAsync(); }

    private async void Key_Clicked(object? sender, EventArgs e)
    {
        if (sender is Button button &&button.CommandParameter is string key)
        {
            await RunAsync(() => _tvService.SendKeyAsync(key), $"{button.Text} command sent.");
        }
    }

    private async void Wake_Clicked(object? sender, EventArgs e)
    {
        await RunAsync(_tvService.WakeAsync, "Wake requested.");
    }

    private async Task RunAsync(Func<Task> action, string message)
    {
        if (_busy) return;

        _busy = true;
        RemoteControls.IsEnabled = false;
        FeedbackText.Text = "Working...";

        try
        {
            await action();
            FeedbackText.Text = message;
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
            RemoteControls.IsEnabled = true;
        }
    }
}

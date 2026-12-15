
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

    protected override bool OnBackButtonPressed() { return _busy || base.OnBackButtonPressed(); }
    private async void Back_Clicked(object? sender, EventArgs e) { if (!_busy) await Navigation.PopAsync(); }
    private async void Key_Clicked(object? sender, EventArgs e)
    {
        if (sender is Button button && button.CommandParameter is string key)
        {
            await RunAsync(async () =>
            {
                await _tvService.SendKeyAsync(key);
                if (key == "KEY_POWER") CurrentVolumeText.Text = "—";

                return $"{button.Text} command sent.";
            });
        }
    }
    private async void Wake_Clicked(object? sender, EventArgs e)
    {
        await RunAsync(async () =>
        {
            await _tvService.WakeAsync();
            return "Wake requested.";
        });
    }
    private async void RefreshVolume_Clicked(object? sender, EventArgs e) { await RefreshVolumeAsync(); }
    private Task RefreshVolumeAsync()
    {
        return RunAsync(async () =>
        {
            CurrentVolumeText.Text = "—";
            int volume = await _tvService.GetVolumeAsync();
            UpdateVolume(volume);

            return "Volume refreshed.";
        });
    }
    private async void VolumeDown_Clicked(object? sender, EventArgs e) { await ChangeVolumeAsync(-1, true); }
    private async void VolumeUp_Clicked(object? sender, EventArgs e) { await ChangeVolumeAsync(1, true); }
    private async void ApplyVolume_Clicked(object? sender, EventArgs e) { await ChangeVolumeAsync( (int)Math.Round(VolumeSlider.Value), false); }
    private void VolumeSlider_Changed(object? sender, ValueChangedEventArgs e) { if (TargetVolumeText != null) { TargetVolumeText.Text = $"Selected: {(int)Math.Round(e.NewValue)}"; } }

    private Task ChangeVolumeAsync(int value, bool relative)
    {
        return RunAsync(async () =>
        {
            CurrentVolumeText.Text = "—";

            var result = await _tvService.ChangeVolumeAsync( value, relative, ConfirmVolumeAsync);

            UpdateVolume(result.Volume);

            return result.Cancelled ? "Volume change cancelled." : $"Volume: {result.Volume}";
        });
    }

    private Task<bool> ConfirmVolumeAsync(int current, int desired)
    {
        return DisplayAlertAsync(
            "Confirm volume",
            $"Increase volume from {current} to {desired}?",
            "Increase",
            "Cancel");
    }

    private void UpdateVolume(int volume)
    {
        CurrentVolumeText.Text = volume.ToString();
        VolumeSlider.Value = volume;
        TargetVolumeText.Text = $"Selected: {volume}";
    }

    private async Task RunAsync(Func<Task<string>> action)
    {
        if (_busy) return;

        _busy = true;

        RemoteControls.IsEnabled = false;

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

            RemoteControls.IsEnabled = true;
        }
    }
}

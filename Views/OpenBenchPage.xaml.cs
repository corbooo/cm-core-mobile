using CMCore.Mobile.Services;
using CMCore.Mobile.Components;

namespace CMCore.Mobile.Views;

public partial class OpenBenchPage : ContentPage
{
    private readonly OpenBenchService _service = new();
    private readonly OperationRunner _operations = new();

    private bool _busy => _operations.IsBusy;

    public OpenBenchPage()
    {
        InitializeComponent();
    }

    private async void Back_Clicked(object? sender, EventArgs e) { if (!_busy) await Navigation.PopAsync(); }
    protected override bool OnBackButtonPressed() { return _busy || base.OnBackButtonPressed(); }
    private async void Refresh_Clicked(object? sender, EventArgs e)
    {
        await RunAsync(async () =>
        {
            StatusText.Text = "Checking...";
            StatusText.TextColor = StatusColors.Neutral;

            try
            {
                string hostname = await _service.GetStatusAsync();

                StatusText.Text = "● Connected";
                StatusText.TextColor = StatusColors.Success;

                return $"Connected to {hostname}.";
            }
            catch
            {
                StatusText.Text = "● Not connected";
                StatusText.TextColor = StatusColors.Error;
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
            StatusText.TextColor = StatusColors.Neutral;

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
            StatusText.TextColor = StatusColors.Neutral;

            try
            {
                if (restart) await _service.RestartAsync();
                else await _service.ShutdownAsync();
            }
            catch (Exception ex) when (ex is Renci.SshNet.Common.SshOperationTimeoutException or Renci.SshNet.Common.SshConnectionException)
            {
                StatusText.Text = "Power state unknown";
                StatusText.TextColor = StatusColors.Neutral;

                return $"{action} not confirmed. Refresh to verify.";
            }

            StatusText.Text = $"{action} requested";

            return $"{action} command sent.";
        });
    }

    private Task RunAsync(Func<Task<string>> action) { return _operations.RunAsync(Controls, FeedbackText, action); }
    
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

                bool playing = media.Status == "Playing";
                PlayPauseButton.ImageSource = playing ? "media_pause.png" : "media_play.png";

                SemanticProperties.SetDescription(PlayPauseButton, playing ? "Pause" : "Play");

                return "Media information updated.";
            }
            catch
            {
                TrackText.Text = "Media unavailable";
                MediaStatusText.Text = "Not confirmed";
                MediaStatusText.TextColor = StatusColors.Neutral;
                PlayPauseButton.ImageSource = "media_play.png";
                SemanticProperties.SetDescription(PlayPauseButton, "Play or pause");

                throw;
            }
        });
    }

    private async void HardwareRefresh_Clicked(object? sender, EventArgs e)
    {
        await RunAsync(async () =>
        {
            Hardware.ShowRefreshing();

            try
            {
                Hardware.Update(await _service.GetHardwareAsync());

                return "Hardware information updated.";
            }
            catch
            {
                Hardware.ShowError();
                throw;
            }
        });
    }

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

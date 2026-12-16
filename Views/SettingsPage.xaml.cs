using CMCore.Mobile.Services;

namespace CMCore.Mobile.Views;

public partial class SettingsPage : ContentPage
{
    private readonly SamsungTvService _tvService;
    private readonly ConnectionDiagnosticsService _diagnostics;

    private bool _busy;

    public SettingsPage(SamsungTvService tvService)
    {
        InitializeComponent();

        _tvService = tvService;
        _diagnostics = new ConnectionDiagnosticsService(tvService);

        VersionText.Text = $"CM Core · v{AppInfo.Current.VersionString}";
    }

    private async void Back_Clicked(object? sender, EventArgs e) { if (!_busy) await Navigation.PopAsync(); }
    protected override bool OnBackButtonPressed() => _busy || base.OnBackButtonPressed();

    private async void ShareKey_Clicked(object? sender, EventArgs e)
    {
        if (_busy) return;
        _busy = true;
        ShareKeyButton.IsEnabled = false;
        try
        {
            string key = await SshIdentityService.GetPublicKeyAsync();
            await Share.Default.RequestAsync(new ShareTextRequest
            {
                Title = "CM Core SSH public key",
                Text = key
            });
            FeedbackText.Text = "Authorize this public key on both computers.";
        }
        catch (Exception ex) { FeedbackText.Text = UserFeedback.Message(ex); }
        finally
        {
            ShareKeyButton.IsEnabled = true;
            _busy = false;
        }
    }
    private async void Diagnostics_Clicked(object? sender, EventArgs e)
    {
        if (_busy) return;

        _busy = true;
        DiagnosticsButton.IsEnabled = false;

        try
        {
            DiagnosticsText.Text = "Checking connections...";
            DiagnosticsText.Text = await _diagnostics.RunAsync();
        }
        catch (Exception ex) { DiagnosticsText.Text = UserFeedback.Message(ex); }
        finally
        {
            DiagnosticsButton.IsEnabled = true;
            _busy = false;
        }
    }

    private async void ResetTvPairing_Clicked(object? sender, EventArgs e)
    {
        if (_busy) return;

        _busy = true;

        try
        {
            bool confirmed = await DisplayAlertAsync("Reset TV pairing", "Remove this phone's saved TV authorization? Your SSH keys will not be affected.", "Reset", "Cancel");

            if (!confirmed) return;

            _tvService.ResetPairing();

            FeedbackText.Text = "TV token cleared. Open the remote to pair again.";

            DiagnosticsText.Text = "Run diagnostics to refresh.";
        }
        catch (Exception ex) { FeedbackText.Text = UserFeedback.Message(ex); }
        finally { _busy = false; }
    }
}

using CMCore.Mobile.Services;

namespace CMCore.Mobile.Views;

public partial class SettingsPage : ContentPage
{
    private readonly OpenBenchService _service = new();
    private bool _busy;

    public SettingsPage()
    {
        InitializeComponent();
        VersionText.Text = $"CM Core · v{AppInfo.Current.VersionString}";
    }

    private async void Back_Clicked(object? sender, EventArgs e)
    {
        if (!_busy) await Navigation.PopAsync();
    }

    protected override bool OnBackButtonPressed() => _busy || base.OnBackButtonPressed();

    private async void ShareKey_Clicked(object? sender, EventArgs e)
    {
        if (_busy) return;
        _busy = true;
        ShareKeyButton.IsEnabled = false;
        try
        {
            string key = await _service.GetPublicKeyAsync();
            await Share.Default.RequestAsync(new ShareTextRequest
            {
                Title = "CM Core SSH public key",
                Text = key
            });
            FeedbackText.Text = "Authorize this public key on both computers.";
        }
        catch (Exception ex)
        {
            FeedbackText.Text = UserFeedback.Message(ex);
        }
        finally
        {
            ShareKeyButton.IsEnabled = true;
            _busy = false;
        }
    }
}

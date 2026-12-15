using CMCore.Mobile.Services;
using CMCore.Mobile.Components;

namespace CMCore.Mobile.Views;

public partial class WindowsPage : ContentPage
{
    private readonly WindowsService _service = new();
    private readonly OperationRunner _operations = new();

    private bool _sleepBusy;

    private bool _busy => _operations.IsBusy || _sleepBusy;
    private bool _sleepPending;
    private bool _wakePending;
    private bool _wakeRequestedDuringSleep;

    public WindowsPage()
    {
        InitializeComponent();
    }
    
    private async void Back_Clicked(object? sender, EventArgs e) { if (!_busy && !_wakePending) await Navigation.PopAsync(); }

    protected override bool OnBackButtonPressed() { return _busy || _wakePending || base.OnBackButtonPressed(); }

    private async void Refresh_Clicked(object? sender, EventArgs e)
    {
        await RunAsync(async () =>
        {
            SetStatus("Checking...", StatusColors.Neutral);

            try
            {
                string username = await _service.GetStatusAsync();

                SetStatus("● Connected", StatusColors.Success);

                return $"Connected as {username}.";
            }
            catch
            {
                SetStatus("● Not connected", StatusColors.Error);
                throw;
            }
        });
    }

    private async void Wake_Clicked(object? sender, EventArgs e)
    {
        if (_wakePending || (_busy && !_sleepPending)) return;

        if (!_sleepPending)
        {
            await RunAsync(async () =>
            {
                await _service.WakeAsync();

                SetStatus("Wake requested", StatusColors.Neutral);

                return "Wake packet sent. Refresh once awake.";
            });

            return;
        }

        _wakePending = true;
        _wakeRequestedDuringSleep = true;
        WakeButton.IsEnabled = false;

        try
        {
            await _service.WakeAsync();

            SetStatus("Wake requested", StatusColors.Neutral);

            FeedbackText.Text = "Wake packet sent.";
            FeedbackText.TextColor = StatusColors.Success;
        }
        catch (Exception ex)
        {
            _wakeRequestedDuringSleep = false;

            FeedbackText.Text = UserFeedback.Message(ex);
            FeedbackText.TextColor = StatusColors.Error;
        }
        finally
        {
            _wakePending = false;
            WakeButton.IsEnabled = true;
        }
    }

    private async void Sleep_Clicked(object? sender, EventArgs e)
    {
        if (_busy || _wakePending) return;

        _sleepBusy = true;

        try
        {
            bool confirmed = await DisplayAlertAsync("Sleep", "Put your Windows workstation to sleep?", "Confirm", "Cancel");

            if (!confirmed) return;

            _sleepPending = true;
            _wakeRequestedDuringSleep = false;

            SleepButton.IsEnabled = false;
            StatusRefreshButton.IsEnabled = false;
            Hardware.IsEnabled = false;
            ConsoleButton.IsEnabled = false;

            SetStatus("Sleep requested", StatusColors.Neutral);

            FeedbackText.Text = "Sending sleep command...";
            FeedbackText.TextColor = StatusColors.Neutral;

            await _service.SleepAsync();

            if (!_wakeRequestedDuringSleep) FeedbackText.Text = "Sleep command completed.";
        }
        catch (Exception ex)
        {
            if (!_wakeRequestedDuringSleep)
            {
                SetStatus("Power state unknown", StatusColors.Neutral);

                FeedbackText.Text = ex is Renci.SshNet.Common.SshOperationTimeoutException or Renci.SshNet.Common.SshConnectionException ? "Sleep may have started. Refresh or use Wake." : UserFeedback.Message(ex);
                FeedbackText.TextColor = StatusColors.Neutral;
            }
        }
        finally
        {
            _sleepPending = false;
            _sleepBusy = false;

            SleepButton.IsEnabled = true;
            StatusRefreshButton.IsEnabled = true;
            Hardware.IsEnabled = true;
            ConsoleButton.IsEnabled = true;
        }
    }

    private void SetStatus(string text, Color color)
    {
        StatusText.Text = text;
        StatusText.TextColor = color;
    }

    private Task RunAsync(Func<Task<string>> action)
    {
        if (_busy || _wakePending) return Task.CompletedTask;

        return _operations.RunAsync(Controls, FeedbackText, action);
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
            bool authenticated = await DeviceAuthenticationService.AuthenticateAsync("Windows");

            if (!authenticated) return "Console access cancelled or unavailable.";

            await Navigation.PushModalAsync(new CommandConsolePage(isWindows: true));

            return "Console opened.";
        });
    }
}

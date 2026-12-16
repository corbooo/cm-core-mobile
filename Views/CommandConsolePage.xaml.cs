using Android.Views;
using Renci.SshNet.Common;

using CMCore.Mobile.Models;
using CMCore.Mobile.Services;
using CMCore.Mobile.Components;

namespace CMCore.Mobile.Views;

public partial class CommandConsolePage : ContentPage
{
    private readonly SshService _sshService;

    private readonly string _deviceName;
    private readonly string _username;
    private readonly bool _isWindows;
    private CancellationTokenSource? _commandCancellation;
    private readonly List<string> _history = new();

    private int _historyIndex;
    private string _draft = "";
    private bool _busy;
    private bool _locked;
    private bool _authenticating;

    private const int MaxOutputLength = 60000;
    private const int MaxHistory = 50;

    public CommandConsolePage(bool isWindows = false)
    {
        _isWindows = isWindows;
        _deviceName = isWindows ? "Windows" : "OpenBench";
        _username = isWindows ? DeviceSettings.WindowsUser : DeviceSettings.OpenBenchUser;
        _sshService = new SshService(_username, isWindows ? DeviceSettings.WindowsFingerprint : DeviceSettings.OpenBenchFingerprint);

        InitializeComponent();

        DeviceNameText.Text = _deviceName;
        PromptText.Text = isWindows ? ">" : "$";

        ResetOutput();
    }

    private void ResetOutput() { OutputText.Text = $"CM Core SSH Console — {_deviceName}\n" + $"{_username}@{_deviceName}\n" + "Independent command execution.\n\n"; }
    private async void Run_Clicked(object? sender, EventArgs e)
    {
        if (_locked)
        {
            await UnlockConsoleAsync();
            return;
        }

        if (_busy)
        {
            if (_commandCancellation != null)
            {
                RunButton.IsEnabled = false;
                StatusText.Text = "Cancelling...";

                await _commandCancellation.CancelAsync();
            }

            return;
        }

        string command = CommandInput.Text?.Trim() ?? "";

        if (string.IsNullOrWhiteSpace(command)) return;

        if (command == "clear")
        {
            ResetOutput();
            CommandInput.Text = "";
            return;
        }

        if (command == "exit")
        {
            await Navigation.PopModalAsync();
            return;
        }

        AddHistory(command);

        CommandInput.Text = "";

        using var cancellation = new CancellationTokenSource();
        _commandCancellation = cancellation;

        SetBusy(true);

        string prompt = _isWindows ? $"{_username}@windows>" : $"{_username}@openbench:~$";
        AppendOutput($"{prompt} {command}\n");

        try
        {
            var result = await _sshService.ExecuteCommandAsync(command, TimeSpan.FromSeconds(30), cancellation.Token);

            // A command can complete just as the console is locked or cancelled.
            // Never repopulate the cleared console with a late result.
            if (_locked) return;
            cancellation.Token.ThrowIfCancellationRequested();

            if (!string.IsNullOrEmpty(result.Output)) AppendOutput(result.Output.TrimEnd('\r', '\n') + "\n");
            if (!string.IsNullOrEmpty(result.Error)) AppendOutput("[stderr]\n" + result.Error.TrimEnd('\r', '\n') + "\n");

            string exitCode = result.ExitCode?.ToString() ?? "Unknown";

            AppendOutput($"[Exit: {exitCode} | {result.Duration.TotalSeconds:F2}s]\n\n");

            StatusText.Text = result.ExitCode == 0 ? "Completed" : $"Exit: {exitCode}";
            StatusText.TextColor = Color.FromArgb(result.ExitCode == 0 ? "#90EE90" : "#FF6347");
        }
        catch (OperationCanceledException)
        {
            if (_locked) return;
            AppendOutput("[Cancelled locally. Remote termination not confirmed.]\n\n");

            StatusText.Text = "Cancelled";
            StatusText.TextColor = StatusColors.Neutral;
        }
        catch (SshOperationTimeoutException)
        {
            if (_locked) return;
            AppendOutput("[Command timed out]\n\n");

            StatusText.Text = "Timed out";
            StatusText.TextColor = StatusColors.Error;
        }
        catch (Exception ex)
        {
            if (_locked) return;
            AppendOutput($"[Error] {ex.Message}\n\n");

            StatusText.Text = "Execution not confirmed";
            StatusText.TextColor = StatusColors.Error;
        }
        finally
        {
            _commandCancellation = null;

            SetBusy(false);

            if (!_locked) { await OutputScroll.ScrollToAsync( OutputText, ScrollToPosition.End, false); }
        }
    }

    private void AppendOutput(string text)
    {
        const string marker = "[Older output truncated]\n";
        string output = OutputText.Text + text;

        if (output.Length > MaxOutputLength)
        {
            int retained = MaxOutputLength - marker.Length;
            output = marker + output[^retained..];
        }

        OutputText.Text = output;
    }

    private void AddHistory(string command)
    {
        if (_history.Count == 0 || _history[^1] != command)  _history.Add(command);
        if (_history.Count > MaxHistory) _history.RemoveAt(0);

        _historyIndex = _history.Count;
        _draft = "";
    }

    private void Previous_Clicked(object? sender, EventArgs e)
    {
        if (_busy || _locked || _historyIndex <= 0) return;

        if (_historyIndex == _history.Count) _draft = CommandInput.Text ?? "";

        _historyIndex--;

        CommandInput.Text = _history[_historyIndex];
        CommandInput.CursorPosition = CommandInput.Text.Length;
    }
    private void Next_Clicked(object? sender, EventArgs e)
    {
        if (_busy || _locked || _historyIndex >= _history.Count) return;

        _historyIndex++;

        CommandInput.Text = _historyIndex == _history.Count ? _draft : _history[_historyIndex];
        CommandInput.CursorPosition = CommandInput.Text.Length;
    }
    private void Clear_Clicked(object? sender, EventArgs e) { if (!_busy && !_locked) ResetOutput(); }
    private async void Copy_Clicked(object? sender, EventArgs e)
    {
        if (_locked || _busy || _authenticating) return;

        try
        {
            await Clipboard.Default.SetTextAsync(OutputText.Text);
            StatusText.Text = "Copied";
        }
        catch { StatusText.Text = "Copy failed"; }
    }

    protected override bool OnBackButtonPressed() { return _busy || _authenticating || base.OnBackButtonPressed(); }

    private void OutputText_HandlerChanged(object? sender, EventArgs e)
    {
#if ANDROID
        if (OutputText.Handler?.PlatformView is Android.Widget.TextView view) view.SetTextIsSelectable(true);
#endif
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;

        bool available = !busy && !_locked && !_authenticating;

        RunButton.Text = _locked ? "Unlock" : busy ? "Cancel" : "Run";

        RunButton.IsEnabled = !_authenticating && (!_locked || !busy);

        CommandInput.IsEnabled = available;
        PreviousButton.IsEnabled = available;
        NextButton.IsEnabled = available;
        ClearButton.IsEnabled = available;
        CopyButton.IsEnabled = available;

        if (_locked)
        {
            StatusText.Text = "Console locked";
            StatusText.TextColor = StatusColors.Neutral;
        }
        else if (busy)
        {
            StatusText.Text = "Executing...";
            StatusText.TextColor = StatusColors.Neutral;
        }
    }

    private async void Close_Clicked(object? sender, EventArgs e) { if (!_busy) await Navigation.PopModalAsync(); }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        MainActivity.AppBackgrounded -= AppBackgrounded;
        MainActivity.AppBackgrounded += AppBackgrounded;
        Microsoft.Maui.ApplicationModel.Platform.CurrentActivity?.Window?.AddFlags(WindowManagerFlags.Secure);
    }

    protected override void OnDisappearing()
    {
        MainActivity.AppBackgrounded -= AppBackgrounded;
        LockConsole();
        Microsoft.Maui.ApplicationModel.Platform.CurrentActivity?.Window?.ClearFlags(WindowManagerFlags.Secure);
        base.OnDisappearing();
    }
    private void AppBackgrounded(object? sender, EventArgs e) { LockConsole(); }
    private void LockConsole()
    {
        _locked = true;

        _commandCancellation?.Cancel();

        _history.Clear();
        _historyIndex = 0;
        _draft = "";

        CommandInput.Text = "";

        ResetOutput();

        StatusText.Text = "Console locked";
        StatusText.TextColor = StatusColors.Neutral;

        SetBusy(_busy);
    }

    private async Task UnlockConsoleAsync()
    {
        if (_authenticating || _busy) return;

        _authenticating = true;
        RunButton.IsEnabled = false;

        try
        {
            bool authenticated = await DeviceAuthenticationService.AuthenticateAsync(_deviceName);

            if (!authenticated) return;

            _locked = false;

            StatusText.Text = "Authenticated";
            StatusText.TextColor = StatusColors.Success;
        }
        catch (Exception ex) { StatusText.Text = UserFeedback.Message(ex); }
        finally
        {
            _authenticating = false;
            SetBusy(_busy);
        }
    }
}

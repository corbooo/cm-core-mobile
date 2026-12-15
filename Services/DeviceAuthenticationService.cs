
using Android.Hardware.Biometrics;
using Android.OS;

namespace CMCore.Mobile.Services;

public static class DeviceAuthenticationService
{
    public static async Task<bool> AuthenticateAsync(string deviceName)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(30)) return false;

        var activity = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity ?? throw new InvalidOperationException("No active Android activity.");

        const int BiometricStrong = 0x000F;
        const int DeviceCredential = 0x8000;

        using var builder = new BiometricPrompt.Builder(activity);

        builder.SetTitle("Unlock SSH Console");
        builder.SetSubtitle($"Authenticate to access {deviceName}");
        builder.SetAllowedAuthenticators(BiometricStrong | DeviceCredential);

        using var prompt = builder.Build();
        using var cancellation = new CancellationSignal();
        using var callback = new AuthenticationCallback();

        prompt.Authenticate(cancellation, activity.MainExecutor!, callback);

        return await callback.Completion.Task;
    }

    private sealed class AuthenticationCallback : BiometricPrompt.AuthenticationCallback
    {
        public TaskCompletionSource<bool> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override void OnAuthenticationSucceeded(BiometricPrompt.AuthenticationResult? result) { Completion.TrySetResult(true); }
        public override void OnAuthenticationError(BiometricErrorCode errorCode, Java.Lang.ICharSequence? errString) { Completion.TrySetResult(false); }
    }
}

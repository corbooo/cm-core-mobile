using CMCore.Mobile.Models;

namespace CMCore.Mobile.Services;

public record MediaSnapshot(string Status, string Track);

public class OpenBenchService
{
    private readonly SshService _sshService = new();
    private readonly WakeOnLanService _wakeService = new();

    public Task<string> GetPublicKeyAsync() { return _sshService.GetPublicKeyAsync(); }
    public Task<string> GetStatusAsync() { return _sshService.ExecuteAsync("hostname"); }
    public Task WakeAsync() { return _wakeService.WakeAsync(DeviceSettings.OpenBenchMacAddress, DeviceSettings.BroadcastAddress); }
    public async Task ShutdownAsync() { await _sshService.ExecuteAsync("sudo -n /usr/bin/systemctl poweroff"); }
    public async Task RestartAsync() { await _sshService.ExecuteAsync("sudo -n /usr/bin/systemctl reboot"); }

    public async Task<MediaSnapshot> GetMediaAsync(string? action = null)
    {
        string prefix = action switch
        {
            null => "",
            "previous" => "playerctl previous && ",
            "play-pause" => "playerctl play-pause && ",
            "next" => "playerctl next && ",
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };

        string command = "timeout 7s sh -c \"" + prefix + "playerctl status && playerctl metadata --format '{{artist}} — {{title}}'\"";

        string output = await _sshService.ExecuteAsync(command);

        string[] lines = output.Split('\n', 2);

        return new MediaSnapshot(lines[0].Trim(), lines.Length > 1 ? lines[1].Trim() : "No track information");
    }
}
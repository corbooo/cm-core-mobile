using System.Text.Json;

using CMCore.Mobile.Models;

namespace CMCore.Mobile.Services;

public record MediaSnapshot(string Status, string Track);
public record HardwareSnapshot(
    double CpuPercent,
    double? CpuTemp,
    double MemoryPercent,
    double MemoryUsedGiB,
    double MemoryTotalGiB,
    double StoragePercent,
    double StorageUsedGiB,
    double StorageTotalGiB,
    double? GpuPercent,
    double? GpuTemp);

public class OpenBenchService
{
    private readonly SshService _sshService = new(DeviceSettings.OpenBenchUser, DeviceSettings.OpenBenchFingerprint);
    private readonly WakeOnLanService _wakeService = new();

    private const string HardwareScript = """
        import json
        import shutil
        import subprocess
        import sys
        import time
        from pathlib import Path

        def cpu_sample():
            with open('/proc/stat') as f:
                values = list(map(int, f.readline().split()[1:9]))
            return sum(values), values[3] + values[4]

        total1, idle1 = cpu_sample()
        time.sleep(0.25)
        total2, idle2 = cpu_sample()
        delta = total2 - total1
        cpu = 100 * (1 - (idle2 - idle1) / delta) if delta > 0 else 0
        cpu = max(0, min(100, cpu))

        def cpu_temperature():
            preferred, fallback = [], []
            for hwmon in Path('/sys/class/hwmon').glob('hwmon*'):
                try:
                    if (hwmon / 'name').read_text().strip() not in ('coretemp', 'k10temp', 'zenpower'):
                        continue
                except OSError:
                    continue
                for sensor in hwmon.glob('temp*_input'):
                    try:
                        value = float(sensor.read_text()) / 1000
                        if not -20 <= value <= 150:
                            continue
                        fallback.append(value)
                        label = sensor.with_name(sensor.name.replace('_input', '_label'))
                        if label.exists() and label.read_text().strip().lower().startswith(('package', 'tdie', 'tctl')):
                            preferred.append(value)
                    except (OSError, ValueError):
                        pass
            return max(preferred or fallback, default=None)

        with open('/proc/meminfo') as f:
            mem = {line.split(':', 1)[0]: int(line.split()[1]) for line in f}

        total_mem = mem['MemTotal']
        used_mem = total_mem - mem['MemAvailable']
        disk = shutil.disk_usage('/')

        gpu, gpu_temp = None, None
        if sys.argv[1] == 'gpu':
            try:
                result = subprocess.run(
                    ['nvidia-smi', '--query-gpu=utilization.gpu,temperature.gpu', '--format=csv,noheader,nounits'],
                    capture_output=True, text=True, timeout=2, check=True)

                fields = result.stdout.splitlines()[0].split(',')

                def number(text):
                    try:
                        return float(text.strip())
                    except ValueError:
                        return None

                gpu, gpu_temp = number(fields[0]), number(fields[1])
            except (OSError, subprocess.SubprocessError, IndexError):
                pass

        print(json.dumps({
            'CpuPercent': cpu,
            'CpuTemp': cpu_temperature(),
            'MemoryPercent': 100 * used_mem / total_mem,
            'MemoryUsedGiB': used_mem / 1024**2,
            'MemoryTotalGiB': total_mem / 1024**2,
            'StoragePercent': 100 * disk.used / disk.total,
            'StorageUsedGiB': disk.used / 1024**3,
            'StorageTotalGiB': disk.total / 1024**3,
            'GpuPercent': gpu,
            'GpuTemp': gpu_temp
        }, allow_nan=False))
        """;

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
    public async Task<HardwareSnapshot> GetHardwareAsync()
    {
        string command = "timeout 7s python3 - gpu <<'CMCORE_PY'\n" + HardwareScript + "\nCMCORE_PY\n";

        string output = await _sshService.ExecuteAsync(command);

        return JsonSerializer.Deserialize<HardwareSnapshot>(output) ?? throw new Exception("Invalid hardware response.");
    }
}
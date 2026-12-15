using System.Text;
using System.Text.Json;

using CMCore.Mobile.Models;

namespace CMCore.Mobile.Services;

public record WindowsHardwareSnapshot(
    double CpuPercent,
    double MemoryPercent,
    double MemoryUsedGiB,
    double MemoryTotalGiB,
    double StoragePercent,
    double StorageUsedGiB,
    double StorageTotalGiB,
    double? GpuPercent,
    double? GpuTemp);

public class WindowsService
{
    private readonly SshService _sshService = new(DeviceSettings.WindowsHost, DeviceSettings.WindowsUser, DeviceSettings.WindowsFingerprint);
    private readonly WakeOnLanService _wakeService = new();

    private const string HardwareScript = """
        $ErrorActionPreference = 'Stop'
        $ProgressPreference = 'SilentlyContinue'

        try {
            Add-Type -TypeDefinition @'
        using System;
        using System.Runtime.InteropServices;
        using System.ComponentModel;
        using System.Threading;

        public static class CMHardware
        {
            [DllImport("kernel32.dll", SetLastError = true)]
            private static extern bool GetSystemTimes(
                out long idle, out long kernel, out long user);

            [StructLayout(LayoutKind.Sequential)]
            public struct MemoryStatus
            {
                public uint Length, Load;
                public ulong TotalPhys, AvailPhys;
                public ulong TotalPage, AvailPage;
                public ulong TotalVirtual, AvailVirtual;
                public ulong AvailExtended;
            }

            [DllImport("kernel32.dll", SetLastError = true)]
            private static extern bool GlobalMemoryStatusEx(
                ref MemoryStatus status);

            public static double GetCpu()
            {
                long i1, k1, u1, i2, k2, u2;

                if (!GetSystemTimes(out i1, out k1, out u1))
                    throw new Win32Exception();

                Thread.Sleep(500);

                if (!GetSystemTimes(out i2, out k2, out u2))
                    throw new Win32Exception();

                double total = (k2 - k1) + (u2 - u1);

                return total > 0
                    ? 100.0 * (1.0 - (i2 - i1) / total)
                    : 0;
            }

            public static MemoryStatus GetMemory()
            {
                MemoryStatus m = new MemoryStatus();
                m.Length = (uint)Marshal.SizeOf(typeof(MemoryStatus));

                if (!GlobalMemoryStatusEx(ref m))
                    throw new Win32Exception();

                return m;
            }
        }
        '@

            $cpu = [CMHardware]::GetCpu()
            $memory = [CMHardware]::GetMemory()
            $usedMemory = $memory.TotalPhys - $memory.AvailPhys

            $disk = [System.IO.DriveInfo]::new('C:\')
            $usedDisk = $disk.TotalSize - $disk.TotalFreeSpace

            
            $gpu = $null
            $gpuTemp = $null

            try {
                $nvidia = (Get-Command nvidia-smi.exe -ErrorAction Stop).Source

                $line = & $nvidia `
                    '--query-gpu=utilization.gpu,temperature.gpu' `
                    '--format=csv,noheader,nounits'

                if ($LASTEXITCODE -ne 0) {
                    throw "NVIDIA query failed: $line"
                }

                $fields = ($line | Select-Object -First 1).Split(',')

                $gpu = [double]::Parse($fields[0].Trim())
                $gpuTemp = [double]::Parse($fields[1].Trim())
            }
            catch {
                $gpu = $null
                $gpuTemp = $null
            }

            [PSCustomObject]@{
                CpuPercent = [Math]::Max(0, [Math]::Min(100, $cpu))
                MemoryPercent = 100.0 * $usedMemory / $memory.TotalPhys
                MemoryUsedGiB = $usedMemory / 1GB
                MemoryTotalGiB = $memory.TotalPhys / 1GB
                StoragePercent = 100.0 * $usedDisk / $disk.TotalSize
                StorageUsedGiB = $usedDisk / 1GB
                StorageTotalGiB = $disk.TotalSize / 1GB
                GpuPercent = $gpu
                GpuTemp = $gpuTemp
            } | ConvertTo-Json -Compress

            exit 0
        }
        catch {
            [Console]::Error.WriteLine($_.Exception.Message)
            exit 1
        }
        """;

    public Task<string> GetStatusAsync() { return _sshService.ExecuteAsync("whoami"); }
    public Task WakeAsync() { return _wakeService.WakeAsync(DeviceSettings.WindowsMacAddress, DeviceSettings.BroadcastAddress); }
    public async Task ShutdownAsync() { await _sshService.ExecuteAsync("shutdown.exe /s /t 0"); }
    public async Task RestartAsync() { await _sshService.ExecuteAsync("shutdown.exe /r /t 0"); }

    public async Task SleepAsync()
    {
        string script = """
            $ErrorActionPreference = 'Stop'

            Add-Type -AssemblyName System.Windows.Forms

            $success = [System.Windows.Forms.Application]::SetSuspendState(
                [System.Windows.Forms.PowerState]::Suspend,
                $false,
                $false
            )

            if (-not $success) {
                throw 'Windows refused the sleep request.'
            }
            """;

        string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));

        await _sshService.ExecuteAsync($"powershell.exe -NoProfile -NonInteractive -EncodedCommand {encoded}");
    }
    public async Task<WindowsHardwareSnapshot> GetHardwareAsync()
    {
        string encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(HardwareScript));
        string command = "powershell.exe -NoProfile -NonInteractive -Command " + $"\"& ([scriptblock]::Create([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{encoded}'))))\"";
        var result = await _sshService.ExecuteCommandAsync(command, TimeSpan.FromSeconds(20));

        if (result.ExitCode != 0) { throw new Exception(string.IsNullOrWhiteSpace(result.Error) ? "Hardware query failed." : result.Error.Trim()); }

        return JsonSerializer.Deserialize<WindowsHardwareSnapshot>(result.Output) ?? throw new Exception("Invalid hardware response.");
    }

}
namespace CMCore.Mobile.Services;

public sealed class ConnectionDiagnosticsService
{
    private readonly WindowsService _windows = new();
    private readonly OpenBenchService _openBench = new();
    private readonly SamsungTvService _tv;

    public ConnectionDiagnosticsService(SamsungTvService tv) { _tv = tv; }

    public async Task<string> RunAsync()
    {
        bool homeNetwork = DeviceDiscoveryService.IsOnHomeNetwork();

        var checks = await Task.WhenAll(
            CheckAsync("SSH identity", async () => await SshIdentityService.HasIdentityAsync() ? "Configured" : "Not configured"),
            CheckAsync("TV pairing token", async () => await _tv.HasPairingTokenAsync() ? "Stored" : "Not stored")
        );

        var results = new List<string> { $"Home network: {(homeNetwork ? "Connected" : "Not detected")}" };

        results.AddRange(checks);

        if (homeNetwork)
        {
            results.AddRange(await Task.WhenAll(
                CheckAsync("Windows SSH", async () =>  { await _windows.GetStatusAsync();  return "Authenticated";  }),
                CheckAsync("OpenBench SSH", async () =>  { await _openBench.GetStatusAsync();  return "Authenticated";  }),
                CheckAsync("Samsung TV", async () => await _tv.IsAvailableAsync() ? "Reachable" : "Unavailable")
            ));
        }
        else { results.Add("Device checks skipped."); }

        results.Add($"\nLast checked: {DateTime.Now:h:mm:ss tt}");

        return string.Join("\n", results);
    }

    private static async Task<string> CheckAsync(string name, Func<Task<string>> check)
    {
        try { return $"{name}: {await check()}"; }
        catch (Exception ex) { return $"{name}: {UserFeedback.Message(ex)}"; }
    }
}

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;

namespace CMCore.Mobile.Services;

public static class DeviceDiscoveryService
{
    private const string Subnet = "10.0.13";
    private const int BatchSize = 32;
    private const int ProbeTimeoutMs = 650;
    private const int CacheLifetimeMs = 8000;
    private static long _scanGeneration;

    private static readonly ConcurrentDictionary<int, ScanState>
        ScanStates = new();

    private sealed class ScanState
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public string[]? Candidates { get; set; }
        public long CompletedAt { get; set; }
        public long Generation { get; set; }
    }

    public static bool IsHomeAddress(string address)
    {
        if (!IPAddress.TryParse(address, out var ip)) return false;

        byte[] bytes = ip.GetAddressBytes();

        return bytes.Length == 4 &&
            bytes[0] == 10 &&
            bytes[1] == 0 &&
            bytes[2] == 13 &&
            bytes[3] > 0 &&
            bytes[3] < 255;
    }

    public static bool IsOnHomeNetwork()
    {
        if (!Connectivity.Current.ConnectionProfiles.Contains(ConnectionProfile.WiFi)) return false;

        try
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            socket.Connect($"{Subnet}.1", 9);

            return socket.LocalEndPoint is IPEndPoint endpoint && IsHomeAddress(endpoint.Address.ToString());
        }
        catch (SocketException) { return false; }
    }

    public static void InvalidateScanResults()
    {
        Interlocked.Increment(ref _scanGeneration);
    }

    public static IAsyncEnumerable<string> FindSshHostsAsync(ISet<string> excluded, CancellationToken cancellationToken = default) { return FindHostsAsync(22, excluded, cancellationToken); }
    public static async IAsyncEnumerable<string> FindHostsAsync(int port, ISet<string> excluded, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        string[] candidates = await GetCandidatesAsync(port, cancellationToken);

        foreach (string address in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!excluded.Contains(address)) yield return address;
        }
    }

    private static async Task<string[]> GetCandidatesAsync(int port,CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!IsOnHomeNetwork()) throw new InvalidOperationException("Connect to your home Wi-Fi.");

        var state = ScanStates.GetOrAdd(port, _ => new ScanState());
        await state.Gate.WaitAsync(cancellationToken);

        try
        {
            if (!IsOnHomeNetwork()) throw new InvalidOperationException("Connect to your home Wi-Fi.");

            long generation = Interlocked.Read(ref _scanGeneration);

            if (state.Candidates != null && state.Generation == generation && Environment.TickCount64 - state.CompletedAt < CacheLifetimeMs) { return state.Candidates; }

            var addresses = Enumerable.Range(200, 55).Concat(Enumerable.Range(1, 199)).Select(number => $"{Subnet}.{number}");

            var found = new List<string>();

            foreach (var batch in addresses.Chunk(BatchSize))
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!IsOnHomeNetwork()) throw new InvalidOperationException("Home Wi-Fi connection lost.");

                var results = await Task.WhenAll(batch.Select(address => ProbeAsync(address, port, cancellationToken)));

                found.AddRange(results.OfType<string>());
            }

            cancellationToken.ThrowIfCancellationRequested();

            string[] candidates = found.ToArray();

            state.Candidates = candidates;
            state.CompletedAt = Environment.TickCount64;
            state.Generation = generation;

            return candidates;
        }
        finally { state.Gate.Release(); }
    }

    private static async Task<string?> ProbeAsync(string address, int port, CancellationToken cancellationToken)
    {
        using var client = new TcpClient();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(ProbeTimeoutMs));

        try
        {
            await client.ConnectAsync(address, port, timeout.Token);
            return address;
        }
        catch (SocketException) { return null; }
        catch (OperationCanceledException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }
    }
}

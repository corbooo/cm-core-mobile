
using System.Net;
using System.Net.Sockets;

namespace CMCore.Mobile.Services;

public static class DeviceDiscoveryService
{
    private const string Subnet = "10.0.13";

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

    public static IAsyncEnumerable<string> FindSshHostsAsync(ISet<string> excluded) { return FindHostsAsync(22, excluded); }

    public static async IAsyncEnumerable<string> FindHostsAsync(int port, ISet<string> excluded)
    {
        if (!IsOnHomeNetwork()) yield break;

        var addresses = Enumerable.Range(200, 55)
            .Concat(Enumerable.Range(1, 199))
            .Select(number => $"{Subnet}.{number}")
            .Where(address => !excluded.Contains(address))
            .ToArray();

        foreach (var batch in addresses.Chunk(32))
        {
            var results = await Task.WhenAll( batch.Select(address => ProbeAsync(address, port)));

            foreach (string? address in results) { if (address != null)  yield return address; }
        }
    }

    private static async Task<string?> ProbeAsync(string address, int port)
    {
        using var client = new TcpClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(650));

        try
        {
            await client.ConnectAsync(address, port, timeout.Token);
            return address;
        }
        catch (SocketException) { return null; }
        catch (OperationCanceledException) { return null; }
    }
}

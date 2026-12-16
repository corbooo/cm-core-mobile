using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

using CMCore.Mobile.Models;

namespace CMCore.Mobile.Services;

public class SamsungTvService
{
    private readonly WakeOnLanService _wakeService = new();
    private const string TokenKey = "samsung_tv_token";
    private const string AddressCacheKey = "cmcore.tv.address";

    private readonly SemaphoreSlim _discoveryGate = new(1, 1);

    private const int SafeVolumeLimit = 5;

    private readonly SemaphoreSlim _volumeGate = new(1, 1);

    private static readonly HttpClient _httpClient = new(
        new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false
        })
    {
        Timeout = TimeSpan.FromSeconds(5),
        MaxResponseContentBufferSize = 65536
    };

    public async Task SendKeyAsync(string key)
    {
        string host = await ResolveTvHostAsync();
        await SendKeyAtAsync(host, key);
    }

    private async Task SendKeyAtAsync(string host, string key)
    {
        if (!DeviceDiscoveryService.IsOnHomeNetwork() || !DeviceDiscoveryService.IsHomeAddress(host)) throw new InvalidOperationException("Invalid TV network connection.");

        string? token = await SecureStorage.Default.GetAsync(TokenKey);
        string name = Convert.ToBase64String(Encoding.UTF8.GetBytes("CM Core Mobile"));
        var uri = new UriBuilder("wss", host, 8002, "/api/v2/channels/samsung.remote.control");

        uri.Query = $"name={Uri.EscapeDataString(name)}";

        if (!string.IsNullOrWhiteSpace(token)) uri.Query += $"&token={Uri.EscapeDataString(token)}";

        using var socket = new ClientWebSocket();

        socket.Options.RemoteCertificateValidationCallback = (_, certificate, _, _) => MatchesCertificate(certificate);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        await socket.ConnectAsync(uri.Uri, timeout.Token);

        while (true)
        {
            string response = await ReceiveMessageAsync(socket, timeout.Token);
            using var document = JsonDocument.Parse(response);
            var root = document.RootElement;

            if (!root.TryGetProperty("event", out var eventProperty)) continue;

            string? eventName = eventProperty.GetString();
            if (eventName == "ms.channel.unauthorized") throw new Exception("TV authorization denied.");

            if (eventName == "ms.channel.connect")
            {
                if (root.TryGetProperty("data", out var data) && data.TryGetProperty("token", out var newToken))
                {
                    string? value = newToken.ToString();
                    if (!string.IsNullOrWhiteSpace(value) && value != token) { await SecureStorage.Default.SetAsync(TokenKey, value); }
                }

                break;
            }
        }

        var command = new
        {
            method = "ms.remote.control",
            @params = new
            {
                Cmd = "Click",
                DataOfCmd = key,
                Option = "false",
                TypeOfRemote = "SendRemoteKey"
            }
        };

        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(command);

        if (!DeviceDiscoveryService.IsOnHomeNetwork())throw new InvalidOperationException("Home Wi-Fi connection lost.");

        await socket.SendAsync(new ArraySegment<byte>(payload), WebSocketMessageType.Text, true, timeout.Token);
        await Task.Delay(500);
    }

     public async Task<bool> PowerOffAsync()
    {
        if (!DeviceDiscoveryService.IsOnHomeNetwork()) throw new InvalidOperationException("Connect to your home Wi-Fi.");

        string host;
        try { host = await ResolveTvHostAsync(); }
        catch (InvalidOperationException ex) when (ex.Message == "TV not found. Wake it or check its network connection.")
        {
            // An unreachable TV may already be off. Do not report a sent command.
            return false;
        }

        // This TV supports a power toggle, not a reliable discrete power-off.
        await SendKeyAtAsync(host, "KEY_POWER");
        return true;
    }

    private async Task<string> ReceiveMessageAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[4096];
        using var message = new MemoryStream();
        WebSocketReceiveResult result;

        do
        {
            result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);

            if (result.MessageType == WebSocketMessageType.Close) throw new Exception("TV closed the connection.");

            message.Write(buffer, 0, result.Count);

            if (message.Length > 65536) throw new Exception("TV response is too large.");
        }
        while (!result.EndOfMessage);

        return Encoding.UTF8.GetString(message.ToArray());
    }


    public async Task WakeAsync()
    {
        for (int i = 0; i < 5; i++)
        {
            await _wakeService.WakeAsync(DeviceSettings.TvMacAddress, DeviceSettings.BroadcastAddress);
            if (i < 4) await Task.Delay(1000);
        }
    }

    private async Task<XDocument> SendVolumeRequestAsync(string host, string action, string arguments = "")
    {
        if (!DeviceDiscoveryService.IsOnHomeNetwork() || !DeviceDiscoveryService.IsHomeAddress(host)) { throw new InvalidOperationException("Invalid TV network connection."); }

        const string service = "urn:schemas-upnp-org:service:RenderingControl:1";

        string body = $"""
            <?xml version="1.0"?>
            <s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/"
                s:encodingStyle="http://schemas.xmlsoap.org/soap/encoding/">
                <s:Body>
                    <u:{action} xmlns:u="{service}">
                        <InstanceID>0</InstanceID>
                        <Channel>Master</Channel>
                        {arguments}
                    </u:{action}>
                </s:Body>
            </s:Envelope>
            """;

        using var request = new HttpRequestMessage(HttpMethod.Post, $"http://{host}:9197/upnp/control/RenderingControl1");
        request.Headers.TryAddWithoutValidation("SOAPACTION", $"\"{service}#{action}\"");
        request.Content = new StringContent(body, Encoding.UTF8, "text/xml");

        using var response = await _httpClient.SendAsync(request);
        response.EnsureSuccessStatusCode();

        return XDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    public async Task<int> GetVolumeAsync()
    {
        string host = await ResolveTvHostAsync();
        return await GetVolumeAsync(host);
    }

    private async Task<int> GetVolumeAsync(string host)
    {
        var response = await SendVolumeRequestAsync(host, "GetVolume");
        string? value = response.Descendants().FirstOrDefault(e => e.Name.LocalName == "CurrentVolume")?.Value;

        if (!int.TryParse(value, out int volume) || volume < 0 || volume > 100) { throw new Exception("Invalid TV volume response."); }

        return volume;
    }

    private async Task SetVolumeAsync(string host, int volume)
    {
        if (volume < 0 || volume > 100) throw new ArgumentOutOfRangeException(nameof(volume));
        await SendVolumeRequestAsync(host, "SetVolume", $"<DesiredVolume>{volume}</DesiredVolume>");
    }

    public async Task<(int Volume, bool Cancelled)> ChangeVolumeAsync(int value, bool relative, Func<int, int, Task<bool>> confirm)
    {
        if (relative && value != -1 && value != 1) throw new ArgumentOutOfRangeException(nameof(value));
        if (!relative && (value < 0 || value > 100))  throw new ArgumentOutOfRangeException(nameof(value));

        await _volumeGate.WaitAsync();

        try
        {
            string host = await ResolveTvHostAsync();

            if (!DeviceDiscoveryService.IsOnHomeNetwork() || !await VerifyTvAsync(host)) { throw new InvalidOperationException("TV connection lost. Refresh and try again."); }

            int current = await GetVolumeAsync(host);
            int desired = relative ? Math.Clamp(current + value, 0, 100) : value;

            if (desired == current) return (current, false);

            if (!relative && desired > SafeVolumeLimit && desired > current)
            {
                if (!await confirm(current, desired)) return (await GetVolumeAsync(host), true);

                if (!DeviceDiscoveryService.IsOnHomeNetwork() || !await VerifyTvAsync(host)) { throw new InvalidOperationException("TV connection lost. Refresh and try again."); }

                current = await GetVolumeAsync(host);

                if (desired == current) return (current, false);
            }

            await SetVolumeAsync(host, desired);

            return (await GetVolumeAsync(host), false);
        }
        finally { _volumeGate.Release(); }
    }

    private static bool MatchesCertificate(X509Certificate? certificate)
    {
        if (certificate == null) return false;

        string hash = Convert.ToHexString( SHA256.HashData(certificate.GetRawCertData()));

        return hash.Equals(DeviceSettings.TvCertificateSha256, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<bool> VerifyTvAsync(string address)
    {
        if (!DeviceDiscoveryService.IsHomeAddress(address)) return false;

        using var client = new TcpClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));

        try
        {
            await client.ConnectAsync(address, 8002, timeout.Token);

            using var ssl = new SslStream(
                client.GetStream(),
                false,
                (_, certificate, _, _) =>
                    MatchesCertificate(certificate));

            await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = address }, timeout.Token);

            return ssl.IsAuthenticated && ssl.IsEncrypted;
        }
        catch (Exception ex) when (
            ex is SocketException ||
            ex is IOException ||
            ex is AuthenticationException ||
            ex is OperationCanceledException)
        {
            return false;
        }
    }

    private async Task<string> ResolveTvHostAsync()
    {
        if (!DeviceDiscoveryService.IsOnHomeNetwork()) throw new InvalidOperationException("Connect to your home Wi-Fi.");

        await _discoveryGate.WaitAsync();

        try
        {
            string cachedAddress = Preferences.Default.Get(AddressCacheKey, "");
            var attempted = new HashSet<string>();

            if (DeviceDiscoveryService.IsHomeAddress(cachedAddress))
            {
                attempted.Add(cachedAddress);

                if (await VerifyTvAsync(cachedAddress)) return cachedAddress;
            }

            await foreach (string address in DeviceDiscoveryService.FindHostsAsync(8002, attempted))
            {
                if (!attempted.Add(address)) continue;
                if (!await VerifyTvAsync(address)) continue;

                Preferences.Default.Set(AddressCacheKey, address);

                return address;
            }

            throw new InvalidOperationException("TV not found. Wake it or check its network connection.");
        }
        finally { _discoveryGate.Release(); }
    }

    public async Task<bool> IsAvailableAsync()
    {
        try
        {
            await ResolveTvHostAsync();
            return true;
        }
        catch (InvalidOperationException) { return false; }
    }

    public async Task<bool> HasPairingTokenAsync() { return !string.IsNullOrWhiteSpace( await SecureStorage.Default.GetAsync(TokenKey)); }
    public void ResetPairing() { SecureStorage.Default.Remove(TokenKey); }
}
using System.Net.Http;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

using CMCore.Mobile.Models;

namespace CMCore.Mobile.Services;

public class SamsungTvService
{
    private readonly WakeOnLanService _wakeService = new();
    private const string TokenKey = "samsung_tv_token";

    private const int SafeVolumeLimit = 5;

    private readonly SemaphoreSlim _volumeGate = new(1, 1);

    private static readonly HttpClient _httpClient = new(
        new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false
        })
    {
        Timeout = TimeSpan.FromSeconds(5)
    };

    public async Task SendKeyAsync(string key)
    {
        string? token = await SecureStorage.Default.GetAsync(TokenKey);
        string name = Convert.ToBase64String(Encoding.UTF8.GetBytes("CM Core Mobile"));
        var uri = new UriBuilder("wss", DeviceSettings.TvHost, 8002, "/api/v2/channels/samsung.remote.control");

        uri.Query = $"name={Uri.EscapeDataString(name)}";

        if (!string.IsNullOrWhiteSpace(token)) uri.Query += $"&token={Uri.EscapeDataString(token)}";

        using var socket = new ClientWebSocket();

        socket.Options.RemoteCertificateValidationCallback =
            (_, certificate, _, _) =>
            {
                if (certificate == null) return false;

                string hash = Convert.ToHexString(SHA256.HashData(certificate.GetRawCertData()));

                return hash.Equals(DeviceSettings.TvCertificateSha256, StringComparison.OrdinalIgnoreCase);
            };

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
                    if (!string.IsNullOrWhiteSpace(value)) await SecureStorage.Default.SetAsync(TokenKey, value);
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

        await socket.SendAsync(new ArraySegment<byte>(payload), WebSocketMessageType.Text, true, timeout.Token);
        await Task.Delay(500);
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

    private async Task<XDocument> SendVolumeRequestAsync(string action, string arguments = "")
    {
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

        using var request = new HttpRequestMessage(HttpMethod.Post, $"http://{DeviceSettings.TvHost}:9197/upnp/control/RenderingControl1");
        request.Headers.TryAddWithoutValidation("SOAPACTION", $"\"{service}#{action}\"");
        request.Content = new StringContent(body, Encoding.UTF8, "text/xml");

        using var response = await _httpClient.SendAsync(request);
        response.EnsureSuccessStatusCode();

        return XDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    public async Task<int> GetVolumeAsync()
    {
        var response = await SendVolumeRequestAsync("GetVolume");

        string? value = response.Descendants().FirstOrDefault(e => e.Name.LocalName == "CurrentVolume")?.Value;

        if (!int.TryParse(value, out int volume) || volume < 0 || volume > 100) throw new Exception("Invalid TV volume response.");

        return volume;
    }

    private async Task SetVolumeAsync(int volume)
    {
        if (volume < 0 || volume > 100) throw new ArgumentOutOfRangeException(nameof(volume));

        await SendVolumeRequestAsync("SetVolume", $"<DesiredVolume>{volume}</DesiredVolume>");
    }

    public async Task<(int Volume, bool Cancelled)> ChangeVolumeAsync(int value, bool relative, Func<int, int, Task<bool>> confirm)
    {
        await _volumeGate.WaitAsync();

        try
        {
            int current = await GetVolumeAsync();

            int desired = Math.Clamp(relative ? current + value : value, 0, 100);

            if (desired > SafeVolumeLimit && desired > current)
            {
                if (!await confirm(current, desired)) return (current, true);
            }

            if (desired != current) await SetVolumeAsync(desired);

            return (await GetVolumeAsync(), false);
        }
        finally { _volumeGate.Release(); }
    }
}
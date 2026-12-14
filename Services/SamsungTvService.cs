using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CMCore.Mobile.Models;

namespace CMCore.Mobile.Services;

public class SamsungTvService
{
    private readonly WakeOnLanService _wakeService = new();
    private const string TokenKey = "samsung_tv_token";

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
}
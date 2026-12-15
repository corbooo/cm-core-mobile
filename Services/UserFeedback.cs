using Renci.SshNet.Common;
using System.Net.Sockets;
using System.Net.WebSockets;

namespace CMCore.Mobile.Services;

public static class UserFeedback
{
    public static string Message(Exception ex)
    {
        System.Diagnostics.Debug.WriteLine($"CM Core operation failed: {ex.GetType().Name}");
        return ex switch
        {
            SshOperationTimeoutException => "Command timed out. Refresh to check the device.",
            SshAuthenticationException => "SSH access denied. Authorize this phone in Settings.",
            OperationCanceledException => "Connection timed out or was cancelled.",
            SshException or SocketException or WebSocketException or HttpRequestException => "Connection failed. Check the device and Wi-Fi.",
            InvalidOperationException when ex.Message is
                "Connect to your home Wi-Fi." or "Home Wi-Fi connection lost." or
                "Set up your SSH key first." or
                "Computer not found. Check its power and network connection." or
                "TV not found. Wake it or check its network connection." or
                "TV connection lost. Refresh and try again." or
                "Invalid TV network connection." or
                "SSH server identity could not be verified." or
                "Sleep may have started. Refresh or use Wake." or
                "Connection lost. Sleep not confirmed; refresh or use Wake." => ex.Message,
            _ when ex.Message == "TV authorization denied." => "TV access denied. Approve pairing on the TV.",
            _ when ex.Message == "Invalid TV volume response." => "Invalid TV volume response.",
            _ => "Operation failed. Check the device before retrying."
        };
    }
}

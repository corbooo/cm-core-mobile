using System.Buffers.Binary;
using System.Diagnostics;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace CMCore.Mobile.Services;

public record CommandResult(
    string Output,
    string Error,
    int? ExitCode,
    TimeSpan Duration);

public class SshService
{
    private const string KeyName = "cm_core_ssh_private_key";
    private readonly string _username;
    private readonly string _fingerprint;

    public SshService(string username, string fingerprint)
    {
        _username = username;
        _fingerprint = fingerprint;
    }

    public async Task<string> GetPublicKeyAsync()
    {
        string? pem = await SecureStorage.Default.GetAsync(KeyName);

        using var rsa = RSA.Create(3072);

        if (string.IsNullOrWhiteSpace(pem))
        {
            pem = rsa.ExportRSAPrivateKeyPem();
            await SecureStorage.Default.SetAsync(KeyName, pem);
        }
        else { rsa.ImportFromPem(pem); }

        var parameters = rsa.ExportParameters(false);

        using var stream = new MemoryStream();

        WriteField(stream, Encoding.ASCII.GetBytes("ssh-rsa"));
        WriteInteger(stream, parameters.Exponent!);
        WriteInteger(stream, parameters.Modulus!);

        return $"ssh-rsa {Convert.ToBase64String(stream.ToArray())} cm-core-mobile";
    }

    public async Task<string> ExecuteAsync(string command)
    {
        var result = await ExecuteCommandAsync(command, TimeSpan.FromSeconds(10));

        if (result.ExitCode != 0) { throw new Exception(string.IsNullOrWhiteSpace(result.Error) ? "SSH command did not complete successfully." : result.Error.Trim()); }

        return result.Output.Trim();
    }

    public async Task<CommandResult> ExecuteCommandAsync(string command, TimeSpan timeout)
    {
        if (!DeviceDiscoveryService.IsOnHomeNetwork()) throw new InvalidOperationException("Connect to your home Wi-Fi.");

        string? pem = await SecureStorage.Default.GetAsync(KeyName);

        if (string.IsNullOrWhiteSpace(pem)) throw new InvalidOperationException("Set up your SSH key first.");

        return await Task.Run(async () =>
        {
            string cacheKey = $"cmcore.ssh.address.{_username}";
            string cachedAddress = Preferences.Default.Get(cacheKey, "");

            var attempted = new HashSet<string>();

            if (DeviceDiscoveryService.IsHomeAddress(cachedAddress))
            {
                attempted.Add(cachedAddress);

                var result = await TryExecuteAtAsync(cachedAddress, pem, command, timeout, cacheKey);
                
                if (result != null) return result;
            }

            await foreach (string address in DeviceDiscoveryService.FindSshHostsAsync(attempted))
            {
                if (!attempted.Add(address)) continue;

                var result = await TryExecuteAtAsync(address, pem, command, timeout, cacheKey);

                if (result != null) return result;
            }

            throw new InvalidOperationException("Computer not found. Check its power and network connection.");
        });
    }

    private async Task<CommandResult?> TryExecuteAtAsync(string address, string pem, string command, TimeSpan timeout, string cacheKey)
    {
        if (!DeviceDiscoveryService.IsOnHomeNetwork()) throw new InvalidOperationException("Home Wi-Fi connection lost.");

        using var stream = new MemoryStream( Encoding.UTF8.GetBytes(pem));
        using var key = new PrivateKeyFile(stream);
        using var client = new SshClient(address, _username, key);

        client.ConnectionInfo.Timeout = TimeSpan.FromSeconds(3);

        foreach (string algorithm in client.ConnectionInfo.HostKeyAlgorithms.Keys.ToArray()) { if (algorithm != "ssh-ed25519") client.ConnectionInfo.HostKeyAlgorithms.Remove(algorithm); }

        bool fingerprintMatched = false;

        client.HostKeyReceived += (_, e) =>
        {
            fingerprintMatched = string.Equals($"SHA256:{e.FingerPrintSHA256}", _fingerprint, StringComparison.Ordinal);

            e.CanTrust = fingerprintMatched;
        };

        try
        {
            using var connectTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await client.ConnectAsync(connectTimeout.Token);
        }
        catch (Exception ex) when (
!fingerprintMatched &&
            (ex is SshException ||
            ex is SocketException ||
            ex is OperationCanceledException))
        { return null; }

        if (!fingerprintMatched) throw new Exception("SSH server identity could not be verified.");

        if (Preferences.Default.Get(cacheKey, "") != address) { Preferences.Default.Set(cacheKey, address); }

        using var sshCommand = client.CreateCommand(command);
        sshCommand.CommandTimeout = timeout;

        var stopwatch = Stopwatch.StartNew();

        string output = sshCommand.Execute();

        stopwatch.Stop();

        var result = new CommandResult(output, sshCommand.Error, sshCommand.ExitStatus, stopwatch.Elapsed);

        client.Disconnect();

        return result;
    }

    private static void WriteField(Stream stream, byte[] value)
    {
        Span<byte> length = stackalloc byte[4];

        BinaryPrimitives.WriteInt32BigEndian(length, value.Length);

        stream.Write(length);
        stream.Write(value);
    }

    private static void WriteInteger(Stream stream, byte[] value)
    {
        if ((value[0] & 0x80) != 0) value = new byte[] { 0 }.Concat(value).ToArray();

        WriteField(stream, value);
    }
}
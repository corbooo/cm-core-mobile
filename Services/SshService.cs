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

    private const int MaxStdoutLength = 48000;
    private const int MaxStderrLength = 8000;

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

    public async Task<CommandResult> ExecuteCommandAsync(string command, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!DeviceDiscoveryService.IsOnHomeNetwork()) throw new InvalidOperationException( "Connect to your home Wi-Fi.");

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

                var result = await TryExecuteAtAsync(cachedAddress, pem, command, timeout, cacheKey, cancellationToken);

                if (result != null) return result;
            }

            cancellationToken.ThrowIfCancellationRequested();

            await foreach (string address in DeviceDiscoveryService.FindSshHostsAsync(attempted, cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!attempted.Add(address)) continue;

                var result = await TryExecuteAtAsync(address, pem, command, timeout, cacheKey, cancellationToken);

                if (result != null) return result;
            }

            cancellationToken.ThrowIfCancellationRequested();

            throw new InvalidOperationException("Computer not found. Check its power and network connection.");

        }, cancellationToken);
    }

    private async Task<CommandResult?> TryExecuteAtAsync(string address, string pem, string command, TimeSpan timeout, string cacheKey, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!DeviceDiscoveryService.IsOnHomeNetwork()) throw new InvalidOperationException("Home Wi-Fi connection lost.");

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(pem));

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
            using var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

            connectTimeout.CancelAfter(TimeSpan.FromSeconds(3));
            await client.ConnectAsync(connectTimeout.Token);
        }
        catch (Exception ex) when (ex is SshException || ex is SocketException || ex is OperationCanceledException)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (fingerprintMatched) throw;

            return null;
        }

        if (!fingerprintMatched) throw new InvalidOperationException( "SSH server identity could not be verified.");

        cancellationToken.ThrowIfCancellationRequested();

        if (Preferences.Default.Get(cacheKey, "") != address) Preferences.Default.Set(cacheKey, address);

        using var sshCommand = client.CreateCommand(command);

        sshCommand.CommandTimeout = timeout;

        var stopwatch = Stopwatch.StartNew();

        Task execution = sshCommand.ExecuteAsync(cancellationToken);

        Task<string> stdout = ReadLimitedAsync(sshCommand.OutputStream, MaxStdoutLength);
        Task<string> stderr = ReadLimitedAsync(sshCommand.ExtendedOutputStream, MaxStderrLength);

        await Task.WhenAll(execution, stdout, stderr);

        stopwatch.Stop();

        var result = new CommandResult(await stdout, await stderr, sshCommand.ExitStatus, stopwatch.Elapsed);

        client.Disconnect();

        return result;
    }

    private static async Task<string> ReadLimitedAsync(Stream stream, int maxLength)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 4096, leaveOpen: true);

        var output = new StringBuilder();
        char[] buffer = new char[4096];

        bool truncated = false;
        int read;

        while ((read = await reader.ReadAsync(buffer.AsMemory())) > 0)
        {
            int remaining = maxLength - output.Length;
            int count = Math.Min(remaining, read);

            if (count > 0) output.Append(buffer, 0, count);

            if (count < read) truncated = true;
        }

        if (truncated) output.Append("\n[Command output truncated]\n");

        return output.ToString();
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
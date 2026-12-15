using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Renci.SshNet;

using CMCore.Mobile.Models;

namespace CMCore.Mobile.Services;

public class SshService
{
    private const string KeyName = "cm_core_ssh_private_key";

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
        string? pem = await SecureStorage.Default.GetAsync(KeyName);

        if (string.IsNullOrWhiteSpace(pem)) throw new InvalidOperationException("Set up your SSH key first.");

        return await Task.Run(() =>
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(pem));
            using var key = new PrivateKeyFile(stream);
            using var client = new SshClient(DeviceSettings.OpenBenchHost, DeviceSettings.OpenBenchUser, key);

            client.ConnectionInfo.Timeout = TimeSpan.FromSeconds(5);

            foreach (string algorithm in client.ConnectionInfo.HostKeyAlgorithms.Keys.ToArray())
            {
                if (algorithm != "ssh-ed25519") client.ConnectionInfo.HostKeyAlgorithms.Remove(algorithm);
            }

            client.HostKeyReceived += (_, e) => { e.CanTrust = string.Equals($"SHA256:{e.FingerPrintSHA256}", DeviceSettings.OpenBenchFingerprint, StringComparison.Ordinal); };
            client.Connect();

            using var sshCommand = client.CreateCommand(command);
            sshCommand.CommandTimeout = TimeSpan.FromSeconds(10);

            string result = sshCommand.Execute();

            if (sshCommand.ExitStatus != 0) throw new Exception(string.IsNullOrWhiteSpace(sshCommand.Error) ? "SSH command did not complete successfully." : sshCommand.Error.Trim());

            client.Disconnect();

            return result.Trim();
        });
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
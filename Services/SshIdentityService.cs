using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace CMCore.Mobile.Services;

public static class SshIdentityService
{
    private const string KeyName = "cm_core_ssh_private_key";

    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static async Task<bool> HasIdentityAsync() { return !string.IsNullOrWhiteSpace(await SecureStorage.Default.GetAsync(KeyName)); }

    internal static async Task<string> GetPrivateKeyAsync()
    {
        string? pem = await SecureStorage.Default.GetAsync(KeyName);

        if (string.IsNullOrWhiteSpace(pem)) throw new InvalidOperationException("Set up your SSH key first.");

        return pem;
    }

    public static async Task<string> GetPublicKeyAsync()
    {
        await Gate.WaitAsync();

        try
        {
            string? pem = await SecureStorage.Default.GetAsync(KeyName);

            using var rsa = RSA.Create();

            if (string.IsNullOrWhiteSpace(pem))
            {
                rsa.KeySize = 3072;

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
        finally { Gate.Release(); }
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
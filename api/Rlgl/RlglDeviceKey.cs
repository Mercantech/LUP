using System.Security.Cryptography;
using System.Text;

namespace Mercantec.Tech.Api.Rlgl;

public sealed class RlglDeviceKey(IConfiguration configuration)
{
    private readonly Lazy<string> _value = new(() => LoadOrCreate(configuration["DataProtection:KeyDirectory"]));
    public string Value => _value.Value;

    public bool Matches(string? candidate) =>
        candidate is { Length: 48 } && candidate.All(Uri.IsHexDigit) &&
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Value), Encoding.ASCII.GetBytes(candidate));

    private static string LoadOrCreate(string? keyDirectory)
    {
        if (string.IsNullOrWhiteSpace(keyDirectory)) return Generate();

        var directory = Path.Combine(keyDirectory, "rlgl");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "device-key");
        if (!File.Exists(path))
        {
            var temporary = Path.Combine(directory, $"device-key-{Guid.NewGuid():N}.tmp");
            try
            {
                var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
                if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                using (var stream = new FileStream(temporary, options))
                    stream.Write(Encoding.ASCII.GetBytes(Generate()));
                try { File.Move(temporary, path); }
                catch (IOException) when (File.Exists(path)) { /* Another process created the key. */ }
            }
            finally { File.Delete(temporary); }
        }

        var key = File.ReadAllText(path).Trim();
        return key.Length == 48 && key.All(Uri.IsHexDigit)
            ? key
            : throw new InvalidOperationException("The stored RLGL device key is invalid.");
    }

    private static string Generate() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
}

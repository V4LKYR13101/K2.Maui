using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

namespace K2;

/// <summary>Device identity and Ed25519 signing for the OpenClaw gateway protocol.</summary>
public static class DeviceIdentity
{
    private static byte[]? _privateKey;
    private static byte[]? _publicKey;

    private static void EnsureKeypair()
    {
        if (_privateKey != null) return;

        if (File.Exists(Config.DeviceKeyPath))
        {
            _privateKey = File.ReadAllBytes(Config.DeviceKeyPath);
        }
        else
        {
            _privateKey = new byte[32];
            RandomNumberGenerator.Fill(_privateKey);
            File.WriteAllBytes(Config.DeviceKeyPath, _privateKey);
        }

        var privParams = new Ed25519PrivateKeyParameters(_privateKey, 0);
        _publicKey = privParams.GeneratePublicKey().GetEncoded();
    }

    private static string Base64UrlEncode(byte[] data)
    {
        return Convert.ToBase64String(data)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private static string GetPublicKeyB64Url()
    {
        EnsureKeypair();
        return Base64UrlEncode(_publicKey!);
    }

    internal static string GetDeviceId()
    {
        var pubB64 = GetPublicKeyB64Url();
        var padded = pubB64.Replace('-', '+').Replace('_', '/');
        switch (padded.Length % 4)
        {
            case 2: padded += "=="; break;
            case 3: padded += "="; break;
        }
        var raw = Convert.FromBase64String(padded);
        var hash = SHA256.HashData(raw);
        return Convert.ToHexStringLower(hash);
    }

    public static string? LoadDeviceToken()
    {
        if (!File.Exists(Config.DeviceTokenPath)) return null;
        var json = File.ReadAllText(Config.DeviceTokenPath);
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.TryGetProperty("deviceToken", out var tok) ? tok.GetString() : null;
    }

    public static void SaveDeviceToken(string token)
    {
        File.WriteAllText(Config.DeviceTokenPath, JsonSerializer.Serialize(new { deviceToken = token }));
    }

    private static string Sign(string payload)
    {
        EnsureKeypair();
        var privParams = new Ed25519PrivateKeyParameters(_privateKey!, 0);
        var signer = new Ed25519Signer();
        signer.Init(true, privParams);
        var data = Encoding.UTF8.GetBytes(payload);
        signer.BlockUpdate(data, 0, data.Length);
        var signature = signer.GenerateSignature();
        return Base64UrlEncode(signature);
    }

    public static Dictionary<string, object> BuildConnectParams(string nonce, string authToken)
    {
        EnsureKeypair();
        var pubB64 = GetPublicKeyB64Url();
        var deviceId = GetDeviceId();
        var deviceToken = LoadDeviceToken();

        var auth = new Dictionary<string, object>();
        if (deviceToken != null) auth["deviceToken"] = deviceToken;
        if (!string.IsNullOrEmpty(authToken)) auth["token"] = authToken;

        var signedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        var sigToken = authToken;
        if (string.IsNullOrEmpty(sigToken) && deviceToken != null) sigToken = deviceToken;
        sigToken ??= "";

        var scopesStr = "operator.read,operator.write,operator.talk.secrets";
        var payloadStr = string.Join("|",
            "v3", deviceId, Config.ClientId, "cli", "operator",
            scopesStr, signedAt.ToString(), sigToken, nonce,
            Config.ClientPlatform.Trim().ToLowerInvariant(), "mobile");

        var signature = Sign(payloadStr);

        return new Dictionary<string, object>
        {
            ["minProtocol"] = 3,
            ["maxProtocol"] = 3,
            ["client"] = new Dictionary<string, object>
            {
                ["id"] = Config.ClientId,
                ["version"] = Config.ClientVersion,
                ["platform"] = Config.ClientPlatform,
                ["mode"] = "cli",
                ["deviceFamily"] = "mobile"
            },
            ["caps"] = Array.Empty<string>(),
            ["commands"] = Array.Empty<string>(),
            ["auth"] = auth,
            ["locale"] = "en-US",
            ["userAgent"] = $"openclaw-android/{Config.ClientVersion}",
            ["role"] = "operator",
            ["scopes"] = new[] { "operator.read", "operator.write", "operator.talk.secrets" },
            ["device"] = new Dictionary<string, object>
            {
                ["id"] = deviceId,
                ["publicKey"] = pubB64,
                ["signature"] = signature,
                ["signedAt"] = signedAt,
                ["nonce"] = nonce
            }
        };
    }
}

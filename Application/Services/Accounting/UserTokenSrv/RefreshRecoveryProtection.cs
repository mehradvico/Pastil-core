using System;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Application.Services.Accounting.UserTokenSrv.Dto;
using Entities.Entities.Security;
using Microsoft.Extensions.Configuration;

namespace Application.Services.Accounting.UserTokenSrv;

public sealed class RefreshRecoveryProtection(IConfiguration configuration)
{
    public const int WindowHours = 24;
    private const string LegacyKeyId = "legacy-jwt-v1";
    private string ActiveKeyId => configuration["RefreshRecovery:ActiveKeyId"];
    public bool EnrollmentEnabled => configuration.GetValue<bool>("RefreshRecovery:EnableEnrollment");

    public string Endpoint(string action)
    {
        if (!Uri.TryCreate(configuration["RefreshRecovery:PublicOrigin"], UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || uri.AbsolutePath != "/" || uri.UserInfo.Length != 0 ||
            uri.Query.Length != 0 || uri.Fragment.Length != 0)
            throw new InvalidOperationException("Invalid refresh recovery origin.");
        return uri.GetLeftPart(UriPartial.Authority) + "/api/Account/" + action;
    }

    public void CheckEnrollmentConfiguration()
    {
        _ = Endpoint("signin");
        CryptographicOperations.ZeroMemory(ReadKey(ActiveKeyId));
    }

    private byte[] ReadKey(string id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 40 ||
            !System.Text.RegularExpressions.Regex.IsMatch(id, @"\A[A-Za-z0-9_-]+\z"))
            throw new InvalidOperationException("Invalid recovery encryption key identifier.");
        var value = configuration["RefreshRecovery:Keys:" + id];
        var key = new byte[32];
        if (value == null || !Convert.TryFromBase64String(value, key, out var size) || size != key.Length)
            throw new InvalidOperationException("Missing or invalid recovery encryption key.");
        return key;
    }

    private byte[] ReadReceiptKey(UserToken source, string id)
    {
        if (source.InstallationKeyHash != null)
            return ReadKey(id);
        if (id != LegacyKeyId)
            throw new CryptographicException("Invalid legacy recovery key identifier.");

        // Legacy recovery is available even on deployments that have not enabled DPoP enrollment.
        var signingKey = configuration["JWtConfig:key"] ?? throw new InvalidOperationException("Missing JWT signing key.");
        var keyBytes = Encoding.UTF8.GetBytes(signingKey);
        try
        {
            using var hmac = new HMACSHA256(keyBytes);
            return hmac.ComputeHash(Encoding.UTF8.GetBytes("pastil.legacy-refresh-receipt.v1"));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(keyBytes);
        }
    }

    private static byte[] AssociatedData(UserToken source) => Encoding.ASCII.GetBytes(
        FormattableString.Invariant($"pastil.refresh.v1/{source.Id}/{source.SessionId:D}/{source.InstallationKeyHash}/{source.RefreshOperationId:D}/{source.RefreshInputHash}/{source.RecoverUntilUtc.Value.Ticks}"));

    public string Seal(UserToken source, UserTokenDto replacement)
    {
        var id = source.InstallationKeyHash == null ? LegacyKeyId : ActiveKeyId;
        var key = ReadReceiptKey(source, id);
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(replacement);
        try
        {
            using var aes = new AesGcm(key, 16);
            var nonce = RandomNumberGenerator.GetBytes(12);
            var ciphertext = new byte[plaintext.Length];
            var tag = new byte[16];
            aes.Encrypt(nonce, plaintext, ciphertext, tag, AssociatedData(source));
            return string.Join(".", id, Convert.ToBase64String(nonce), Convert.ToBase64String(ciphertext), Convert.ToBase64String(tag));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    public UserTokenDto Open(UserToken source)
    {
        var parts = source.EncryptedReplacement.Split('.');
        if (parts.Length != 4) throw new CryptographicException("Invalid recovery envelope.");
        var ciphertext = Convert.FromBase64String(parts[2]);
        var plaintext = new byte[ciphertext.Length];
        var key = ReadReceiptKey(source, parts[0]);
        try
        {
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(Convert.FromBase64String(parts[1]), ciphertext, Convert.FromBase64String(parts[3]), plaintext, AssociatedData(source));
            return JsonSerializer.Deserialize<UserTokenDto>(plaintext) ?? throw new CryptographicException("Empty recovery envelope.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }
}

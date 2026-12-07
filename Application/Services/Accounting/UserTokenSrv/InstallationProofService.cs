using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Application.Services.Accounting.UserTokenSrv.Dto;
using Application.Common.Security;
using Entities.Entities.Security;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System.Threading.Tasks;

namespace Application.Services.Accounting.UserTokenSrv;

// DPoP token-endpoint profile. Access tokens used at resource endpoints remain Bearer.
public sealed class InstallationProofService(IDataBaseContext db, RefreshRecoveryProtection protection, ISecurityAudit audit)
{
    public static string Digest(string value) =>
        WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    public static string InputHash(RefreshTokenDto input) => Digest(string.Join("\n",
        Digest(string.IsNullOrWhiteSpace(input.Token) ? string.Empty : input.Token), Digest(input.RefreshToken), input.IsAdmin ? "1" : "0",
        input.DeviceId == null ? "-" : Digest(input.DeviceId)));

    private sealed record Verified(string KeyHash, Guid Id, long IssuedAt);

    public async Task<string> VerifyAsync(string jwt, string action, string inputHash, Guid? operation = null)
    {
        var endpoint = protection.Endpoint(action);
        var proof = Parse(jwt, endpoint, inputHash, operation);
        if (proof == null)
        {
            audit.Failure("InstallationProof", detail: "invalid_signature_or_claims");
            return null;
        }
        // Reserve the nonce separately. Even a failed business operation needs a fresh signature on retry.
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await db.AcquireTransactionLockAsync($"dpop:{proof.Id:D}");
        if (!Fresh(proof.IssuedAt) || await db.UsedInstallationProofs.AnyAsync(p => p.Id == proof.Id))
        {
            audit.Failure("InstallationProof", detail: "stale_or_replayed");
            return null;
        }
        db.UsedInstallationProofs.Add(new UsedInstallationProof
        {
            Id = proof.Id,
            ExpiresUtc = DateTimeOffset.FromUnixTimeSeconds(proof.IssuedAt).UtcDateTime.AddMinutes(5)
        });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return proof.KeyHash;
    }

    private static bool Fresh(long iat)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        return iat >= now - 60 && iat <= now + 15;
    }

    private static Verified Parse(string jwt, string endpoint, string inputHash, Guid? operation)
    {
        if (string.IsNullOrEmpty(jwt) || jwt.Length > 4096) return null;
        try
        {
            var parts = jwt.Split('.');
            if (parts.Length != 3) return null;
            using var headerDoc = JsonDocument.Parse(Decode(parts[0]));
            using var claimsDoc = JsonDocument.Parse(Decode(parts[1]));
            var header = headerDoc.RootElement;
            var claims = claimsDoc.RootElement;
            if (!UniqueObject(header) || header.EnumerateObject().Count() != 3 ||
                Read(header, "typ") != "dpop+jwt" || Read(header, "alg") != "ES256" ||
                !header.TryGetProperty("jwk", out var jwk) || !UniqueObject(jwk) ||
                jwk.EnumerateObject().Count() != 4 || Read(jwk, "kty") != "EC" || Read(jwk, "crv") != "P-256")
                return null;
            if (!UniqueObject(claims) || Read(claims, "htm") != "POST" || Read(claims, "htu") != endpoint ||
                Read(claims, "rqh") != inputHash || !claims.TryGetProperty("iat", out var issued) ||
                issued.ValueKind != JsonValueKind.Number || !issued.TryGetInt64(out var iat) || !Fresh(iat) ||
                !Guid.TryParseExact(Read(claims, "jti"), "D", out var id) || id == Guid.Empty ||
                (operation.HasValue ? Read(claims, "op") != operation.Value.ToString("D") : claims.TryGetProperty("op", out _)))
                return null;

            var x = Read(jwk, "x");
            var y = Read(jwk, "y");
            var point = new ECPoint { X = Decode(x), Y = Decode(y) };
            var signature = Decode(parts[2]);
            if (point.X.Length != 32 || point.Y.Length != 32 || signature.Length != 64) return null;
            using var key = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = point });
            if (!key.VerifyData(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]), signature, HashAlgorithmName.SHA256,
                    DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) return null;
            var canonical = $"{{\"crv\":\"P-256\",\"kty\":\"EC\",\"x\":\"{x}\",\"y\":\"{y}\"}}";
            return new Verified(Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(canonical))), id, iat);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or CryptographicException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string Read(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool UniqueObject(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object) return false;
        var names = new HashSet<string>(StringComparer.Ordinal);
        return element.EnumerateObject().All(p => names.Add(p.Name));
    }

    private static byte[] Decode(string encoded)
    {
        if (string.IsNullOrEmpty(encoded)) throw new FormatException();
        var bytes = WebEncoders.Base64UrlDecode(encoded);
        if (WebEncoders.Base64UrlEncode(bytes) != encoded) throw new FormatException();
        return bytes;
    }
}

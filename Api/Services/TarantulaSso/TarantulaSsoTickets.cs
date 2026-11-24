using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace Api.Services.TarantulaSso;

/// <summary>Bounded, ephemeral authorization codes. Restart invalidates pending codes; there is no persisted credential.</summary>
public sealed class TarantulaSsoTickets
{
    public sealed record Ticket(long UserId,string TokenHash,string State,string Challenge,string Audience,DateTimeOffset ExpiresAt);
    private readonly object gate = new();
    private readonly Dictionary<string,Ticket> entries = new(StringComparer.Ordinal);
    public static bool Proof(string? value) => value is {Length:43} && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');
    public static string Origin(IConfiguration configuration)
    {
        var text=(configuration["TarantulaSso:Origin"] ?? "https://t.pastil.pet").TrimEnd('/');
        if(!Uri.TryCreate(text,UriKind.Absolute,out var uri)||uri.Scheme!="https"||!uri.IsDefaultPort||uri.UserInfo.Length>0||uri.GetLeftPart(UriPartial.Authority)!=text)
            throw new InvalidOperationException("Tarantula SSO origin must be one HTTPS origin.");
        return text;
    }
    public string? Issue(Ticket ticket)
    {
        lock(gate)
        {
            foreach(var key in entries.Where(row=>row.Value.ExpiresAt<=DateTimeOffset.UtcNow).Select(row=>row.Key).ToArray())entries.Remove(key);
            // Bound simultaneous handoffs per core admin without growing memory indefinitely.
            var owned=entries.Where(row=>row.Value.UserId==ticket.UserId).OrderBy(row=>row.Value.ExpiresAt).ToArray();
            foreach(var row in owned.Take(Math.Max(0,owned.Length-1)))entries.Remove(row.Key);
            if(entries.Count>=128)return null;
            var code=Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
            entries.Add(Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(code))),ticket);return code;
        }
    }
    public Ticket? Consume(string code,string state,string verifier,string audience)
    {
        if(!Proof(code)||!Proof(state)||!Proof(verifier))return null;
        var hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(code)));
        lock(gate)
        {
            if(!entries.TryGetValue(hash,out var ticket))return null;
            if(ticket.ExpiresAt<=DateTimeOffset.UtcNow){entries.Remove(hash);return null;}
            var challenge=Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
            if(ticket.Audience!=audience||!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(ticket.State),Encoding.ASCII.GetBytes(state))||!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(ticket.Challenge),Encoding.ASCII.GetBytes(challenge)))return null;
            entries.Remove(hash);return ticket;
        }
    }
}

using System.Security.Cryptography;
using Application.Services.Accounting.UserTokenSrv;
using Application.Services.Accounting.UserTokenSrv.Dto;
using Entities.Entities.Security;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Application.Tests.Security;

public class RefreshRecoveryProtectionTests
{
    [Fact]
    public void Another_replica_can_recover_the_original_pair_and_expiries_after_key_rotation()
    {
        var settings = new ConfigurationBuilder().AddInMemoryCollection().Build();
        settings["RefreshRecovery:ActiveKeyId"] = "original";
        settings["RefreshRecovery:Keys:original"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var first = new RefreshRecoveryProtection(settings);
        var source = new UserToken
        {
            Id = 12, SessionId = Guid.NewGuid(), InstallationKeyHash = "demo-key-thumbprint",
            RefreshOperationId = Guid.NewGuid(), RefreshInputHash = "demo-input-hash", RecoverUntilUtc = DateTime.UtcNow.AddHours(24)
        };
        var issued = new UserTokenDto
        {
            Token = "demo.access", RefreshToken = "p1.demo-refresh", RefreshProtocol = "dpop-v1",
            TokenExp = DateTime.UtcNow.AddMinutes(30), RefreshTokenExp = DateTime.UtcNow.AddDays(7)
        };
        source.EncryptedReplacement = first.Seal(source, issued);
        settings["RefreshRecovery:ActiveKeyId"] = "next";
        settings["RefreshRecovery:Keys:next"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var second = new RefreshRecoveryProtection(settings);
        var recovered = second.Open(source);

        Assert.Equal(issued.Token, recovered.Token);
        Assert.Equal(issued.RefreshToken, recovered.RefreshToken);
        Assert.Equal(issued.TokenExp, recovered.TokenExp);
        Assert.Equal(issued.RefreshTokenExp, recovered.RefreshTokenExp);
        Assert.Equal(issued.RefreshProtocol, recovered.RefreshProtocol);
        Assert.DoesNotContain(issued.RefreshToken, source.EncryptedReplacement);

        source.RecoverUntilUtc = source.RecoverUntilUtc.Value.AddHours(1);
        Assert.ThrowsAny<CryptographicException>(() => second.Open(source));
    }
}

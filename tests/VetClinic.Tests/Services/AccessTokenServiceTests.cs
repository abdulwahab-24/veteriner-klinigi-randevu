using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Services;

namespace VetClinic.Tests.Services;

public class AccessTokenServiceTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    [Fact]
    public async Task Create_StoresOnlyHash_AndValidateReturnsOwner()
    {
        await using var db = database.CreateContext();
        var user = await TestData.UserAsync(db, $"t.{Guid.NewGuid():N}@test");
        var service = new AccessTokenService(db);

        var (token, error) = await service.CreateAsync(user.Id, "Test", 30);

        Assert.Null(error);
        Assert.StartsWith(AccessTokenService.Prefix, token);
        var saved = await db.McpAccessTokens.AsNoTracking().SingleAsync(t => t.UserId == user.Id);
        Assert.Equal(SHA256.HashData(Encoding.UTF8.GetBytes(token!)), saved.TokenHash);
        Assert.Equal(token![..12], saved.TokenPrefix);
        Assert.Equal(user.Id, await service.ValidateAsync(token));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-token")]
    [InlineData("vc_doesnotexist")]
    public async Task Validate_RejectsUnknownTokens(string? token)
    {
        await using var db = database.CreateContext();
        Assert.Null(await new AccessTokenService(db).ValidateAsync(token));
    }

    [Fact]
    public async Task RevokedOrExpiredTokens_AreRejected_AndOnlyOwnerCanRevoke()
    {
        await using var db = database.CreateContext();
        var user = await TestData.UserAsync(db, $"t.{Guid.NewGuid():N}@test");
        var other = await TestData.UserAsync(db, $"o.{Guid.NewGuid():N}@test");
        var service = new AccessTokenService(db);
        var (revoked, _) = await service.CreateAsync(user.Id, "Revoked", 30);
        var (expired, _) = await service.CreateAsync(user.Id, "Expired", 30);
        var ids = await db.McpAccessTokens.Where(t => t.UserId == user.Id).OrderBy(t => t.Id).Select(t => t.Id).ToListAsync();

        Assert.False(await service.RevokeAsync(other.Id, ids[0]));   // someone else's token
        Assert.Equal(user.Id, await service.ValidateAsync(revoked));
        Assert.True(await service.RevokeAsync(user.Id, ids[0]));
        await db.McpAccessTokens.Where(t => t.Id == ids[1])
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.ExpiresAt, DateTime.Now.AddMinutes(-1)));
        db.ChangeTracker.Clear(); // like a new web request: read the tokens again from the database

        Assert.Null(await service.ValidateAsync(revoked));
        Assert.Null(await service.ValidateAsync(expired));
    }

    [Fact]
    public async Task ActiveTokensPerUser_AreLimited()
    {
        await using var db = database.CreateContext();
        var user = await TestData.UserAsync(db, $"t.{Guid.NewGuid():N}@test");
        var service = new AccessTokenService(db);

        for (var i = 0; i < AccessTokenService.MaxActiveTokensPerUser; i++)
            Assert.Null((await service.CreateAsync(user.Id, $"T{i}", 7)).Error);

        var (token, error) = await service.CreateAsync(user.Id, "One too many", 7);
        Assert.Null(token);
        Assert.NotNull(error);
    }
}

using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Entities;

namespace VetClinic.Web.Services;

/// <summary>
/// Personal access tokens for the REST API and the MCP server ("Authorization: Bearer vc_...").
/// The token is 32 random bytes; only its SHA-256 hash is stored, so a database leak does not
/// reveal usable tokens. The plaintext is shown to the user exactly once.
/// </summary>
public class AccessTokenService(VetClinicDbContext db)
{
    public const string Prefix = "vc_";
    public const int MaxActiveTokensPerUser = 5;

    /// <summary>Creates a token and returns the plaintext (or an error message).</summary>
    public async Task<(string? Token, string? Error)> CreateAsync(string userId, string name, int validDays)
    {
        var now = DateTime.Now;
        var activeCount = await db.McpAccessTokens.CountAsync(t => t.UserId == userId && t.RevokedAt == null && t.ExpiresAt > now);
        if (activeCount >= MaxActiveTokensPerUser)
            return (null, $"En fazla {MaxActiveTokensPerUser} etkin anahtarınız olabilir. Önce kullanmadığınız birini iptal edin.");

        var token = Prefix + Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        db.McpAccessTokens.Add(new McpAccessToken
        {
            UserId = userId,
            Name = name.Trim(),
            TokenPrefix = token[..12],
            TokenHash = Hash(token),
            Scopes = "api mcp",
            CreatedAt = now,
            ExpiresAt = now.AddDays(validDays)
        });
        await db.SaveChangesAsync();
        return (token, null);
    }

    /// <summary>Returns the owner's user id for a valid, unexpired, unrevoked token; otherwise null.</summary>
    public async Task<string?> ValidateAsync(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || !token.StartsWith(Prefix) || token.Length > 100)
            return null;

        var hash = Hash(token);
        var now = DateTime.Now;
        var entity = await db.McpAccessTokens.FirstOrDefaultAsync(t => t.TokenHash == hash);
        if (entity == null || entity.RevokedAt != null || entity.ExpiresAt <= now)
            return null;

        // Updating "last used" at most once a minute keeps database writes low.
        if (entity.LastUsedAt == null || entity.LastUsedAt < now.AddMinutes(-1))
        {
            entity.LastUsedAt = now;
            await db.SaveChangesAsync();
        }
        return entity.UserId;
    }

    public Task<List<McpAccessToken>> ListAsync(string userId) =>
        db.McpAccessTokens.Where(t => t.UserId == userId).OrderByDescending(t => t.CreatedAt).ToListAsync();

    /// <summary>Revokes one of the user's own tokens. Returns false if it is not theirs.</summary>
    public async Task<bool> RevokeAsync(string userId, int tokenId)
    {
        var token = await db.McpAccessTokens.FirstOrDefaultAsync(t => t.Id == tokenId && t.UserId == userId);
        if (token == null)
            return false;
        token.RevokedAt ??= DateTime.Now;
        await db.SaveChangesAsync();
        return true;
    }

    private static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

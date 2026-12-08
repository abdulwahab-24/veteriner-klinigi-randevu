namespace VetClinic.Web.Models.Entities;

/// <summary>
/// Personal access token for the REST API and the MCP endpoint. The plaintext token is shown to
/// the user once and never stored; only its SHA-256 hash (32 bytes) is saved.
/// </summary>
public class McpAccessToken
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser User { get; set; } = null!;

    public string Name { get; set; } = string.Empty;
    public string TokenPrefix { get; set; } = string.Empty;
    public byte[] TokenHash { get; set; } = [];
    public string Scopes { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? LastUsedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
}

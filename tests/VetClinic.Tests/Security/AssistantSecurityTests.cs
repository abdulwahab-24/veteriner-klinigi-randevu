using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using VetClinic.Web.Controllers;
using VetClinic.Web.Services.Assistant;
using System.Globalization;

namespace VetClinic.Tests.Security;

public class AssistantSecurityTests
{
    private static readonly Offer Slot = new(1, "Test", 2, "Service", 3, "Doctor",
        new DateTime(2030, 1, 1, 11, 0, 0), 30, 500);

    [Fact]
    public void ConfirmationIsBoundToAccountAndChannel()
    {
        using var memory = new MemoryCache(new MemoryCacheOptions());
        var store = new ConfirmationStore(memory);
        var key = store.Issue("a", "web:1", Slot);
        Assert.Null(store.Take("b", "web:1", key));
        Assert.Null(store.Take("a", "web:2", key));
        Assert.Null(store.Take("a", "mcp", key));
        Assert.Equal(Slot, store.Take("a", "web:1", key));
        Assert.Null(store.Take("a", "web:1", key));
    }

    [Fact]
    public async Task ParallelConfirmationsHaveOneWinner()
    {
        using var memory = new MemoryCache(new MemoryCacheOptions());
        var store = new ConfirmationStore(memory);
        var key = store.Issue("member", "mcp", Slot);
        var results = await Task.WhenAll(Enumerable.Range(0, 24)
            .Select(_ => Task.Run(() => store.Take("member", "mcp", key))));
        Assert.Single(results, x => x != null);
    }

    [Theory]
    [InlineData("yarın", "2026-12-19")]
    [InlineData("21 Aralık", "2026-12-21")]
    [InlineData("5 Ocak", "2027-01-05")]
    [InlineData("28 Aralık 2026", "2026-12-28")]
    [InlineData("2026-12-28", "2026-12-28")]
    public void ClinicDateUsesTheProvidedClock(string text, string expected)
    {
        Assert.True(AssistantService.TryClinicDate(text, new DateOnly(2026, 12, 18), out var date));
        Assert.Equal(expected, date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("Monday", "2026-12-21")]
    [InlineData("الاثنين", "2026-12-21")]
    [InlineData("pazartesi", "2026-12-21")]
    public void ClinicDateUnderstandsLocalizedWeekdays(string text, string expected)
    {
        Assert.True(AssistantService.TryClinicDate(text, new DateOnly(2026, 12, 18), out var date));
        Assert.Equal(expected, date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void RejectsInjectedIdentityOrWriteArguments()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ChatInput>("""{"userId":"foreign"}"""));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ToolPlan>("""{"confirm":true}"""));
    }

    [Theory]
    [InlineData("https://example.com/v1/")]
    [InlineData("http://127.0.0.1.example.com/")]
    [InlineData("file:///data")]
    public async Task ProviderRejectsNonLocalAddresses(string url)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Assistant:BaseUrl"] = url }).Build();
        using var client = new HttpClient();
        var provider = new LocalModel(client, config);
        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.PlanAsync("test", null, [], [],
            new DateOnly(2026, 12, 18), default));
    }
}

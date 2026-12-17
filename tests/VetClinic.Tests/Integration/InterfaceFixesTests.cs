using System.Net;
using System.Text;
using VetClinic.Web.Controllers;

namespace VetClinic.Tests.Integration;

/// <summary>
/// Interface fixes over real HTTP:
/// - Empty error statuses of the web pages are shown as a readable page in the site layout
///   (UseStatusCodePagesWithReExecute in Program.cs). The status code stays the same, and the REST API
///   and the MCP endpoint keep their plain error answers.
/// - A past booking date gets its own message instead of "no free time on this day".
/// - Pages that consist only of a message have a main heading (h1).
/// Read-only: uses the shared authorization test data without changing it.
/// </summary>
[Collection(AuthorizationCollection.Name)]
public class InterfaceFixesTests(AuthorizationTestHost host)
{
    [Fact]
    public async Task RecordOfAnotherOwner_ShowsTheNotFoundPage_WithStatus404()
    {
        using var memberB = await host.SignInAsync(host.MemberB);

        var response = await memberB.GetAsync($"/Pets/Details/{host.PetA.Id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("<h1>Sayfa bulunamadı</h1>", html);
        Assert.Contains("Panele dön", html);
        // Same text as for a record that does not exist: the page must not reveal that the pet exists.
        Assert.DoesNotContain(host.PetA.Name, html);
    }

    [Fact]
    public async Task UnknownAddress_WhenSignedOut_ShowsTheNotFoundPage_WithStatus404()
    {
        using var anonymous = host.CreateClient();

        var response = await anonymous.GetAsync("/Nope/Nothing");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("<h1>Sayfa bulunamadı</h1>", html);
        Assert.Contains("Ana sayfaya dön", html);
    }

    [Fact]
    public async Task Api_NotFound_StaysWithoutAnHtmlPage()
    {
        using var api = host.CreateClient();
        api.DefaultRequestHeaders.Authorization = new("Bearer", await host.CreateTokenAsync(host.MemberB));

        var response = await api.GetAsync($"/api/pets/{host.PetA.Id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.NotEqual("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain("Sayfa bulunamadı", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Mcp_Unauthorized_StaysWithoutAnHtmlPage()
    {
        // A JSON-RPC call without a token (the MCP endpoint only accepts POST).
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}""", Encoding.UTF8, "application/json")
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        using var anonymous = host.CreateClient();

        var response = await anonymous.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(string.Empty, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Booking_WithAPastDate_ShowsThePastDateMessage_AndNoSlotSearch()
    {
        using var memberA = await host.SignInAsync(host.MemberA);
        var yesterday = DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd");

        var html = await HttpAssert.OkAsync(await memberA.GetAsync(
            $"/Appointments/Create?PetId={host.PetA.Id}&ServiceId={host.Service.Id}&Date={yesterday}"));

        Assert.Contains(AppointmentsController.PastDateMessage, html);
        Assert.DoesNotContain("Bu gün için uygun saat yok", html);
    }

    [Fact]
    public async Task Api_MissingFields_Return400_WithTurkishMessages()
    {
        using var api = host.CreateClient();
        api.DefaultRequestHeaders.Authorization = new("Bearer", await host.CreateTokenAsync(host.MemberA));

        var booking = await api.PostAsync("/api/appointments",
            new StringContent($$"""{"petId":{{host.PetA.Id}}}""", Encoding.UTF8, "application/json"));
        var status = await api.PostAsync($"/api/appointments/{host.UpcomingA.Id}/status",
            new StringContent("{}", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, booking.StatusCode);
        var bookingBody = await booking.Content.ReadAsStringAsync();
        Assert.Contains("serviceId zorunludur.", bookingBody);
        Assert.Contains("veterinarianId zorunludur.", bookingBody);
        Assert.Contains("start zorunludur", bookingBody);
        Assert.DoesNotContain("field is required", bookingBody);

        Assert.Equal(HttpStatusCode.BadRequest, status.StatusCode);
        Assert.Contains("status zorunludur", await status.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AccessDeniedPage_HasAMainHeading()
    {
        using var memberA = await host.SignInAsync(host.MemberA);
        HttpAssert.AccessDenied(await memberA.GetAsync("/Veterinarians"));

        var html = await HttpAssert.OkAsync(await memberA.GetAsync("/Account/AccessDenied"));

        Assert.Contains("<h1>Bu sayfaya erişim yetkiniz yok</h1>", html);
    }
}

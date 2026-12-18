using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using VetClinic.Web.Data;
using VetClinic.Web.Models.Entities;
using VetClinic.Web.Services;
using static VetClinic.Tests.Mcp.McpTestHost;

namespace VetClinic.Tests.Mcp;

/// <summary>
/// The MCP server end to end: real HTTP requests to /mcp, real token authentication, the official MCP
/// client, and the real SQL Server database. Checks the three tools required by the assignment
/// (uygun_saatler, asi_takvimi, randevu_olustur), that booking really writes to the database, that MCP
/// and the REST API see the same data through the same services, and that users only reach their own data.
/// </summary>
public class McpToolsIntegrationTests(McpTestHost host) : IClassFixture<McpTestHost>
{
    /// <summary>A Monday at least 3 days ahead, so every slot is in the future.</summary>
    private static readonly DateOnly Monday = NextMonday();

    private static DateOnly NextMonday()
    {
        var day = DateOnly.FromDateTime(DateTime.Today.AddDays(3));
        while (day.DayOfWeek != DayOfWeek.Monday)
            day = day.AddDays(1);
        return day;
    }

    private static string Date => Monday.ToString("yyyy-MM-dd");
    private static string At(int hour, int minute = 0) => $"{Date}T{hour:00}:{minute:00}";

    /// <summary>A veterinarian working Monday 10:00-12:00 who offers a new 30-minute service.</summary>
    private async Task<(Veterinarian Vet, ClinicService Service)> ArrangeVetAsync(string vetName = "Ali")
    {
        await using var db = host.Database.CreateContext();
        var vet = await TestData.VeterinarianAsync(db, vetName);
        var service = await TestData.ServiceAsync(db, "MCP-" + Guid.NewGuid().ToString("N")[..8]);
        db.VeterinarianClinicServices.Add(new VeterinarianClinicService { VeterinarianId = vet.Id, ServiceId = service.Id });
        db.VeterinarianAvailabilities.Add(new VeterinarianAvailability
        {
            VeterinarianId = vet.Id, DayOfWeek = DayOfWeek.Monday, StartTime = new TimeOnly(10, 0), EndTime = new TimeOnly(12, 0)
        });
        await db.SaveChangesAsync();
        return (vet, service);
    }

    private async Task<Pet> PetAsync(Owner owner, string name)
    {
        await using var db = host.Database.CreateContext();
        return await TestData.PetAsync(db, owner, name);
    }

    private static ValueTask<ModelContextProtocol.Protocol.CallToolResult> CallAsync(McpClient client, string tool, object args) =>
        client.CallToolAsync(tool, JsonSerializer.Deserialize<Dictionary<string, object?>>(JsonSerializer.Serialize(args))!);

    private static List<string> SlotStarts(JsonElement vets, int vetId) =>
        vets.EnumerateArray()
            .Where(v => v.GetProperty("veterinarianId").GetInt32() == vetId)
            .SelectMany(v => v.GetProperty("slots").EnumerateArray())
            .Select(s => s.GetProperty("start").GetDateTime().ToString("HH:mm"))
            .ToList();

    // ----- Authentication -----

    [Fact]
    public async Task Mcp_WithoutValidToken_Returns401()
    {
        var (userId, _, token) = await host.CreateMemberAsync("Anahtar");
        var initialize = """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""";

        async Task<HttpStatusCode> PostAsync(string? bearer)
        {
            using var client = host.CreateHttpClient(bearer);
            using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = new StringContent(initialize, Encoding.UTF8, "application/json") };
            request.Headers.Accept.ParseAdd("application/json");
            request.Headers.Accept.ParseAdd("text/event-stream");
            return (await client.SendAsync(request)).StatusCode;
        }

        Assert.Equal(HttpStatusCode.Unauthorized, await PostAsync(null));
        Assert.Equal(HttpStatusCode.Unauthorized, await PostAsync("vc_bu-anahtar-gecersiz"));
        Assert.Equal(HttpStatusCode.OK, await PostAsync(token));

        // A revoked token stops working immediately.
        using (var scope = host.Factory.Services.CreateScope())
        {
            var tokens = scope.ServiceProvider.GetRequiredService<AccessTokenService>();
            var id = (await tokens.ListAsync(userId)).Single().Id;
            Assert.True(await tokens.RevokeAsync(userId, id));
        }
        Assert.Equal(HttpStatusCode.Unauthorized, await PostAsync(token));
    }

    [Fact]
    public async Task ToolsList_ContainsRequiredTools_WithCorrectReadWriteHints()
    {
        var (_, _, token) = await host.CreateMemberAsync("Liste");
        await using var client = await host.ConnectAsync(token);

        var tools = (await client.ListToolsAsync()).ToDictionary(t => t.Name);

        Assert.Equal("veteriner-klinigi", client.ServerInfo?.Name);
        Assert.True(tools["uygun_saatler"].ProtocolTool.Annotations?.ReadOnlyHint);
        Assert.True(tools["asi_takvimi"].ProtocolTool.Annotations?.ReadOnlyHint);
        Assert.False(tools["randevu_olustur"].ProtocolTool.Annotations?.ReadOnlyHint);
        Assert.Contains("hayvan_adi", tools["randevu_olustur"].JsonSchema.GetRawText());
    }

    // ----- uygun_saatler -----

    [Fact]
    public async Task UygunSaatler_ReturnsTheSameSlotsAsTheSharedAppointmentService()
    {
        var (vet, service) = await ArrangeVetAsync();
        var (_, _, token) = await host.CreateMemberAsync("Saat");
        await using var client = await host.ConnectAsync(token);

        var vets = Json(await CallAsync(client, "uygun_saatler", new { hizmet = service.Name, tarih = Date }));

        await using var db = host.Database.CreateContext();
        var direct = await new AppointmentService(db).GetAvailableSlotsAsync(vet.Id, service.Id, Monday);
        Assert.Equal(["10:00", "10:15", "10:30", "10:45", "11:00", "11:15", "11:30"], SlotStarts(vets, vet.Id));
        Assert.Equal(direct.Select(s => s.Start.ToString("HH:mm")), SlotStarts(vets, vet.Id));
    }

    [Fact]
    public async Task UygunSaatler_WithPetName_LeavesOutTimesWhenThePetIsBusy()
    {
        var (vet, service) = await ArrangeVetAsync();
        var (otherVet, _) = await ArrangeVetAsync("Zeynep");
        var (_, owner, token) = await host.CreateMemberAsync("Meşgul");
        var pet = await PetAsync(owner, "Boncuk");
        await using (var db = host.Database.CreateContext())
        {
            // The pet already has 10:00-10:30 with another veterinarian.
            await TestData.AppointmentAsync(db, pet, otherVet, service, Monday.ToDateTime(new TimeOnly(10, 0)));
        }
        await using var client = await host.ConnectAsync(token);

        var withoutPet = Json(await CallAsync(client, "uygun_saatler", new { hizmet = service.Name, tarih = Date }));
        var withPet = Json(await CallAsync(client, "uygun_saatler", new { hizmet = service.Name, tarih = Date, hayvan_adi = "Boncuk" }));

        Assert.Contains("10:00", SlotStarts(withoutPet, vet.Id));
        Assert.Equal(["10:30", "10:45", "11:00", "11:15", "11:30"], SlotStarts(withPet, vet.Id));
    }

    [Fact]
    public async Task UygunSaatler_VeterinarianFilter_MatchesTurkishLetters()
    {
        var (vet, service) = await ArrangeVetAsync("İlker");
        var (_, _, token) = await host.CreateMemberAsync("Filtre");
        await using var client = await host.ConnectAsync(token);

        var vets = Json(await CallAsync(client, "uygun_saatler", new { hizmet = service.Name, tarih = Date, hekim = "ilker" }));

        Assert.Equal(vet.Id, Assert.Single(vets.EnumerateArray()).GetProperty("veterinarianId").GetInt32());
    }

    [Fact]
    public async Task UygunSaatler_InvalidInput_ReturnsTurkishToolError()
    {
        var (_, service) = await ArrangeVetAsync();
        var (_, _, token) = await host.CreateMemberAsync("Hata");
        await using var client = await host.ConnectAsync(token);

        var badDate = await CallAsync(client, "uygun_saatler", new { hizmet = service.Name, tarih = "21.12.2026" });
        var unknownService = await CallAsync(client, "uygun_saatler", new { hizmet = "Olmayan Hizmet XYZ", tarih = Date });

        Assert.True(badDate.IsError);
        Assert.Contains("yyyy-MM-dd", Text(badDate));
        Assert.True(unknownService.IsError);
        Assert.Contains("hizmeti bulunamadı", Text(unknownService));
    }

    // ----- randevu_olustur -----

    [Fact]
    public async Task RandevuOlustur_WritesPendingAppointmentToDatabase_VisibleThroughRestApi()
    {
        var (vet, service) = await ArrangeVetAsync();
        var (userId, owner, token) = await host.CreateMemberAsync("Kayıt");
        var pet = await PetAsync(owner, "Pamuk");
        await using var client = await host.ConnectAsync(token);

        var preview = Json(await CallAsync(client, "randevu_olustur", new
        {
            hayvan_adi = "Pamuk", hizmet = service.Name, hekim_id = vet.Id, baslangic = At(10, 30), notlar = "Öksürük"
        }));
        Assert.True(preview.GetProperty("confirmationRequired").GetBoolean());
        var confirmed = new
        {
            hayvan_adi = "Pamuk", hizmet = service.Name, hekim_id = vet.Id, baslangic = At(10, 30),
            notlar = "Öksürük", onay = preview.GetProperty("onay").GetString()
        };
        var created = Json(await CallAsync(client, "randevu_olustur", confirmed));
        Assert.True((await CallAsync(client, "randevu_olustur", confirmed)).IsError);
        var id = created.GetProperty("id").GetInt32();

        // The row is really in SQL Server (read with a fresh context, not the one the request used).
        await using (var db = host.Database.CreateContext())
        {
            var row = await db.Appointments.SingleAsync(a => a.Id == id);
            Assert.Equal(pet.Id, row.PetId);
            Assert.Equal(vet.Id, row.VeterinarianId);
            Assert.Equal(Monday.ToDateTime(new TimeOnly(10, 30)), row.StartDateTime);
            Assert.Equal(Monday.ToDateTime(new TimeOnly(11, 0)), row.EndDateTime);
            Assert.Equal(AppointmentStatus.Pending, row.Status);
            Assert.Equal(userId, row.CreatedByUserId);
            Assert.Equal(service.Name, row.ServiceNameSnapshot);
            Assert.Equal("Öksürük", row.Notes);
        }

        // The same appointment through the REST API with the same token.
        using var http = host.CreateHttpClient(token);
        var viaApi = await http.GetFromJsonAsync<JsonElement>($"/api/appointments/{id}");
        Assert.Equal("Pending", viaApi.GetProperty("status").GetString());
        Assert.Equal("Pamuk", viaApi.GetProperty("petName").GetString());

        // The booked time is no longer offered by uygun_saatler.
        var vets = Json(await CallAsync(client, "uygun_saatler", new { hizmet = service.Name, tarih = Date }));
        Assert.DoesNotContain("10:30", SlotStarts(vets, vet.Id));
        Assert.DoesNotContain("10:15", SlotStarts(vets, vet.Id)); // 10:15-10:45 would overlap
    }

    [Fact]
    public async Task RandevuOlustur_TakenSlot_IsRefused_AndNothingIsWritten()
    {
        var (vet, service) = await ArrangeVetAsync();
        var (_, ownerA, tokenA) = await host.CreateMemberAsync("Birinci");
        var (_, ownerB, tokenB) = await host.CreateMemberAsync("İkinci");
        await PetAsync(ownerA, "Tekir");
        await PetAsync(ownerB, "Duman");
        await using var clientA = await host.ConnectAsync(tokenA);
        await using var clientB = await host.ConnectAsync(tokenB);

        var preview = Json(await CallAsync(clientA, "randevu_olustur", new { hayvan_adi = "Tekir", hizmet = service.Name, hekim_id = vet.Id, baslangic = At(11) }));
        Json(await CallAsync(clientA, "randevu_olustur", new { hayvan_adi = "Tekir", hizmet = service.Name, hekim_id = vet.Id, baslangic = At(11), onay = preview.GetProperty("onay").GetString() }));
        var second = await CallAsync(clientB, "randevu_olustur", new { hayvan_adi = "Duman", hizmet = service.Name, hekim_id = vet.Id, baslangic = At(11, 15) });

        Assert.True(second.IsError);
        Assert.Contains("uygun değil", Text(second));
        await using var db = host.Database.CreateContext();
        Assert.Equal(1, await db.Appointments.CountAsync(a => a.VeterinarianId == vet.Id));
    }

    [Fact]
    public async Task RandevuOlustur_ForAnotherOwnersPet_IsRefused()
    {
        var (vet, service) = await ArrangeVetAsync();
        var (_, owner, _) = await host.CreateMemberAsync("Sahip");
        await PetAsync(owner, "Karamel");
        var (_, _, intruderToken) = await host.CreateMemberAsync("Yabancı");
        await using var intruder = await host.ConnectAsync(intruderToken);

        var result = await CallAsync(intruder, "randevu_olustur", new { hayvan_adi = "Karamel", hizmet = service.Name, hekim_id = vet.Id, baslangic = At(10) });

        Assert.True(result.IsError);
        Assert.Contains("bulunamadı", Text(result));
        await using var db = host.Database.CreateContext();
        Assert.False(await db.Appointments.AnyAsync(a => a.VeterinarianId == vet.Id));
    }

    [Fact]
    public async Task RandevuOlustur_AsVeterinarian_IsRefused()
    {
        var (vet, service) = await ArrangeVetAsync();
        var (_, owner, _) = await host.CreateMemberAsync("Hasta");
        await PetAsync(owner, "Paşa");
        var (_, vetToken) = await host.CreateVeterinarianUserAsync("Kerem");
        await using var client = await host.ConnectAsync(vetToken);

        var result = await CallAsync(client, "randevu_olustur", new { hayvan_adi = "Paşa", hizmet = service.Name, hekim_id = vet.Id, baslangic = At(10) });

        Assert.True(result.IsError);
        Assert.Contains("yalnızca hayvan sahipleri", Text(result));
    }

    [Fact]
    public async Task RandevuOlustur_MissingPetNameOrBadTime_ReturnsTurkishToolError()
    {
        var (vet, service) = await ArrangeVetAsync();
        var (_, owner, token) = await host.CreateMemberAsync("Eksik");
        await PetAsync(owner, "Fındık");
        await using var client = await host.ConnectAsync(token);

        var nullName = await CallAsync(client, "randevu_olustur", new { hayvan_adi = (string?)null, hizmet = service.Name, hekim_id = vet.Id, baslangic = At(10) });
        var badTime = await CallAsync(client, "randevu_olustur", new { hayvan_adi = "Fındık", hizmet = service.Name, hekim_id = vet.Id, baslangic = "yarın 10'da" });

        Assert.True(nullName.IsError);
        Assert.Equal("Evcil hayvan adı boş olamaz.", Text(nullName));
        Assert.True(badTime.IsError);
        Assert.Contains("yyyy-MM-ddTHH:mm", Text(badTime));
    }

    // ----- asi_takvimi -----

    [Fact]
    public async Task AsiTakvimi_ReturnsOwnPetsSchedule_AndHidesOtherOwnersPets()
    {
        var (vet, _) = await ArrangeVetAsync();
        var (_, owner, ownerToken) = await host.CreateMemberAsync("Aşılı");
        var pet = await PetAsync(owner, "Minnoş");
        var today = DateOnly.FromDateTime(DateTime.Today);
        await using (var db = host.Database.CreateContext())
        {
            await TestData.VaccinationAsync(db, pet, vet, "Kuduz", DateTime.Today.AddDays(-300), today.AddDays(65));
            await TestData.VaccinationAsync(db, pet, vet, "Karma", DateTime.Today.AddDays(-400), today.AddDays(-35));
        }
        var (_, _, intruderToken) = await host.CreateMemberAsync("Meraklı");
        await using var ownerClient = await host.ConnectAsync(ownerToken);
        await using var intruder = await host.ConnectAsync(intruderToken);

        var schedule = Assert.Single(Json(await CallAsync(ownerClient, "asi_takvimi", new { hayvan_adi = "Minnoş" })).EnumerateArray());
        var hidden = await CallAsync(intruder, "asi_takvimi", new { hayvan_adi = "Minnoş" });

        Assert.Equal(pet.Id, schedule.GetProperty("petId").GetInt32());
        Assert.Equal(2, schedule.GetProperty("history").GetArrayLength());
        var upcoming = Assert.Single(schedule.GetProperty("upcoming").EnumerateArray());
        Assert.Equal("Kuduz", upcoming.GetProperty("vaccineName").GetString());
        Assert.Equal(65, upcoming.GetProperty("daysLeft").GetInt32());
        Assert.Equal("Karma", Assert.Single(schedule.GetProperty("overdue").EnumerateArray()).GetProperty("vaccineName").GetString());
        Assert.True(hidden.IsError);
        Assert.Contains("bulunamadı", Text(hidden));
    }
}

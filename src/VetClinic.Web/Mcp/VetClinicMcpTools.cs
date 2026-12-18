using System.ComponentModel;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using VetClinic.Web.Data;
using VetClinic.Web.Infrastructure;
using VetClinic.Web.Models.Dtos;
using VetClinic.Web.Services;
using VetClinic.Web.Services.Assistant;

namespace VetClinic.Web.Mcp;

/// <summary>
/// MCP tools that an AI assistant or any MCP client (e.g. MCP Inspector) can call at /mcp.
/// Every call is authenticated with the user's personal access token, and the tools use the same
/// services as the web pages, so the assistant can see and do exactly what the user can - no more.
/// Expected problems are returned as MCP error results with a readable Turkish message.
/// </summary>
[McpServerToolType]
public class VetClinicMcpTools(
    VetClinicDbContext db,
    IHttpContextAccessor httpContextAccessor,
    CurrentUserService currentUserService,
    PetService petService,
    VaccinationService vaccinationService,
    AppointmentService appointmentService,
    BookingConfirmation booking,
    ConfirmationStore confirmations)
{
    // ----- Tool definitions (name, description, parameters). The work is done in the *Core methods. -----

    [McpServerTool(Name = "uygun_saatler", Title = "Uygun randevu saatleri", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Belirli bir gün ve hizmet için hangi veteriner hekimlerin hangi saatlerde müsait olduğunu listeler. Hayvan adı verilirse hayvanın başka randevusu olan saatler de çıkarılır. Tüm saatler Türkiye saatidir.")]
    public Task<CallToolResult> UygunSaatler(
        [Description("Hizmet adı veya bir kısmı, örn. 'Genel Muayene', 'aşı'")] string hizmet,
        [Description("Tarih, yyyy-MM-dd biçiminde, örn. 2026-12-21")] string tarih,
        [Description("İsteğe bağlı: hekim adı veya bir kısmı")] string? hekim = null,
        [Description("İsteğe bağlı: randevu alınacak evcil hayvanın adı; verilirse yalnızca bu hayvan için gerçekten alınabilecek saatler listelenir")] string? hayvan_adi = null) =>
        RunAsync(() => UygunSaatlerCore(hizmet, tarih, hekim, hayvan_adi));

    [McpServerTool(Name = "asi_takvimi", Title = "Aşı takvimi", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Evcil hayvanın aşı geçmişini, yaklaşan ve geciken aşılarını gösterir. Yalnızca kullanıcının görmeye yetkili olduğu hayvanlar aranır.")]
    public Task<CallToolResult> AsiTakvimi(
        [Description("Evcil hayvanın adı, örn. 'Pamuk'")] string hayvan_adi) =>
        RunAsync(() => AsiTakvimiCore(hayvan_adi));

    [McpServerTool(Name = "randevularim", Title = "Randevularım", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Kullanıcının bugünden itibaren yaklaşan randevularını ve durumlarını (Bekliyor, Onaylandı, Reddedildi...) listeler.")]
    public Task<CallToolResult> Randevularim() =>
        RunAsync(RandevularimCore);

    [McpServerTool(Name = "randevu_olustur", Title = "Randevu oluştur", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("İlk çağrı yalnızca özet ve onay kodu verir. Özeti kullanıcıya gösterin. Yalnızca açık onayından sonra aynı parametreler ve onay kodu ile tekrar çağırın. Talep Bekliyor durumunda kaydedilir.")]
    public Task<CallToolResult> RandevuOlustur(
        [Description("Evcil hayvanın adı (kullanıcının kendi hayvanı)")] string hayvan_adi,
        [Description("Hizmet adı, örn. 'Genel Muayene'")] string hizmet,
        [Description("Hekimin numarası (uygun_saatler sonucundaki veterinarianId)")] int hekim_id,
        [Description("Başlangıç zamanı, yyyy-MM-ddTHH:mm biçiminde Türkiye saati, örn. 2026-12-21T10:30")] string baslangic,
        [Description("İsteğe bağlı not veya şikayet")] string? notlar = null,
        [Description("İlk çağrıda boş bırakın. Açık kullanıcı onayından sonra gelen tek kullanımlık kod.")] string? onay = null) =>
        RunAsync(() => RandevuOlusturCore(hayvan_adi, hizmet, hekim_id, baslangic, notlar, onay));

    // ----- Tool implementations -----

    private async Task<List<AvailableVeterinarianDto>> UygunSaatlerCore(string hizmet, string tarih, string? hekim, string? hayvan_adi)
    {
        var user = await GetUserAsync();
        var service = await FindServiceAsync(hizmet);
        var date = ParseDate(tarih);
        int? petId = string.IsNullOrWhiteSpace(hayvan_adi) ? null : await FindPetIdAsync(user, hayvan_adi);

        var vets = await appointmentService.GetAvailableVeterinariansAsync(service.Id, date, petId);
        if (!string.IsNullOrWhiteSpace(hekim))
            vets = vets.Where(v => Turkish.CompareInfo.IndexOf(v.Name, hekim.Trim(), CompareOptions.IgnoreCase) >= 0).ToList();
        return vets;
    }

    private async Task<List<VaccinationScheduleDto>> AsiTakvimiCore(string hayvan_adi)
    {
        var user = await GetUserAsync();
        if (string.IsNullOrWhiteSpace(hayvan_adi))
            throw new McpException("Evcil hayvan adı boş olamaz.");

        var schedules = await vaccinationService.GetSchedulesByPetNameAsync(user, hayvan_adi.Trim());
        if (schedules.Count == 0)
            throw new McpException($"'{hayvan_adi}' adında, erişebileceğiniz bir evcil hayvan bulunamadı.");
        return schedules;
    }

    private async Task<List<AppointmentDto>> RandevularimCore()
    {
        var user = await GetUserAsync();
        var today = DateTime.Today;
        var rows = await appointmentService.VisibleAppointments(user)
            .Where(a => a.StartDateTime >= today)
            .OrderBy(a => a.StartDateTime)
            .Take(50)
            .Select(a => new
            {
                a.Id, a.PetId, PetName = a.Pet.Name, a.VeterinarianId,
                VetName = a.Veterinarian.FirstName + " " + a.Veterinarian.LastName,
                a.ServiceNameSnapshot, a.ServicePriceSnapshot, a.StartDateTime, a.EndDateTime, a.Status, a.StatusReason
            })
            .ToListAsync();

        return rows.Select(a => new AppointmentDto(a.Id, a.PetId, a.PetName, a.VeterinarianId, a.VetName,
                a.ServiceNameSnapshot, a.ServicePriceSnapshot, a.StartDateTime, a.EndDateTime,
                a.Status.ToString(), Display.StatusName(a.Status), a.StatusReason))
            .ToList();
    }

    private async Task<object> RandevuOlusturCore(string hayvan_adi, string hizmet, int hekim_id, string baslangic, string? notlar, string? onay)
    {
        var user = await GetUserAsync();
        if (!user.IsAdmin && !user.IsMember)
            throw new McpException("Randevu yalnızca hayvan sahipleri veya yönetici tarafından oluşturulabilir.");

        var petId = await FindPetIdAsync(user, hayvan_adi);
        var service = await FindServiceAsync(hizmet);
        if (!DateTime.TryParseExact(baslangic, ["yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-dd HH:mm"],
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var start))
            throw new McpException("Başlangıç zamanı yyyy-MM-ddTHH:mm biçiminde olmalıdır, örn. 2026-12-21T10:30.");

        if (notlar?.Length > 1000) throw new McpException("Not en fazla 1000 karakter olabilir.");
        if (string.IsNullOrEmpty(onay))
        {
            var offer = await booking.PreviewAsync(user, petId, service.Id, hekim_id, start, notlar);
            if (offer == null) throw new McpException("Bu saat uygun değil. Lütfen uygun_saatler ile tekrar kontrol edin.");
            return new { confirmationRequired = true, summary = offer.Summary, notes = notlar,
                onay = confirmations.Issue(user.UserId, "mcp", offer) };
        }
        if (!Guid.TryParse(onay, out var key) ||
            confirmations.Take(user.UserId, "mcp", key) is not { } pending ||
            pending.PetId != petId || pending.ServiceId != service.Id || pending.VetId != hekim_id ||
            pending.Start != start || pending.Notes != notlar)
            throw new McpException("Onay geçersiz veya süresi doldu. Yeniden özet isteyin.");
        var result = await booking.CommitAsync(user, pending);
        if (!result.Success)
            throw new McpException(result.Error!);

        var created = await db.Appointments
            .Where(a => a.Id == result.AppointmentId)
            .Select(a => new { a.Id, a.PetId, PetName = a.Pet.Name, a.VeterinarianId, VetName = a.Veterinarian.FirstName + " " + a.Veterinarian.LastName,
                               a.ServiceNameSnapshot, a.ServicePriceSnapshot, a.StartDateTime, a.EndDateTime, a.Status })
            .FirstAsync();
        return new AppointmentDto(created.Id, created.PetId, created.PetName, created.VeterinarianId, created.VetName,
            created.ServiceNameSnapshot, created.ServicePriceSnapshot, created.StartDateTime, created.EndDateTime,
            created.Status.ToString(), Display.StatusName(created.Status), null);
    }

    // ----- Result handling -----

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) // keep Turkish letters readable
    };

    /// <summary>
    /// Runs a tool and returns its result as JSON text. An expected problem (wrong date, slot taken,
    /// pet not found...) is signalled with McpException inside the tool and returned here as an MCP
    /// error result (isError = true) with the Turkish message, so the assistant can explain it.
    /// </summary>
    private static async Task<CallToolResult> RunAsync<T>(Func<Task<T>> tool)
    {
        try
        {
            var value = await tool();
            return new CallToolResult { Content = [new TextContentBlock { Text = JsonSerializer.Serialize(value, JsonOptions) }] };
        }
        catch (McpException ex)
        {
            return new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = ex.Message }] };
        }
    }

    // ----- Helpers -----

    private async Task<CurrentUser> GetUserAsync()
    {
        var principal = httpContextAccessor.HttpContext?.User;
        if (principal?.Identity?.IsAuthenticated != true)
            throw new McpException("Kimlik doğrulaması gerekli.");
        return await currentUserService.GetAsync(principal);
    }

    /// <summary>Hekim names are Turkish: "ilker" must match "İlker", which the invariant culture does not do.</summary>
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>
    /// The id of the user's single active pet with this name. Uses PetService.VisiblePets, so a member
    /// can never reach another owner's pet by guessing its name.
    /// </summary>
    private async Task<int> FindPetIdAsync(CurrentUser user, string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new McpException("Evcil hayvan adı boş olamaz.");

        var ids = await petService.VisiblePets(user)
            .Where(p => p.IsActive && p.Name == name.Trim())
            .Select(p => p.Id)
            .ToListAsync();
        return ids.Count switch
        {
            0 => throw new McpException($"'{name}' adında, randevu alabileceğiniz bir evcil hayvan bulunamadı."),
            1 => ids[0],
            _ => throw new McpException($"'{name}' adında birden fazla hayvan var; lütfen web arayüzünden randevu alın.")
        };
    }

    private async Task<Models.Entities.ClinicService> FindServiceAsync(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new McpException("Hizmet adı boş olamaz.");

        var matches = await db.ClinicServices.Where(s => s.IsActive && s.Name.Contains(name.Trim())).ToListAsync();
        var exact = matches.FirstOrDefault(s => s.Name.Equals(name.Trim(), StringComparison.CurrentCultureIgnoreCase));
        if (exact != null)
            return exact;
        if (matches.Count == 1)
            return matches[0];

        var all = await db.ClinicServices.Where(s => s.IsActive).OrderBy(s => s.Name).Select(s => s.Name).ToListAsync();
        throw new McpException(matches.Count == 0
            ? $"'{name}' hizmeti bulunamadı. Mevcut hizmetler: {string.Join(", ", all)}"
            : $"'{name}' birden fazla hizmetle eşleşiyor: {string.Join(", ", matches.Select(m => m.Name))}");
    }

    private static DateOnly ParseDate(string text)
    {
        if (!DateOnly.TryParseExact(text?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            throw new McpException("Tarih yyyy-MM-dd biçiminde olmalıdır, örn. 2026-12-21.");

        var today = DateOnly.FromDateTime(DateTime.Today);
        if (date < today || date > today.AddDays(AppointmentService.MaxDaysAhead))
            throw new McpException($"Tarih bugün ile {AppointmentService.MaxDaysAhead} gün sonrası arasında olmalıdır.");
        return date;
    }
}

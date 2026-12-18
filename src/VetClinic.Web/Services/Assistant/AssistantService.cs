using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using VetClinic.Web.Data;
using VetClinic.Web.Infrastructure;
using VetClinic.Web.Models.Entities;

namespace VetClinic.Web.Services.Assistant;

public record Card(string Title, string Detail, Guid? Choice = null);
public record Reply(string Text, List<Card>? Cards = null, Guid? Confirmation = null, string? Tool = null);

public sealed class Conversation
{
    public SemaphoreSlim Mutex { get; } = new(1);
    public ToolPlan? Previous { get; set; }
    public Dictionary<Guid, Offer> Choices { get; } = [];
    public Guid? Confirmation { get; set; }
    public DateTime Expires { get; set; }
}

public sealed class AssistantService(VetClinicDbContext db, IAssistantModel model, IMemoryCache cache,
    PetService pets, VaccinationService vaccines, AppointmentService appointments,
    ConfirmationStore confirmations, BookingConfirmation booking)
{
    private static bool Equal(string a, string b) =>
        CultureInfo.GetCultureInfo("tr-TR").CompareInfo.Compare(a.Trim(), b.Trim(),
            CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) == 0;

    public async Task<Reply> RespondAsync(CurrentUser user, Guid chat, string action, string? message, Guid? key, CancellationToken ct)
    {
        if (!user.IsMember || user.IsAdmin || user.IsVeterinarian ||
            !await db.Owners.AnyAsync(o => o.Id == user.OwnerId && o.UserId == user.UserId && o.IsActive, ct))
            return new("Bu özellik yalnızca aktif üye profilleri içindir.");

        var state = cache.GetOrCreate((user.UserId, chat), e =>
        {
            e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(15);
            return new Conversation();
        })!;
        if (!await state.Mutex.WaitAsync(0, ct)) return new("Önceki isteğiniz sürüyor.");
        try
        {
            const string expired = "Seçim geçersiz, kullanılmış veya süresi dolmuş. Lütfen yeniden saat seçin.";
            string channel = "web:" + chat;
            if (action == "confirm")
            {
                if (!key.HasValue || key != state.Confirmation ||
                    confirmations.Take(user.UserId, channel, key.Value) is not { } offer)
                    return new(expired);
                state.Confirmation = null;
                var result = await booking.CommitAsync(user, offer);
                if (!result.Success) return new(result.Error ?? "Randevu oluşturulamadı.");
                var saved = await appointments.VisibleAppointments(user).AsNoTracking()
                    .SingleAsync(a => a.Id == result.AppointmentId);
                state.Previous = null;
                return new($"Randevu talebiniz kaydedildi. #{saved.Id}",
                    [new(Display.StatusName(saved.Status), offer.Summary)], Tool: "created");
            }

            if (action == "message" && state.Confirmation is Guid pending && IsExplicitConfirmation(message ?? ""))
                return await CommitConfirmationAsync(user, state, channel, pending, ct);
            if (action == "message" && state.Confirmation is Guid rejected && IsExplicitRejection(message ?? ""))
            {
                confirmations.Take(user.UserId, channel, rejected);
                state.Confirmation = null;
                state.Previous = null;
                return new("Confirmation cancelled. No appointment was created.");
            }
            if (state.Confirmation is Guid old) confirmations.Take(user.UserId, channel, old);
            state.Confirmation = null;
            if (action == "select")
            {
                if (!key.HasValue || state.Expires <= DateTime.UtcNow ||
                    !state.Choices.TryGetValue(key.Value, out var offer)) return new(expired);
                state.Choices.Clear();
                state.Confirmation = confirmations.Issue(user.UserId, channel, offer);
                return new("Bu randevu talebini onaylıyor musunuz? Henüz kaydedilmedi.",
                    [new("Randevu özeti", offer.Summary)], state.Confirmation, "preview");
            }

            state.Choices.Clear();
            if (action is "clear" or "cancel")
            {
                state.Previous = null;
                return new("Seçim temizlendi. Yeni bir talep oluşturulmadı.");
            }
            var catalog = await db.ClinicServices.AsNoTracking().Where(s => s.IsActive).OrderBy(s => s.Name).ToListAsync(ct);
            var authorizedPets = await pets.VisiblePets(user).Where(p => p.IsActive).OrderBy(p => p.Name)
                .Select(p => p.Name).ToListAsync(ct);
            var plan = await model.PlanAsync(message!, state.Previous, authorizedPets,
                catalog.Select(s => s.Name).ToList(), DateOnly.FromDateTime(DateTime.Today), ct);
            plan = GroundNamedEntities(message!, plan, authorizedPets, catalog);
            state.Previous = plan;
            if (plan.Tool == "help")
                return new("Kendi hayvanlarınızın kayıtları, aşıları, uygun saatler ve randevu talepleri konusunda yardımcı olabilirim.");

            var reply = await ExecuteAsync(user, plan, catalog, state, ct);
            if (reply.Cards is not { Count: > 0 }) return reply with { Tool = plan.Tool };
            // Data cards are rendered by the server. No identifying records or authorization keys
            // are sent back to the model, only the non-sensitive aggregate tool result.
            var count = reply.Cards.Count;
            string[] options = plan.Tool switch
            {
                "slots" or "request" => [$"{count} uygun saat buldum.", "Uygun saatleri aşağıda görebilirsiniz."],
                "appointments" => [$"Yaklaşan {count} randevunuz var.", "Yaklaşan randevularınızı listeledim."],
                "vaccines" => ["Aşı takviminizi kontrol ettim.", "Kayıtlı aşı bilgilerini aşağıda görebilirsiniz."],
                "pets" => [$"{count} aktif evcil hayvanınız var.", "Kayıtlı evcil hayvanlarınızı listeledim."],
                _ => ["Sağlık kayıtlarınızı kontrol ettim.", "Kayıtlı sağlık bilgilerini listeledim."]
            };
            var intro = await model.DescribeAsync(message!, plan.Tool, new { count,
                hasSelectableTimes = state.Choices.Count > 0 }, [.. options, "Here are your results.", "إليك النتائج المتاحة."], ct);
            return reply with { Text = (intro + "\n" + reply.Text).Trim(), Tool = plan.Tool };
        }
        finally { state.Mutex.Release(); }
    }

    private async Task<Reply> CommitConfirmationAsync(CurrentUser user, Conversation state, string channel,
        Guid key, CancellationToken ct)
    {
        if (key != state.Confirmation || confirmations.Take(user.UserId, channel, key) is not { } offer)
            return new("This confirmation is invalid or expired. Please choose a time again.");
        state.Confirmation = null;
        var result = await booking.CommitAsync(user, offer);
        if (!result.Success) return new(result.Error ?? "Appointment could not be created.");
        var saved = await appointments.VisibleAppointments(user).AsNoTracking()
            .SingleAsync(a => a.Id == result.AppointmentId, ct);
        state.Previous = null;
        return new($"Appointment request saved. #{saved.Id}",
            [new(Display.StatusName(saved.Status), offer.Summary)], Tool: "created");
    }

    private static bool IsExplicitConfirmation(string value)
    {
        var normalized = NormalizeConfirmation(value);
        return new[] { "confirm appointment", "yes confirm", "yes, confirm", "confirm", "onayla", "onayliyorum",
            "evet onayla", "evet onayliyorum", "tamam onayla", "tamam onayliyorum", "randevuyu onayla",
            "تمام أكد الحجز", "تمام، أكد الحجز", "نعم أكد", "أؤكد الحجز", "موافق أكد الحجز" }
            .Select(NormalizeConfirmation).Contains(normalized, StringComparer.Ordinal);
    }

    private static bool IsExplicitRejection(string value)
    {
        var normalized = NormalizeConfirmation(value);
        return new[] { "iptal", "vazgec", "onaylama", "hayir", "hayır", "cancel", "do not confirm",
            "لا تؤكد", "الغ الحجز", "إلغاء" }.Select(NormalizeConfirmation).Contains(normalized, StringComparer.Ordinal);
    }

    private static string NormalizeConfirmation(string value)
    {
        var plain = new string(value.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray())
            .Replace('،', ' ').Replace(',', ' ').Replace('.', ' ').Replace('!', ' ');
        return string.Join(" ", plain.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static ToolPlan GroundNamedEntities(string message, ToolPlan plan, IReadOnlyList<string> petNames,
        IReadOnlyList<ClinicService> catalog)
    {
        var compare = CultureInfo.GetCultureInfo("tr-TR").CompareInfo;
        bool Mentioned(string name) => name.Length > 0 && compare.IndexOf(message, name,
            CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
        var mentionedPet = petNames.FirstOrDefault(Mentioned);
        var pet = mentionedPet ?? (petNames.Any(n => Equal(n, plan.Pet)) && !Mentioned(plan.Pet) ? "" : plan.Pet);
        var mentionedService = catalog.FirstOrDefault(s => Mentioned(s.Name));
        var service = mentionedService?.Name ?? (catalog.Any(s => Equal(s.Name, plan.Service)) && !Mentioned(plan.Service)
            ? "" : plan.Service);
        var date = plan.Date;
        if ((plan.Tool is "slots" or "request") && TryWeekdayInText(message, DateOnly.FromDateTime(DateTime.Today), out var weekday))
            date = weekday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return plan with { Pet = pet, Service = service, Date = date };
    }

    private static bool TryWeekdayInText(string text, DateOnly today, out DateOnly date)
    {
        var days = new (string[] Names, DayOfWeek Day)[]
        {
            (["pazartesi", "monday", "الاثنين", "الإثنين"], DayOfWeek.Monday),
            (["salı", "tuesday", "الثلاثاء"], DayOfWeek.Tuesday),
            (["çarşamba", "wednesday", "الأربعاء"], DayOfWeek.Wednesday),
            (["perşembe", "thursday", "الخميس"], DayOfWeek.Thursday),
            (["cuma", "friday", "الجمعة"], DayOfWeek.Friday),
            (["cumartesi", "saturday", "السبت"], DayOfWeek.Saturday),
            (["pazar", "sunday", "الأحد"], DayOfWeek.Sunday)
        };
        var normalized = NormalizeConfirmation(text);
        foreach (var (names, day) in days)
            if (names.Any(name => normalized.Contains(NormalizeConfirmation(name), StringComparison.Ordinal)))
            {
                date = today.AddDays(((int)day - (int)today.DayOfWeek + 7) % 7);
                return true;
            }
        date = today;
        return false;
    }

    private async Task<Reply> ExecuteAsync(CurrentUser user, ToolPlan plan, List<ClinicService> catalog,
        Conversation state, CancellationToken ct)
    {
        var cards = new List<Card>();
        if (plan.Tool == "services")
            return new(catalog.Count == 0 ? "No active services are available." : "Active services, durations and prices",
                catalog.Select(s => new Card(s.Name, $"{s.DurationMinutes} min · {s.Price:N2}")).ToList());
        if (plan.Tool == "appointments")
        {
            var rows = await appointments.VisibleAppointments(user)
                .Where(a => a.StartDateTime >= DateTime.Now &&
                    (a.Status == AppointmentStatus.Approved || a.Status == AppointmentStatus.Pending))
                .OrderBy(a => a.StartDateTime).Take(50)
                .Select(a => new { a.Pet.Name, Vet = a.Veterinarian.FirstName + " " + a.Veterinarian.LastName,
                    a.ServiceNameSnapshot, a.StartDateTime, a.ServiceDurationMinutesSnapshot, a.ServicePriceSnapshot, a.Status })
                .ToListAsync(ct);
            foreach (var a in rows)
                cards.Add(new($"{a.Name} · {Display.StatusName(a.Status)}",
                    $"{a.ServiceNameSnapshot} · {a.Vet}\n{a.StartDateTime:dd.MM.yyyy HH:mm} · {a.ServiceDurationMinutesSnapshot} dk · {a.ServicePriceSnapshot:N2} ₺"));
            return new(cards.Count == 0 ? "Yaklaşan randevunuz yok." :
                "Bekliyor: Hekim yanıtı bekleniyor. Onaylandı: Randevu kesinleşti.", cards);
        }

        var mine = await pets.VisiblePets(user).Where(p => p.IsActive)
            .Select(p => new { p.Id, p.Name, p.Species, p.Breed }).OrderBy(p => p.Name).ToListAsync(ct);
        if (plan.Tool == "pets")
            return new(mine.Count == 0 ? "Aktif evcil hayvanınız yok." : "Evcil hayvanlarım",
                mine.Select(p => new Card(p.Name, $"{Display.SpeciesName(p.Species)} {p.Breed}")).ToList());

        var selected = mine.Where(p => Equal(p.Name, plan.Pet)).ToList();
        if (plan.Pet.Length > 0 && selected.Count != 1)
            return new(selected.Count == 0 ? "Bu isimde erişebileceğiniz aktif bir hayvan bulunamadı." :
                "Bu isimde birden fazla hayvanınız var. Lütfen Hayvanlarım sayfasını kullanın.");
        var pet = selected.FirstOrDefault() ?? (mine.Count == 1 ? mine[0] : null);
        if (pet == null && plan.Tool is not ("slots" or "request"))
            return new(mine.Count == 0 ? "Önce bir evcil hayvan ekleyin." :
                "Hangi hayvanınız için? " + string.Join(", ", mine.Select(p => p.Name)));

        if (plan.Tool is "vaccines" or "history")
        {
            var schedule = await vaccines.GetScheduleAsync(user, pet!.Id);
            if (schedule == null) return new("Kayıt bulunamadı.");
            if (plan.Tool == "history")
            {
                var exams = await db.ExaminationRecords.Where(e => e.PetId == pet.Id && e.Pet.OwnerId == user.OwnerId)
                    .OrderByDescending(e => e.ExaminationDate).Take(25)
                    .Select(e => new { e.ExaminationDate, e.Diagnosis, e.Treatment }).ToListAsync(ct);
                foreach (var e in exams) cards.Add(new($"Muayene · {e.ExaminationDate:dd.MM.yyyy}", $"{e.Diagnosis}\n{e.Treatment}"));
            }
            foreach (var d in schedule.Overdue) cards.Add(new("Gecikmiş · " + d.VaccineName, $"{d.DueDate:dd.MM.yyyy}"));
            foreach (var d in schedule.Upcoming) cards.Add(new("Sonraki doz · " + d.VaccineName, $"{d.DueDate:dd.MM.yyyy}"));
            foreach (var d in schedule.History) cards.Add(new("Uygulandı · " + d.VaccineName, $"{d.AdministeredDate:dd.MM.yyyy}"));
            if (cards.Count == 0) return new($"{pet.Name} · Kayıt bulunamadı.");
            var next = schedule.Upcoming.OrderBy(d => d.DueDate).FirstOrDefault();
            var summary = next == null ? "Planlanmış yeni doz yok." :
                $"Sıradaki aşı {next.VaccineName}, {next.DueDate:dd.MM.yyyy}.";
            if (schedule.Overdue.Count > 0) summary += $" Gecikmiş doz sayısı: {schedule.Overdue.Count}.";
            return new($"{pet.Name} · {summary}", cards);
        }

        if (plan.Tool is not ("slots" or "request")) return new("Desteklenmeyen istek.");
        var service = catalog.FirstOrDefault(s => Equal(s.Name, plan.Service));
        if (service == null)
            return new(catalog.Count == 0 ? "No active services are available." : "Select a real clinic service:",
                catalog.Select(s => new Card(s.Name, $"{s.DurationMinutes} min · {s.Price:N2}")).ToList());
        if (!TryClinicDate(plan.Date, DateOnly.FromDateTime(DateTime.Today), out var date))
            return new("Hangi gün için uygun saatleri kontrol edeyim?");
        if (date < DateOnly.FromDateTime(DateTime.Today) ||
            date > DateOnly.FromDateTime(DateTime.Today).AddDays(AppointmentService.MaxDaysAhead))
            return new($"Bugünden itibaren {AppointmentService.MaxDaysAhead} gün içinde bir tarih seçin.");

        var vets = await appointments.GetAvailableVeterinariansAsync(service.Id, date, pet?.Id);
        if (plan.Vet.Length > 0)
            vets = vets.Where(v => CultureInfo.GetCultureInfo("tr-TR").CompareInfo.IndexOf(v.Name, plan.Vet,
                CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0).ToList();
        var timed = TimeOnly.TryParseExact(plan.Time, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var preferred);
        var found = false;
        foreach (var vet in vets)
        {
            var slots = vet.Slots.OrderBy(s => timed ? Math.Abs((s.Start.TimeOfDay - preferred.ToTimeSpan()).TotalMinutes) : 0);
            foreach (var slot in slots)
            {
                found |= timed && TimeOnly.FromDateTime(slot.Start) == preferred;
                Guid? id = null;
                if (pet != null)
                {
                    id = Guid.NewGuid();
                    state.Choices[id.Value] = new(pet.Id, pet.Name, service.Id, service.Name, vet.VeterinarianId,
                        vet.Name, slot.Start, service.DurationMinutes, service.Price);
                }
                cards.Add(new(vet.Name, $"{slot.Start:HH:mm} – {slot.End:HH:mm}", id));
            }
        }
        state.Expires = DateTime.UtcNow.AddMinutes(5);
        if (cards.Count == 0) return new("Uygun saat bulunamadı. Başka bir gün veya hekim seçin.");
        return new($"{service.Name} · {date:dd.MM.yyyy} · {service.DurationMinutes} dk · {service.Price:N2} ₺\n" +
            (timed && !found ? "İstediğiniz saat dolu. Alternatifler aşağıda.\n" : "") +
            (pet == null ? "Talep için hayvanınızın adını yazın." : $"{pet.Name} için bir saat seçin."), cards);
    }

    public static bool TryClinicDate(string value, DateOnly today, out DateOnly date)
    {
        date = today;
        if (Equal(value, "bugün") || Equal(value, "today") || value == "اليوم") return true;
        if (Equal(value, "yarın") || Equal(value, "tomorrow") || value is "غدا" or "غدًا")
        {
            date = today.AddDays(1);
            return true;
        }
        var days = new Dictionary<string, DayOfWeek>(StringComparer.OrdinalIgnoreCase)
        {
            ["pazartesi"] = DayOfWeek.Monday, ["monday"] = DayOfWeek.Monday, ["الاثنين"] = DayOfWeek.Monday, ["الإثنين"] = DayOfWeek.Monday,
            ["salı"] = DayOfWeek.Tuesday, ["tuesday"] = DayOfWeek.Tuesday, ["الثلاثاء"] = DayOfWeek.Tuesday,
            ["çarşamba"] = DayOfWeek.Wednesday, ["wednesday"] = DayOfWeek.Wednesday, ["الأربعاء"] = DayOfWeek.Wednesday,
            ["perşembe"] = DayOfWeek.Thursday, ["thursday"] = DayOfWeek.Thursday, ["الخميس"] = DayOfWeek.Thursday,
            ["cuma"] = DayOfWeek.Friday, ["friday"] = DayOfWeek.Friday, ["الجمعة"] = DayOfWeek.Friday,
            ["cumartesi"] = DayOfWeek.Saturday, ["saturday"] = DayOfWeek.Saturday, ["السبت"] = DayOfWeek.Saturday,
            ["pazar"] = DayOfWeek.Sunday, ["sunday"] = DayOfWeek.Sunday, ["الأحد"] = DayOfWeek.Sunday
        };
        var dayText = value.Trim();
        foreach (var prefix in new[] { "يوم ", "on ", "gelecek ", "next " })
            if (dayText.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) dayText = dayText[prefix.Length..];
        var dayMatch = days.FirstOrDefault(pair => Equal(pair.Key, dayText));
        if (dayMatch.Key != null)
        {
            date = today.AddDays(((int)dayMatch.Value - (int)today.DayOfWeek + 7) % 7);
            return true;
        }
        foreach (var culture in new[] { CultureInfo.GetCultureInfo("tr-TR"), CultureInfo.InvariantCulture })
        {
            if (DateOnly.TryParseExact(value, ["yyyy-MM-dd", "d.M.yyyy", "d MMMM yyyy", "MMMM d yyyy"],
                culture, DateTimeStyles.AllowWhiteSpaces, out date)) return true;
            if (DateOnly.TryParseExact($"{value} {today.Year}", ["d MMMM yyyy", "MMMM d yyyy", "d.M yyyy"],
                culture, DateTimeStyles.AllowWhiteSpaces, out date))
            {
                if (date < today) date = date.AddYears(1);
                return true;
            }
        }
        return false;
    }
}

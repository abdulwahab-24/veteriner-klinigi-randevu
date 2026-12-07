# GeliÅŸtirme Ä°lerlemesi

Hedef: 20 farklÄ± gerÃ§ek takvim gÃ¼nÃ¼nde en az 20 anlamlÄ± commit. Tarihler gerÃ§ek commit tarihleridir; kesin hash ve tarihler iÃ§in `git log` esas alÄ±nÄ±r. Bir commit kendi hash deÄŸerini iÃ§eremeyeceÄŸi iÃ§in hash bir sonraki gÃ¼ncellemede eklenir.

| GÃ¼n | Ã‡alÄ±ÅŸma Tarihi | Commit Tarihi | Commit | YapÄ±lan Ä°ÅŸ |
|-----|----------------|---------------|--------|------------|
| 1 | 2026-11-20 | 2026-11-20 | `44ce401` | README.md ve .gitignore eklendi |
| 2 | 2026-11-20 | 2026-11-21 | `024eace` | MVC solution yapÄ±sÄ± ve EF Core veritabanÄ± temeli |
| 3 | 2026-12-03 | 2026-12-03 | (bu commit) | Yerel araÃ§ yapÄ±landÄ±rma dosyalarÄ± Git takibinden Ã§Ä±karÄ±ldÄ± |

## GÃ¼n 2 AyrÄ±ntÄ±larÄ±

**MVC kurulumu**
- ASP.NET Core MVC (.NET 10) projesi `src/VetClinic.Web`, xUnit test projesi `tests/VetClinic.Tests`
- `VetClinic.slnx`, `global.json` (SDK 10.0.300)

**VeritabanÄ± temeli (EF Core Code First, SQL Server LocalDB)**
- Paketler: EF Core SqlServer, Identity EF Core, EF Core Design â€” 10.0.15
- VarlÄ±klar: ApplicationUser, Owner, Pet, Veterinarian, Specialty, VeterinarianSpecialty, ClinicService, VeterinarianClinicService, ClinicWorkingHour, VeterinarianAvailability, VeterinarianTimeOff, Appointment, ExaminationRecord, Vaccination, McpAccessToken
- `VetClinicDbContext` (Identity entegre), Fluent API: anahtarlar, iliÅŸkiler, benzersiz/filtreli indeksler, check constraint'ler, decimal hassasiyeti, RowVersion, silme kurallarÄ±
- Roller: Admin, Veterinarian, Member
- Randevu anlarÄ± UTC, haftalÄ±k Ã§alÄ±ÅŸma saatleri yerel saat (Europe/Istanbul)

**DoÄŸrulama**
- `dotnet build`: baÅŸarÄ±lÄ± (0 uyarÄ±, 0 hata)
- `dotnet test`: 30/30 test baÅŸarÄ±lÄ± (model yapÄ±landÄ±rmasÄ± ve saat dilimi testleri)
- HTTPS: `https://localhost:7132/` â†’ 200 (gÃ¼venilir geliÅŸtirme sertifikasÄ± ile)

**HenÃ¼z yapÄ±lmadÄ±:** migration'lar, Admin hesabÄ± oluÅŸturma, randevu servisleri, controller'lar, REST API, MCP.

## Durum

ðŸš§ GeliÅŸtirme devam etmektedir.


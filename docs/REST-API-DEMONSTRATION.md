# REST API ve LINQ Gösterimi

Bu belge ve `/Admin/RestApiDemo` sayfası, VetClinic'in gerçek REST API isteklerini gösterir. API denetleyicileri EF Core sorgularını SQL Server üzerinde çalıştırır ve JSON DTO döndürür; Entity Framework varlıkları API yanıtı olarak dışarı verilmez.

## Mimari ve kimlik doğrulama

Akış: tarayıcıdaki demo → aynı kaynağa HTTP GET → API controller → ortak uygulama servisi veya `VetClinicDbContext` → SQL Server/EF Core LINQ → DTO → JSON.

REST API, ASP.NET Core oturum çerezini kabul etmez. `/AccessTokens` sayfasında kullanıcıya ait bir kişisel erişim anahtarı oluşturun ve isteklerde `Authorization: Bearer <anahtar>` başlığını kullanın. Demo sayfası yalnızca Admin rolüne açıktır. Sayfa, anahtarı JavaScript kalıcı depolamasına yazmadan isteklerde kullanır. Anahtarın yetkileri, anahtarı oluşturan kullanıcının rollerinden gelir. Ciro raporu ayrıca Admin rolü gerektirir.

## 1. Tüm veteriner hekimleri listeleme

- **İstek:** `GET /api/veterinarians`
- **Controller:** `CatalogApiController.GetVeterinarians`
- **Servis/DTO:** Controller içindeki `ProjectVeterinarians`; `VeterinarianDto` ve içindeki `ServiceDto`, `WorkingHourDto`.
- **Tablolar:** Veterinarians, VeterinarianSpecialties, Specialties, VeterinarianServices, Services, VeterinarianAvailabilities.
- **Filtre:** Yalnızca aktif hekimler; isteğe bağlı `specialty` ve `serviceId` filtreleri. Ada göre sıralama.
- **LINQ:**

```csharp
var query = db.Veterinarians.AsNoTracking().Where(v => v.IsActive);
if (!string.IsNullOrWhiteSpace(specialty))
    query = query.Where(v => v.Specialties.Any(s => s.Specialty.Name.Contains(specialty)));
if (serviceId != null)
    query = query.Where(v => v.Services.Any(s => s.ServiceId == serviceId && s.IsActive));
return await ProjectVeterinarians(query.OrderBy(v => v.FirstName).ThenBy(v => v.LastName));
```

`ProjectVeterinarians` EF `Select` projeksiyonu ve `ToListAsync` kullanır. Yanıt hekim kimliği, ad, telefon, uzmanlık, aktif hizmet/fiyat/süre, haftalık saat ve `isActive` alanını içerir. Başarılı yanıt: `200 OK`.

## 2. Tarih ve hizmet için uygun hekimler

- **İstek:** `GET /api/availability?serviceId=1&date=yyyy-MM-dd[&petId=3]`
- **Controller:** `CatalogApiController.GetAvailability`
- **Ortak servis:** `AppointmentService.GetAvailableVeterinariansAsync` ve `GetAvailableSlotsAsync`.
- **DTO:** `AvailableVeterinarianDto` (`VeterinarianId`, `Name`, `Specialties`, `Slots`) ve `TimeSlotDto`.
- **Tablolar:** Services, Veterinarians, VeterinarianServices, ClinicWorkingHours, VeterinarianAvailabilities, VeterinarianTimeOffs, Appointments.
- **LINQ:**

```csharp
var vets = await db.Veterinarians.AsNoTracking()
    .Where(v => v.IsActive && v.Services.Any(s => s.ServiceId == serviceId && s.IsActive))
    .OrderBy(v => v.FirstName).ThenBy(v => v.LastName)
    .Select(v => new
    {
        v.Id,
        Name = v.FirstName + " " + v.LastName,
        Specialties = v.Specialties.Select(s => s.Specialty.Name).ToList()
    })
    .ToListAsync();
```

Sonra ortak servis, her hekimin slotlarını hesaplar ve boş slotu olmayanları sonuçtan çıkarır. Slot sorguları seçilen günün klinik ve hekim çalışma pencerelerini, hekim izinlerini, Pending/Approved randevu çakışmalarını, isteğe bağlı pet randevularını ve hizmet süresini uygular. Geçersiz hizmet/tarih `400`; pet kapsam dışıysa `404`; başarılı sonuç `200`.

## 3. Pet aşı geçmişi ve doz takvimi

- **İstek:** `GET /api/pets/{petId}/vaccinations`
- **Controller/servis:** `PetsApiController.GetVaccinations` → `VaccinationService.GetScheduleAsync`.
- **DTO:** `VaccinationScheduleDto`: pet özeti, `History`, `Upcoming`, `Overdue`.
- **Tablolar:** Pets, Owners, Vaccinations, Veterinarians.
- **Yetki:** `PetService.VisiblePets` üzerinden üye yalnızca kendi petini, veteriner yetkili klinik petini, Admin yönetim kapsamındaki petleri görür. Kapsam dışı/olmayan ID aynı `404` yanıtını alır.
- **LINQ:**

```csharp
var pet = await petService.VisiblePets(user).AsNoTracking()
    .Where(p => p.Id == petId)
    .Select(p => new { p.Id, p.Name, p.Species, OwnerName = p.Owner.FirstName + " " + p.Owner.LastName })
    .FirstOrDefaultAsync();

var history = await db.Vaccinations.AsNoTracking()
    .Where(v => v.PetId == petId)
    .OrderByDescending(v => v.AdministeredDate)
    .Select(v => new VaccinationDto
    {
        Id = v.Id, VaccineName = v.VaccineName, AdministeredDate = v.AdministeredDate,
        NextDueDate = v.NextDueDate,
        VeterinarianName = v.Veterinarian.FirstName + " " + v.Veterinarian.LastName,
        BatchNumber = v.BatchNumber, Notes = v.Notes
    })
    .ToListAsync();
```

Son doz baz alınarak yaklaşan ve gecikmiş dozlar servis tarafından tarih ve kalan gün ile oluşturulur. Başarılı yanıt `200`; yetki kapsamı dışındaki pet `404`.

## 4. Hizmet türüne göre randevu ve ciro

- **İstek:** `GET /api/reports/revenue-by-service?from=yyyy-MM-dd&to=yyyy-MM-dd`
- **Controller/DTO:** `ReportsApiController.RevenueByService` → `RevenueReportDto` ve `RevenueByServiceDto`.
- **Tablo:** Appointments. Hizmet adı/fiyat için randevu anında saklanan `ServiceNameSnapshot` ve `ServicePriceSnapshot` kullanılır.
- **Yetki:** API token ile kimlik doğrulama ve Admin rolü. Üye/veteriner `403`; token yok/geçersiz `401`.
- **Tarih:** Başlangıç ve bitiş günleri dahil. `from > to` ise `400`.
- **LINQ:** Controller sorgusu `AsNoTracking`, tarih `Where`, snapshot adına `GroupBy`, toplam/tamamlanan/iptal sayıları için `Count`, tamamlanmış kayıt tutarları için `Sum` ve `Average` kullanır; `ToListAsync` SQL sorgusunu çalıştırır.

```csharp
var groups = await db.Appointments.AsNoTracking()
    .Where(a => a.StartDateTime >= rangeStart && a.StartDateTime <= rangeEnd)
    .GroupBy(a => a.ServiceNameSnapshot)
    .Select(g => new
    {
        ServiceName = g.Key,
        TotalAppointments = g.Count(),
        CompletedAppointments = g.Count(a => a.Status == AppointmentStatus.Completed),
        CancelledAppointments = g.Count(a => a.Status == AppointmentStatus.Cancelled),
        Total = g.Where(a => a.Status == AppointmentStatus.Completed)
            .Select(a => (decimal?)a.ServicePriceSnapshot).Sum() ?? 0m,
        Average = g.Where(a => a.Status == AppointmentStatus.Completed)
            .Select(a => (decimal?)a.ServicePriceSnapshot).Average() ?? 0m
    })
    .OrderByDescending(g => g.Total)
    .ToListAsync();
```

**Ciro tanımı:** Projede ayrı bir ödeme/tahsilat modeli yok. Bu nedenle rapor yalnızca tamamlanmış randevuların saklanan hizmet fiyatı toplamını gösterir; tahsil edilmiş ödeme olduğunu iddia etmez. Bekleyen/iptal/diğer durumlar ciroya eklenmez. Yanıt `200 OK`.

## Demo sayfasında uygulama

1. Admin hesabıyla giriş yapın ve **API / MCP Erişimi** sayfasında Admin kişisel erişim anahtarı oluşturun.
2. **REST API ve LINQ** menüsüne gidin (`/Admin/RestApiDemo`) ve anahtarı forma yapıştırıp bağlanın.
3. Sayfa gerçek API istekleriyle hekim, hizmet ve anahtara görünür pet listelerini doldurur. Her kartın butonu karşılık gelen endpoint'e gerçek GET gönderir.
4. HTTP durum kodu, kayıt sayısı/boş durum ve JSON yanıtı kartta görünür. Detay bölümünde endpoint, DTO, tablolar ve uygulama sorgusuyla eşleşen LINQ gösterilir.
5. Availability için tarih/hizmet; aşı için yetkili pet; rapor için tarih aralığı seçin. Hiç aşı kaydı varsa endpoint boş diziler döndürür; demo kayıt üretmez.

## HTTP yanıtları

- `200 OK`: başarılı sorgu (boş JSON koleksiyonu da geçerli boş sonuçtur).
- `400 Bad Request`: geçersiz/eksik parametre, geçersiz hizmet veya ters tarih aralığı.
- `401 Unauthorized`: token eksik, geçersiz, iptal edilmiş veya süresi dolmuş.
- `403 Forbidden`: kimliği doğrulanmış ama rapor için Admin olmayan rol.
- `404 Not Found`: pet yok veya istekte bulunan kullanıcı bu peti göremez.
- `500 Internal Server Error`: beklenmeyen sunucu hatası; demo ham yanıtı güvenli biçimde metin olarak gösterir.

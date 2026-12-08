# Veteriner Kliniği Randevu ve Hasta Takip Sistemi

| Alan | Bilgi |
|------|-------|
| Öğrenci Numarası | `[ÖĞRENCİ NUMARASI]` |
| Ad Soyad | `[AD SOYAD]` |
| Ders Grubu | `[DERS GRUBU]` |
| Ders | Web Programlama |
| GitHub | https://github.com/abdulwahab-24/veteriner-klinigi-randevu |

## 1. Proje Tanıtımı

Bu proje, bir veteriner kliniğinin hayvan sahiplerini, evcil hayvanları, veteriner hekimleri, randevuları, muayene ve aşı kayıtlarını yönettiği bir ASP.NET Core MVC web uygulamasıdır. Uygulamada üç rol vardır:

| Rol | Yapabildikleri |
|-----|----------------|
| **Admin** (Yönetici) | Hayvan sahipleri, evcil hayvanlar, hekimler, hizmetler, uzmanlık alanları ve klinik çalışma saatlerini yönetir; hekim hesaplarını oluşturur; tüm randevuları ve gelir raporunu görür. |
| **Veterinarian** (Hekim) | Kendisine gelen randevu taleplerini onaylar veya reddeder, muayene kaydı (şikayet, tanı, tedavi, reçete) ve aşı kaydı yazar, yalnızca kendi hastalarını görür. |
| **Member** (Hayvan sahibi) | Kayıt olur, evcil hayvanlarını ekler, uygun saatleri görüp randevu talebi oluşturur, randevu durumunu, aşı takvimini ve muayene geçmişini takip eder. |

### Öne çıkan özellikler

- **Randevu sistemi:** Evcil hayvan → hizmet → tarih seçilir; sistem hizmet süresine göre 15 dakikalık aralıklarla **uygun saatleri** hesaplar. Bir saat ancak şu koşulların hepsi sağlanıyorsa uygundur: kliniğin çalışma saatleri içinde, hekimin haftalık çalışma saatleri içinde, hekim izinli değil, hekimin ve aynı hayvanın o aralıkta bekleyen/onaylı başka randevusu yok, saat geçmişte değil.
- **Onay akışı:** Randevu `Bekliyor` durumunda oluşur; hekim `Onaylandı` veya gerekçeyle `Reddedildi` yapar; hayvan sahibi durumu ve reddetme nedenini görür. Ziyaretten sonra hekim `Tamamlandı` / `Gelmedi` işaretler veya muayene kaydı yazar.
- **Eşzamanlılık güvenliği:** İki kullanıcı aynı anda **çakışan** (yalnızca aynı başlangıç saatli değil, kısmen örtüşen) randevu almaya çalışırsa yalnızca biri kaydedilir. Kayıt işlemi bir transaction içinde SQL Server `sp_getapplock` ile hekim ve hayvan için kilit alır, kontrolü kilit altında tekrarlar, sonra kaydeder. Durum değişikliklerinde `RowVersion` ile iyimser eşzamanlılık kontrolü yapılır.
- **Aşı takvimi:** Her aşının son dozuna göre yaklaşan ve geciken dozlar hesaplanır.
- **Yönetim paneli:** Gerçek verilerden istatistikler (sahip, hayvan, hekim, randevu sayıları, onay bekleyenler, tamamlanan ciro).
- **REST API** ve **MCP sunucusu:** Aynı iş kuralları web sayfaları, API ve MCP araçları tarafından ortak servisler üzerinden kullanılır.
- **Yerel saat:** Tüm tarih ve saatler Türkiye yerel saatiyle tutulur ve gösterilir.

### Kullanılan teknolojiler

ASP.NET Core MVC (.NET 10), C#, Entity Framework Core 10 (Code First, migration), SQL Server LocalDB, ASP.NET Core Identity (rol tabanlı yetkilendirme), Razor, Bootstrap 5, Bootstrap Icons, jQuery Validation, ModelContextProtocol.AspNetCore, xUnit.

### Güvenlik önlemleri

- Tüm formlarda anti-forgery token (`[ValidateAntiForgeryToken]`), Post-Redirect-Get deseni.
- ViewModel kullanımı ile aşırı veri gönderiminin (over-posting) engellenmesi; tüm kurallar sunucuda tekrar doğrulanır.
- **IDOR koruması:** Bir kullanıcının göremeyeceği kayıt istendiğinde 404 döner (ör. bir üye başka bir üyenin hayvanının numarasını adres çubuğuna yazsa bile). Erişim kuralı tek bir yerde (`PetService.VisiblePets`, `AppointmentService.VisibleAppointments`) tanımlıdır.
- Şifre politikası, 5 hatalı denemede 15 dakika hesap kilidi, açık yönlendirme (open redirect) koruması.
- API ve MCP yalnızca kişisel erişim anahtarı ile çalışır (çerez kabul edilmez, CSRF'ye kapalı). Anahtarın kendisi saklanmaz, yalnızca SHA-256 özeti saklanır; anahtar iptal edilebilir ve süresi dolar.
- Parolalar ve bağlantı bilgileri depoda yoktur (Admin hesabı `user-secrets` ile verilir).

## 2. Veritabanı Modeli (ER Diyagramı)

```mermaid
erDiagram
    AspNetUsers ||--o| Owners : "üye profili"
    AspNetUsers ||--o| Veterinarians : "hekim profili"
    AspNetUsers ||--o{ McpAccessTokens : "erişim anahtarları"
    Owners ||--o{ Pets : "sahibi"
    Pets ||--o{ Appointments : "kayıt"
    Pets ||--o{ ExaminationRecords : "kayıt"
    Pets ||--o{ Vaccinations : "kayıt"
    Veterinarians ||--o{ Appointments : "kayıt"
    Veterinarians ||--o{ VeterinarianSpecialties : "kayıt"
    Specialties ||--o{ VeterinarianSpecialties : "kayıt"
    Veterinarians ||--o{ VeterinarianServices : "verdiği hizmetler"
    Services ||--o{ VeterinarianServices : "kayıt"
    Services ||--o{ Appointments : "kayıt"
    Veterinarians ||--o{ VeterinarianAvailabilities : "haftalık çalışma"
    Veterinarians ||--o{ VeterinarianTimeOffs : "izinler"
    Veterinarians ||--o{ ExaminationRecords : "kayıt"
    Veterinarians ||--o{ Vaccinations : "kayıt"
    Appointments ||--o| ExaminationRecords : "muayene notu"
    ExaminationRecords ||--o{ Vaccinations : "kayıt"

    AspNetUsers {
        string Id PK
        string Email
        string FullName
    }
    Owners {
        int Id PK
        string UserId FK "boş olabilir"
        string FirstName
        string LastName
        string Phone
    }
    Pets {
        int Id PK
        int OwnerId FK
        string Name
        string Species
        string Breed
        string Sex
        date BirthDate
        decimal WeightKg
        string MicrochipNo "benzersiz"
    }
    Veterinarians {
        int Id PK
        string UserId FK
        string LicenseNo "benzersiz"
        bool IsActive
    }
    Services {
        int Id PK
        string Name "benzersiz"
        decimal Price
        int DurationMinutes
        bool IsActive
    }
    Appointments {
        int Id PK
        int PetId FK
        int VeterinarianId FK
        int ServiceId FK
        datetime StartDateTime
        datetime EndDateTime
        string Status
        string ServiceNameSnapshot
        decimal ServicePriceSnapshot
        rowversion RowVersion
    }
    ExaminationRecords {
        int Id PK
        int AppointmentId FK "benzersiz"
        string Complaint
        string Diagnosis
        string Treatment
        string Prescription
    }
    Vaccinations {
        int Id PK
        int PetId FK
        int VeterinarianId FK
        string VaccineName
        datetime AdministeredDate
        date NextDueDate
    }
    VeterinarianAvailabilities {
        int Id PK
        int VeterinarianId FK
        int DayOfWeek
        time StartTime
        time EndTime
    }
    VeterinarianTimeOffs {
        int Id PK
        int VeterinarianId FK
        datetime StartDateTime
        datetime EndDateTime
    }
    ClinicWorkingHours {
        int Id PK
        int DayOfWeek "benzersiz"
        time OpenTime
        time CloseTime
        bool IsClosed
    }
    McpAccessTokens {
        int Id PK
        string UserId FK
        binary TokenHash "SHA-256, benzersiz"
        datetime ExpiresAt
        datetime RevokedAt
    }
```

Model notları:

- Randevuda hizmetin adı, süresi ve fiyatı **kayıt anında kopyalanır** (`...Snapshot`); hizmetin fiyatı sonradan değişse de geçmiş randevular ve gelir raporu değişmez.
- `CHECK` kısıtları: randevu başlangıcı bitişten önce, süre hizmet süresine eşit, fiyat negatif olamaz.
- Bekleyen/onaylı randevularda aynı hekim için aynı başlangıç saati filtreli benzersiz indeksle de engellenir (ek güvence); kısmi çakışmalar uygulama kilidiyle engellenir.
- Geçmişi olan kayıtlar (randevusu olan hayvan, hekim veya hizmet) silinemez; bunun yerine **pasif** yapılır.

## 3. Ekran Görüntüleri

| Ekran | Görüntü |
|-------|---------|
| Ana sayfa | ![Ana sayfa](docs/screenshots/ana-sayfa.png) |
| Yönetim paneli | ![Yönetim paneli](docs/screenshots/yonetim-paneli.png) |
| Randevu alma (uygun saatler) | ![Randevu alma](docs/screenshots/randevu-al.png) |
| Randevu detayı ve onay | ![Randevu detayı](docs/screenshots/randevu-detay.png) |
| Hekim çalışma saatleri ve izinler | ![Hekim detayı](docs/screenshots/hekim-detay.png) |
| Evcil hayvan, aşı takvimi ve muayene geçmişi | ![Evcil hayvan](docs/screenshots/evcil-hayvan.png) |
| Mobil görünüm | ![Mobil](docs/screenshots/mobil.png) |

## 4. REST API

Tüm uçlar `Authorization: Bearer <anahtar>` başlığı ister. Anahtar, uygulamada **API / MCP Erişimi** sayfasından oluşturulur ve kullanıcının kendi yetkileriyle çalışır. Hatalar RFC 7807 *problem details* biçiminde Türkçe açıklamayla döner.

| Metot | Uç | Açıklama | Durum kodları |
|-------|----|----------|---------------|
| GET | `/api/services` | Aktif hizmetler (fiyat, süre) | 200, 401 |
| GET | `/api/veterinarians?specialty=&serviceId=` | Hekimler; uzmanlık ve hizmete göre filtre | 200, 401 |
| GET | `/api/veterinarians/{id}` | Tek hekim | 200, 404 |
| GET | `/api/availability?serviceId=&date=&petId=` | Belirli gün ve hizmet için **uygun hekimler ve boş saatleri** | 200, 400, 404 |
| GET | `/api/pets?species=` | Kullanıcının görebildiği hayvanlar | 200 |
| GET | `/api/pets/{id}` | Tek hayvan | 200, 404 |
| GET | `/api/pets/{id}/vaccinations` | **Hayvanın aşı geçmişi, yaklaşan ve geciken dozlar** | 200, 404 |
| GET | `/api/appointments?status=&from=&to=` | Randevular | 200, 400 |
| GET | `/api/appointments/{id}` | Tek randevu | 200, 404 |
| POST | `/api/appointments` | Randevu talebi oluşturur | 201, 400, 403, 404 |
| POST | `/api/appointments/{id}/status` | Onayla / reddet / iptal / tamamla | 200, 400, 404 |
| GET | `/api/reports/revenue-by-service?from=&to=` | **Hizmet türüne göre gelir** (yalnızca Admin, LINQ `GroupBy`) | 200, 400, 403 |

Örnek istek: randevu oluşturma

```http
POST /api/appointments
Authorization: Bearer vc_...
Content-Type: application/json

{ "petId": 1, "serviceId": 1, "veterinarianId": 1, "start": "2026-12-14T09:30", "notes": "Yıllık kontrol" }
```

Örnek cevap: `201 Created`, `Location: /api/appointments/1`

```json
{
  "id": 1, "petId": 1, "petName": "Pamuk", "veterinarianId": 1, "veterinarianName": "Ali Demir",
  "serviceName": "Genel Muayene", "price": 750.00,
  "start": "2026-12-14T09:30:00", "end": "2026-12-14T10:00:00",
  "status": "Pending", "statusText": "Bekliyor", "statusReason": null
}
```

Aynı hekime kısmen çakışan bir saat istenirse: `400 Bad Request`

```json
{ "title": "İstek işlenemedi", "status": 400, "detail": "Bu saat aralığında hekimin başka bir randevusu var." }
```

Örnek istek: gelir raporu (Admin)

```http
GET /api/reports/revenue-by-service?from=2026-11-01&to=2026-11-30
```

```json
{
  "from": "2026-11-01", "to": "2026-11-30", "totalRevenue": 4050.00,
  "services": [
    { "serviceName": "Diş Temizliği", "completedAppointments": 1, "totalRevenue": 2500.00, "averagePrice": 2500.00 },
    { "serviceName": "Genel Muayene", "completedAppointments": 2, "totalRevenue": 1550.00, "averagePrice": 775.00 }
  ]
}
```

## 5. MCP Sunucusu

Uygulama `/mcp` adresinde bir **Model Context Protocol** sunucusu sunar (Streamable HTTP, stateless). Bir yapay zekâ asistanı veya herhangi bir MCP istemcisi, kullanıcının erişim anahtarıyla bağlanarak kullanıcının yetkileri dahilinde işlem yapabilir.

| Araç | Tür | Açıklama |
|------|-----|----------|
| `uygun_saatler` | Okuma | Hizmet adı ve tarih için uygun hekimleri ve boş saatleri listeler. |
| `asi_takvimi` | Okuma | Hayvan adına göre aşı geçmişi, yaklaşan ve geciken dozlar. |
| `randevularim` | Okuma | Kullanıcının yaklaşan randevuları ve durumları. |
| `randevu_olustur` | **Yazma** | Hayvan, hizmet, hekim ve saat ile `Bekliyor` durumunda randevu talebi oluşturur. |

Araçlar web sayfalarıyla aynı servisleri kullanır; bu yüzden çakışma kontrolü, IDOR koruması ve rol kuralları MCP için de geçerlidir. Hatalı istekler (ör. dolu saat, bulunamayan hayvan) Türkçe açıklamalı MCP hata sonucu olarak döner.

Bağlanma (MCP Inspector ile):

```bash
npx @modelcontextprotocol/inspector
# Transport: Streamable HTTP, URL: https://localhost:7132/mcp
# Header: Authorization: Bearer vc_...
```

![MCP istemcisinden araç çağrısı](docs/screenshots/mcp-istemci.png)

## 6. Kurulum ve Çalıştırma

Gereksinimler: .NET 10 SDK, SQL Server LocalDB.

```bash
git clone https://github.com/abdulwahab-24/veteriner-klinigi-randevu.git
cd veteriner-klinigi-randevu

# Admin hesabı (depoya yazılmaz, yalnızca yerel makinede saklanır)
dotnet user-secrets set "AdminAccount:Email" "ogrencinumarasi@sakarya.edu.tr" --project src/VetClinic.Web
dotnet user-secrets set "AdminAccount:Password" "<ADMIN_SIFRESI>" --project src/VetClinic.Web

# Veritabanını oluştur
dotnet tool install --global dotnet-ef --version 10.0.15
dotnet ef database update --project src/VetClinic.Web

# Çalıştır
dotnet run --project src/VetClinic.Web --launch-profile https
```

Uygulama ilk açılışta rolleri, Admin hesabını, örnek uzmanlık alanlarını, hizmetleri ve klinik çalışma saatlerini oluşturur (tekrar çalıştırıldığında kopya oluşturmaz). Admin olarak giriş yaptıktan sonra **Veteriner Hekimler** sayfasından hekim ekleyip çalışma saatlerini tanımlayın; hayvan sahipleri **Kayıt Ol** sayfasından üye olabilir.

Testler (geçici LocalDB veritabanları kullanır, asıl veritabanına dokunmaz):

```bash
dotnet test
```

## 7. Proje Yapısı

```
src/VetClinic.Web
├── Controllers/        MVC sayfaları (Owners, Pets, Veterinarians, Appointments, ...)
│   └── Api/            REST API uçları
├── Services/           İş kuralları: randevu/uygun saat, aşı takvimi, erişim kuralları, panel, erişim anahtarları
├── Mcp/                MCP araçları
├── Data/               DbContext, Fluent API yapılandırmaları, migration'lar, başlangıç verisi
├── Models/             Entity, ViewModel ve DTO sınıfları
├── Infrastructure/     Türkçe biçimlendirme, Identity Türkçe hata mesajları, API anahtarı doğrulama
└── Views/              Razor görünümleri (Bootstrap 5)
tests/VetClinic.Tests   xUnit: randevu kuralları ve eşzamanlılık, erişim kuralları, aşı takvimi, güvenlik
```

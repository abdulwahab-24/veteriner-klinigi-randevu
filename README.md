# Veteriner Kliniği Randevu ve Hasta Takip Sistemi

| Öğrenci Numarası | Ad Soyad | GitHub |
|------------------|----------|--------|
| `[1. ÖĞRENCİ NUMARASI]` | `[1. AD SOYAD]` | [abdulwahab-24](https://github.com/abdulwahab-24) |
| `[2. ÖĞRENCİ NUMARASI]` | `[2. AD SOYAD]` | [yaslam222](https://github.com/yaslam222) |

| Alan | Bilgi |
|------|-------|
| Ders Grubu | `[DERS GRUBU]` |
| Ders | Web Programlama |
| GitHub Deposu | https://github.com/abdulwahab-24/veteriner-klinigi-randevu |

> Köşeli parantez içindeki öğrenci bilgileri grup üyeleri tarafından doldurulacaktır.

## 1. Proje Tanıtımı

Bu proje, bir veteriner kliniğinin hayvan sahiplerini, evcil hayvanları, veteriner hekimleri, randevuları, muayene ve aşı kayıtlarını yönettiği bir ASP.NET Core MVC web uygulamasıdır. Uygulamada üç rol vardır:

| Rol | Yapabildikleri |
|-----|----------------|
| **Admin** (Yönetici) | Hayvan sahipleri, evcil hayvanlar, hekimler, hizmetler, uzmanlık alanları ve klinik çalışma saatlerini yönetir; hekim hesaplarını oluşturur; tüm randevuları ve gelir raporunu görür. |
| **Veterinarian** (Hekim) | Kendi çalışma saatlerini ve izinlerini yönetir, kendisine gelen randevu taleplerini onaylar veya reddeder, muayene ve aşı kaydı yazar, yalnızca kendi hastalarını görür. |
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

Görüntüler çalışan uygulamadan, yalnızca örnek (demo) verilerle alınmıştır; gerçek kişisel bilgi, şifre veya erişim anahtarı içermez.

### Herkese açık sayfalar

| Ekran | Görüntü |
|-------|---------|
| Ana sayfa | ![Ana sayfa](docs/screenshots/ana-sayfa.png) |
| Giriş | ![Giriş](docs/screenshots/giris.png) |
| Kayıt ol | ![Kayıt ol](docs/screenshots/kayit.png) |

### Yönetici (Admin)

| Ekran | Görüntü |
|-------|---------|
| Yönetim paneli | ![Yönetim paneli](docs/screenshots/yonetim-paneli.png) |
| Veteriner hekimler | ![Veteriner hekimler](docs/screenshots/hekimler.png) |
| Hekim çalışma saatleri ve izinler | ![Hekim detayı](docs/screenshots/hekim-detay.png) |
| Hizmetler, süre ve ücretler | ![Hizmetler](docs/screenshots/hizmetler.png) |
| Randevu listesi | ![Randevular](docs/screenshots/randevular.png) |
| Klinik çalışma saatleri | ![Klinik çalışma saatleri](docs/screenshots/klinik-calisma-saatleri.png) |

### Veteriner hekim

| Ekran | Görüntü |
|-------|---------|
| Hekim paneli | ![Hekim paneli](docs/screenshots/hekim-paneli.png) |
| Randevu detayı ve onay / ret | ![Randevu detayı](docs/screenshots/randevu-detay.png) |
| Çalışma saatlerim | ![Çalışma saatlerim](docs/screenshots/calisma-saatlerim.png) |

### Üye (hayvan sahibi)

| Ekran | Görüntü |
|-------|---------|
| Üye paneli | ![Üye paneli](docs/screenshots/uye-paneli.png) |
| Randevu alma (uygun saatler) | ![Randevu alma](docs/screenshots/randevu-al.png) |
| Evcil hayvan, aşı takvimi ve muayene geçmişi | ![Evcil hayvan](docs/screenshots/evcil-hayvan.png) |
| Profilim | ![Profilim](docs/screenshots/profilim.png) |
| Mobil görünüm | ![Mobil](docs/screenshots/mobil.png) |

## 4. REST API

REST API, web sayfaları ve MCP araçlarıyla **aynı servisleri** (`AppointmentService`, `PetService`, `VaccinationService`) kullanır; uygun saat, çakışma ve erişim kuralları tek yerde yazılıdır. Kod: `src/VetClinic.Web/Controllers/Api/`.

- **Kimlik doğrulama:** her istek `Authorization: Bearer <anahtar>` başlığı ister. Anahtar, uygulamada **API / MCP Erişimi** sayfasından oluşturulur ve sahibinin yetkileriyle çalışır. Oturum çerezi kabul edilmez (CSRF'ye kapalı).
- **Veri izolasyonu:** üye yalnızca kendi hayvanlarını ve randevularını, hekim yalnızca kendi hastalarını ve randevularını görür; Admin hepsini görür. Başka birine ait kayıt istendiğinde **404** döner (kaydın varlığı açığa çıkmaz).
- **DTO:** cevaplar veritabanı entity'leri değil, `Models/Dtos` altındaki DTO'lardır; kullanıcı kimlikleri, parola verisi ve `RowVersion` gibi iç alanlar dışarı çıkmaz.
- **LINQ:** filtreler (`specialty`, `serviceId`, `species`, `status`, `from`/`to`) ve gelir raporu (`GroupBy`) EF Core LINQ sorgularıdır.
- **Hatalar:** RFC 7807 *problem details* biçiminde, Türkçe `detail` ile döner. Anahtarsız veya geçersiz anahtarla gelen istek **401** alır (giriş sayfasına yönlendirilmez).

### Uçlar

| Metot | Uç | Açıklama | Kimler | Durum kodları |
|-------|----|----------|--------|---------------|
| GET | `/api/services` | Aktif hizmetler (ad, açıklama, fiyat, süre) | Her rol | 200, 401 |
| GET | `/api/veterinarians?specialty=&serviceId=` | Aktif hekimler; uzmanlık adına ve hizmete göre filtre | Her rol | 200, 401 |
| GET | `/api/veterinarians/{id}` | Tek hekim | Her rol | 200, 401, 404 |
| GET | `/api/availability?serviceId=&date=&petId=` | Hizmet ve gün için **uygun hekimler ve boş saatleri**; `petId` verilirse hayvanın başka randevusuyla çakışan saatler de çıkarılır | Her rol (`petId` yalnızca görülebilen hayvan) | 200, 400, 401, 404 |
| GET | `/api/pets?species=` | Kullanıcının görebildiği hayvanlar | Her rol | 200, 401 |
| GET | `/api/pets/{id}` | Tek hayvan | Her rol | 200, 401, 404 |
| GET | `/api/pets/{id}/vaccinations` | **Aşı geçmişi, yaklaşan ve geciken dozlar** | Her rol | 200, 401, 404 |
| GET | `/api/appointments?status=&from=&to=` | Görülebilen randevular (en fazla 500) | Her rol | 200, 400, 401 |
| GET | `/api/appointments/{id}` | Tek randevu | Her rol | 200, 401, 404 |
| POST | `/api/appointments` | `Bekliyor` durumunda randevu talebi | Üye (kendi hayvanı), Admin; hekim → 403 | 201, 400, 401, 403, 404 |
| POST | `/api/appointments/{id}/status` | `Approved`, `Rejected` (gerekçe zorunlu), `Cancelled`, `Completed`, `NoShow` | Web sayfasındaki kurallarla aynı | 200, 400, 401, 404 |
| GET | `/api/reports/revenue-by-service?from=&to=` | **Hizmet türüne göre tamamlanan randevu sayısı ve gelir** (LINQ `GroupBy`) | Yalnızca Admin | 200, 400, 401, 403 |

### DTO'lar

| DTO | Alanlar |
|-----|---------|
| `ServiceDto` | `id`, `name`, `description`, `price`, `durationMinutes` |
| `VeterinarianDto` | `id`, `name`, `phone`, `specialties[]`, `services[]` (`ServiceDto`), `workingHours[]` (`day`, `start`, `end`) |
| `AvailableVeterinarianDto` | `veterinarianId`, `name`, `specialties[]`, `slots[]` (`start`, `end`) |
| `PetDto` | `id`, `name`, `species`, `breed`, `sex`, `birthDate`, `weightKg`, `microchipNo`, `ownerId`, `ownerName`, `isActive` |
| `VaccinationScheduleDto` | `petId`, `petName`, `species`, `ownerName`, `history[]`, `upcoming[]`, `overdue[]` (`vaccineName`, `dueDate`, `daysLeft`) |
| `AppointmentDto` | `id`, `petId`, `petName`, `veterinarianId`, `veterinarianName`, `serviceName`, `price`, `start`, `end`, `status`, `statusText`, `statusReason` |
| `RevenueReportDto` | `from`, `to`, `totalRevenue`, `services[]` (`serviceName`, `completedAppointments`, `totalRevenue`, `averagePrice`) |
| `CreateAppointmentRequest` (istek) | `petId`, `serviceId`, `veterinarianId`, `start` (Türkiye saati, `yyyy-MM-ddTHH:mm`), `notes` (isteğe bağlı) |
| `ChangeAppointmentStatusRequest` (istek) | `status`, `reason` |

### Gerçek istek ve cevap örnekleri

Aşağıdaki cevaplar çalışan uygulamadan, ayrı bir test veritabanındaki örnek verilerle 17.12.2026'da alınmıştır (örnek üye: Selin Kara, kedisi Tarçın). Anahtar değerleri gösterilmemiştir.

**Hizmete göre hekimler:** `GET /api/veterinarians?serviceId=4` (Diş Temizliği) → `200 OK`

```json
[
  {
    "id": 2,
    "name": "Zeynep Kaya",
    "phone": "05334445566",
    "specialties": [
      "Cerrahi"
    ],
    "services": [
      {
        "id": 1,
        "name": "Genel Muayene",
        "description": "Genel sağlık kontrolü ve fiziksel muayene.",
        "price": 750.00,
        "durationMinutes": 30
      },
      {
        "id": 4,
        "name": "Diş Temizliği",
        "description": "Diş taşı temizliği ve ağız bakımı.",
        "price": 2500.00,
        "durationMinutes": 60
      }
    ],
    "workingHours": [
      {
        "day": "Pazartesi",
        "start": "13:00",
        "end": "18:00"
      },
      {
        "day": "Salı",
        "start": "09:00",
        "end": "18:00"
      }
    ]
  }
]
```

**Uygun hekimler ve saatler:** `GET /api/availability?serviceId=4&date=2026-12-28&petId=7` → `200 OK`

60 dakikalık hizmet için yalnızca hekimin çalışma aralığına sığan, hekimin ve Tarçın'ın diğer randevularıyla çakışmayan başlangıç saatleri listelenir (Tarçın'ın o gün 13:30 ve 15:00'te randevusu olduğu için daha erken saatler çıkarılmıştır).

```json
[
  {
    "veterinarianId": 2,
    "name": "Zeynep Kaya",
    "specialties": [
      "Cerrahi"
    ],
    "slots": [
      {
        "start": "2026-12-28T15:30:00",
        "end": "2026-12-28T16:30:00"
      },
      {
        "start": "2026-12-28T15:45:00",
        "end": "2026-12-28T16:45:00"
      },
      {
        "start": "2026-12-28T16:00:00",
        "end": "2026-12-28T17:00:00"
      },
      {
        "start": "2026-12-28T16:15:00",
        "end": "2026-12-28T17:15:00"
      },
      {
        "start": "2026-12-28T16:30:00",
        "end": "2026-12-28T17:30:00"
      },
      {
        "start": "2026-12-28T16:45:00",
        "end": "2026-12-28T17:45:00"
      },
      {
        "start": "2026-12-28T17:00:00",
        "end": "2026-12-28T18:00:00"
      }
    ]
  }
]
```

**Aşı geçmişi, yaklaşan ve geciken dozlar:** `GET /api/pets/7/vaccinations` → `200 OK`

```json
{
  "petId": 7,
  "petName": "Tarçın",
  "species": "Kedi",
  "ownerName": "Selin Kara",
  "history": [
    {
      "id": 8,
      "vaccineName": "İç parazit",
      "administeredDate": "2026-11-20T00:00:00",
      "nextDueDate": "2027-02-20",
      "veterinarianName": "Zeynep Kaya",
      "batchNumber": null,
      "notes": null
    },
    {
      "id": 6,
      "vaccineName": "Karma (FVRCP)",
      "administeredDate": "2025-12-30T00:00:00",
      "nextDueDate": "2026-12-30",
      "veterinarianName": "İlker Hekim",
      "batchNumber": null,
      "notes": null
    },
    {
      "id": 7,
      "vaccineName": "Kuduz",
      "administeredDate": "2025-12-05T00:00:00",
      "nextDueDate": "2026-12-05",
      "veterinarianName": "İlker Hekim",
      "batchNumber": null,
      "notes": null
    }
  ],
  "upcoming": [
    {
      "vaccineName": "Karma (FVRCP)",
      "dueDate": "2026-12-30",
      "daysLeft": 13
    },
    {
      "vaccineName": "İç parazit",
      "dueDate": "2027-02-20",
      "daysLeft": 65
    }
  ],
  "overdue": [
    {
      "vaccineName": "Kuduz",
      "dueDate": "2026-12-05",
      "daysLeft": -12
    }
  ]
}
```

**Randevu oluşturma:**

```http
POST /api/appointments
Authorization: Bearer vc_...
Content-Type: application/json; charset=utf-8

{"petId":7,"serviceId":1,"veterinarianId":1,"start":"2026-12-28T15:00","notes":"Diş taşı kontrolü"}
```

Cevap: `201 Created`, `Location: http://localhost:5081/api/appointments/1012`

```json
{
  "id": 1012,
  "petId": 7,
  "petName": "Tarçın",
  "veterinarianId": 1,
  "veterinarianName": "İlker Hekim",
  "serviceName": "Genel Muayene",
  "price": 750.00,
  "start": "2026-12-28T15:00:00",
  "end": "2026-12-28T15:30:00",
  "status": "Pending",
  "statusText": "Bekliyor",
  "statusReason": null
}
```

**Hekimin dolu saatiyle kısmen çakışan istek:** `{"petId":7,"serviceId":4,"veterinarianId":2,"start":"2026-12-28T14:00"}` → `400 Bad Request`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "İstek işlenemedi",
  "status": 400,
  "detail": "Bu saat aralığında hekimin başka bir randevusu var."
}
```

**Başka üyenin hayvanı:** başka bir üyenin anahtarıyla `GET /api/pets/7` → `404 Not Found` (aynı istekle randevu oluşturma da `404` döner)

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Bulunamadı",
  "status": 404,
  "detail": "Evcil hayvan bulunamadı."
}
```

**Gelir raporu (Admin):** `GET /api/reports/revenue-by-service?from=2026-12-01&to=2026-12-31` → `200 OK`. Aynı istek üye anahtarıyla `403 Forbidden`, anahtarsız `401 Unauthorized` döner.

```json
{
  "from": "2026-12-01",
  "to": "2026-12-31",
  "totalRevenue": 1500.00,
  "services": [
    {
      "serviceName": "Genel Muayene",
      "completedAppointments": 2,
      "totalRevenue": 1500.00,
      "averagePrice": 750.00
    }
  ]
}
```

> Windows'ta Türkçe karakter içeren gövdeyi `curl -d '...'` ile göndermek, komut satırının kodlaması yüzünden geçersiz JSON'a (400) yol açabilir; gövdeyi UTF-8 bir dosyaya yazıp `--data-binary @istek.json` ile gönderin.

## AI Assistant and MCP Integration

Üyenin web sohbeti ve dış MCP istemcileri aynı klinik hizmetlerine erişir. Dil modelini yalnızca web sohbeti için yerelde çalıştırmak gerekir. MCP sunucusu web sohbeti kapalıyken de çalışır.

### Web asistanını çalıştırma

1. Aşağıdaki kurulum bölümüne göre .NET 10 uygulamasını ve mevcut veritabanını hazırlayın. Asistan için ek migration gerekmez.
2. Bu bilgisayarda taşınabilir llama.cpp ve Qwen3-4B-Instruct-2507 Q4_K_M modeli proje dışında, `D:\VetClinic-LocalAI` altındadır. Aşağıdaki komutu model henüz çalışmıyorsa ayrı bir PowerShell penceresinde başlatın. Başka makinelerde [llama.cpp](https://github.com/ggml-org/llama.cpp/releases) ve [GGUF modelini](https://huggingface.co/unsloth/Qwen3-4B-Instruct-2507-GGUF) temin edip yolları uyarlayın. CPU için `-ngl 0` kullanılabilir.

```powershell
Set-Location D:\VetClinic-LocalAI
.\runtime\llama-server.exe -m Qwen3-4B-Instruct-2507-Q4_K_M.gguf --alias vetclinic --host 127.0.0.1 --port 8091 -ngl 99 -c 4096 -np 1 --no-webui --log-disable
```

3. Proje kökünde `dotnet run --project src/VetClinic.Web` komutunu çalıştırın. Üye olarak giriş yapın ve sağ alttan **VetClinic AI** düğmesini açın. Enter gönderir, Shift+Enter yeni satır ekler, Esc pencereyi kapatır. Temizleme eylemi mevcut seçimi de kaldırır.
4. Varsayılan `Assistant__BaseUrl` değeri `http://127.0.0.1:8091/v1/`, `Assistant__Model` değeri `vetclinic`. Farklı bir yerel sağlayıcı için bu ortam değişkenlerini uygulamayı başlatmadan önce ayarlayın. Sağlayıcının models, chat/completions ve JSON Schema çıktılarını desteklemesi gerekir. Model hazır değilse asistan çevrimdışı görünür. Ücretli veya uzak API etkinleştirilmez.

### Mimari ve güvenlik

- `AssistantController` yalnızca üye oturumlarını kabul eder. Sunucu kimliği Identity üzerinden çözer. İstekler antiforgery ile korunur ve kullanıcı başına dakikada 24 istekle sınırlıdır. Mesaj sınırı 700 karakterdir.
- `IAssistantModel` değiştirilebilir sağlayıcı arayüzüdür. `LocalModel` yalnızca geri döngü adreslerine bağlanır. Mesaj, önceki sınırlı araç parametreleri ve özet sonuçlar yerel modele gider. Klinik kayıtların tamamı, erişim kodları ve anahtarlar modele aktarılmaz. Metin alanına gizli bilgi yazmayın.
- `AssistantService` modelin seçtiği işlemi izin verilen araçlarla sınırlar. Hayvan listesi, aşılar, muayene geçmişi, yaklaşan randevular, müsait hekimler ve saatler gerçek kayıtlardan gelir. Yanıtın giriş cümlesini model doğrulanmış seçeneklerden seçer. Tarih, fiyat ve durum kartlarını sunucu üretir. İstemci metni HTML olarak yorumlamaz.
- `PetService`, `VaccinationService`, `AppointmentService` ve `CurrentUserService` erişim ve randevu kurallarını paylaşır. Model SQL, dosya, kabuk, yönetim, iptal veya erteleme işlemi çalıştıramaz. Admin ve hekim web sohbeti kullanmaz.
- Sohbet sayfada kalır. Sunucu, son araç parametrelerini ve seçenekleri hesap ve sohbet kimliğiyle en çok 15 dakika bellekte tutar. Seçimler ve onaylar en çok 5 dakika geçerlidir. Yeniden başlatma bu durumu siler. Birden çok sunucuya geçilirse atomik, paylaşımlı bir onay deposu gerekir.

### Kullanım ve onay

“Pamuk'un bir sonraki aşısı ne zaman?”, “Yaklaşan randevularımı göster.” ve “21 Aralık'ta genel muayene için hangi veterinerler müsait?” örneklerini kendi hayvanınız ve geçerli tarihlerle deneyin. “Pamuk için yarın saat 10'da randevu almak istiyorum.” sorusunda hizmet eksikse asistan hizmeti sorar. Dolu saatlerde alternatifler gösterilir.

Web sohbetinde bir saat seçilince hayvan, hizmet, hekim, tarih, saat, süre, ücret ve Bekliyor durumu gösterilir. Mesajla “evet” yazmak kayıt oluşturmaz. **Talebi onayla** düğmesi ayrı bir sunucu isteği gönderir. `ConfirmationStore` tek kullanımlık onayı kullanıcıya ve kanala bağlar. `BookingConfirmation` yetkiyi ve `AppointmentService.BookAsync` randevu koşullarını yeniden kontrol eder.

Dış istemcide Streamable HTTP ile uygulamanın `/mcp` adresine bağlanın. Üyenin erişim anahtarını istemcinin gizli başlık ayarlarında Bearer olarak kullanın. `initialize`, `notifications/initialized`, `tools/list` ve `tools/call` sırasını izleyin. Dört aracın şemaları aşağıdadır. **Yazma sözleşmesi değişti.** İlk `randevu_olustur` çağrısı kayıt oluşturmaz. `confirmationRequired`, `summary`, `notes` ve tek kullanımlık `onay` döner. İstemci özeti kullanıcıya göstermeli ve açık onay almalıdır. Otomatik araç onayını kapatın. Aynı parametrelerle yalnızca onay sonrasında `onay` alanını ekleyip tekrar çağırın. Sunucu kodun sahibi, süresi, kanal ve parametreleri doğrular. Dış istemcinin insan onayını nasıl aldığı sunucu tarafından görülemez.

### Canlı doğrulama ve ekran görüntüleri

18.12.2026 tarihinde geçici test üyeleriyle Chromium, yerel Qwen modeli ve ayrı bir MCP TypeScript SDK istemcisi kullanıldı. SDK ekranları gerçek protokol sonuçlarını gösterir. 17 Aralık tarihli Inspector örnekleri önceki sürüme aittir. Test sırasında oluşturulan kayıt kimlikleri örnektir.

| Web sohbeti | Sonuç |
|---|---|
| [Asistan düğmesi](docs/screenshots/assistant/shot-button.png) | [Açık sohbet](docs/screenshots/assistant/shot-open.png) · [Mobil](docs/screenshots/assistant/shot-mobile.png) |
| [Aşı takvimi](docs/screenshots/assistant/shot-vaccine.png) | [Müsait hekim ve saatler](docs/screenshots/assistant/shot-slots.png) |
| [Randevu özeti](docs/screenshots/assistant/shot-confirmation.png) | [Başarılı talep](docs/screenshots/assistant/shot-booked.png) · [Yaklaşan randevular](docs/screenshots/assistant/shot-upcoming.png) |
| [MCP araç listesi](docs/screenshots/assistant/mcp-list.png) | [MCP araç sonucu](docs/screenshots/assistant/mcp-execution.png) |

Veritabanı oluşturmayan asistan testleri için `dotnet test --filter FullyQualifiedName~AssistantSecurityTests` kullanın. Canlı doğrulamada iki ayrı üyeyle diğer hesabın hayvanı ve onayını deneyin. Onay öncesi kayıt olmadığını, ilk onayda tek bir Bekliyor satırı oluştuğunu ve tekrar gönderimin reddedildiğini kontrol edin. MCP için eksik, hatalı, iptal edilmiş ve süresi dolmuş anahtarlarda HTTP 401 beklenir.

## 5. Yapay Zekâ Entegrasyonu (MCP Sunucusu)

Uygulama, `/mcp` adresinde bir **Model Context Protocol (MCP)** sunucusu sunar. MCP, yapay zekâ asistanlarının dış sistemlerdeki araçları standart bir protokolle (JSON-RPC 2.0) çağırmasını sağlar. Böylece MCP destekleyen herhangi bir yapay zekâ asistanı, kullanıcı adına uygun saatleri sorgulayabilir, aşı takvimini okuyabilir ve randevu talebi oluşturabilir.

- Web asistanı yerel modeli kullanır. Harici MCP istemcisi ise kendi modelini seçebilir.
- Taşıma: **Streamable HTTP**, durumsuz (stateless). Her istek kendi erişim anahtarını taşır.
- Sunucu bilgisi: `veteriner-klinigi` sürüm `1.0.0`. Araçlar: `src/VetClinic.Web/Mcp/VetClinicMcpTools.cs`.

### Mimari: tek iş katmanı

```
 MVC sayfaları ─┐
 REST API ──────┼──► AppointmentService / VaccinationService / PetService ──► EF Core ──► SQL Server
 MCP araçları ──┘          (uygun saat, çakışma, kilit, erişim kuralları)
```

MCP araçları iş kuralı içermez; web sayfaları ve REST API ile **aynı servisleri** çağırır. Bu yüzden çalışma saatleri, hekim izinleri, çakışma kontrolü, `sp_getapplock` ile eşzamanlılık kilidi, rol kuralları ve veri izolasyonu MCP için de aynen geçerlidir. MCP ile oluşturulan randevu doğrudan veritabanına yazılır ve web sayfasında, REST API'de ve hekimin onay ekranında hemen görünür.

### Kimlik doğrulama ve yetkilendirme

1. Uygulamaya giriş yapın ve menüden **API / MCP Erişimi** sayfasını açın.
2. Yeni bir erişim anahtarı oluşturun (`vc_...`). Anahtar yalnızca bir kez gösterilir; veritabanında sadece SHA-256 özeti saklanır. Anahtarın süresi dolar ve istendiği an iptal edilebilir.
3. MCP istemcisinde her isteğe `Authorization: Bearer vc_...` başlığını ekleyin.

- Anahtarsız, geçersiz, süresi dolmuş veya iptal edilmiş anahtarla yapılan istekler **401** döner. Çerezle giriş MCP'de kabul edilmez (CSRF'ye kapalı).
- Araçlar, anahtarın sahibi olan kullanıcının yetkileriyle çalışır: **Üye** yalnızca kendi hayvanlarını görür ve yalnızca kendi hayvanına randevu alabilir; **Hekim** yalnızca kendi hastalarının aşı takvimini görür ve randevu oluşturamaz; **Admin** tüm kayıtlara erişir.
- Başka bir kullanıcının hayvanının adı yazılsa bile sonuç "bulunamadı" olur; kayıtların varlığı dahi açığa çıkmaz.

### Araçlar

| Araç | Tür | Parametreler | Açıklama |
|------|-----|--------------|----------|
| `uygun_saatler` | Okuma | `hizmet`, `tarih` (yyyy-MM-dd), isteğe bağlı `hekim`, `hayvan_adi` | Hizmeti veren hekimleri ve o gündeki boş saatlerini listeler. `hayvan_adi` verilirse hayvanın başka randevusuyla çakışan saatler de çıkarılır. Hekim adı Türkçe harflere duyarlıdır (`ilker` → `İlker`). |
| `asi_takvimi` | Okuma | `hayvan_adi` | Aşı geçmişi, yaklaşan dozlar (kalan gün ile) ve geciken dozlar. |
| `randevularim` | Okuma | — | Kullanıcının bugünden itibaren randevuları ve durumları. |
| `randevu_olustur` | **Yazma** | `hayvan_adi`, `hizmet`, `hekim_id`, `baslangic` (yyyy-MM-ddTHH:mm), isteğe bağlı `notlar`, ikinci çağrıda `onay` | Önce özet döner. Kullanıcı onayıyla ikinci çağrıda Bekliyor durumunda kaydeder. |

Okuma araçları MCP'de `readOnlyHint` ile işaretlidir; böylece istemci yazma işleminden önce kullanıcıdan onay isteyebilir. Hatalı istekler (yanlış tarih biçimi, dolu saat, bulunamayan hayvan, yetkisiz işlem) Türkçe açıklamalı MCP hata sonucu (`isError: true`) olarak döner; asistan bu mesajı kullanıcıya aktarabilir.

### Örnek kullanım akışı

Kullanıcı asistana *"Pamuk için 21 Aralık'ta İlker Hekim'den genel muayene randevusu al"* dediğinde asistan araçları şu sırayla çağırır:

1. `uygun_saatler` → `{"hizmet": "Genel Muayene", "tarih": "2026-12-21", "hekim": "ilker", "hayvan_adi": "Pamuk"}`
2. Kullanıcıya boş saatleri sunar, kullanıcı 10:00'ı seçer.
3. `randevu_olustur` → `{"hayvan_adi": "Pamuk", "hizmet": "Genel Muayene", "hekim_id": 1, "baslangic": "2026-12-21T10:00"}`
4. Özeti gösterin. Kullanıcı onaylarsa aynı çağrıyı dönen `onay` alanıyla yineleyin.

Örnek yanıt:

```json
{"id":1,"petId":1,"petName":"Pamuk","veterinarianId":1,"veterinarianName":"İlker Hekim","serviceName":"Genel Muayene",
 "price":750.00,"start":"2026-12-21T10:00:00","end":"2026-12-21T10:30:00","status":"Pending","statusText":"Bekliyor","statusReason":null}
```

Aynı onay kodu tekrar kullanılırsa veya saat doluysa `isError: true` döner.

### MCP istemcisinden gerçek çağrı (17 Aralık, iki aşamalı onaydan önce)

MCP Inspector 0.22.0 ile uygulamaya bağlanılıp `randevu_olustur` aracı çağrılmıştır: taşıma *Streamable HTTP*, adres `http://localhost:5081/mcp`, sunucu `veteriner-klinigi 1.0.0`, dört araç listelenmiş, araç başarıyla çalışmış ve `Bekliyor` durumunda bir randevu oluşturmuştur. `Authorization` başlığındaki anahtar gizlidir; görüntü ayrı bir test veritabanındaki örnek üye ile alınmıştır.

![MCP Inspector ile randevu_olustur çağrısı](docs/screenshots/mcp-istemci.png)

### Gerçek araç çağrıları (17 Aralık, eski sürüm)

Aşağıdaki girdiler ve çıktılar çalışan uygulamadan, MCP Inspector 0.22.0 (CLI) ile örnek üye Selin Kara'nın anahtarı kullanılarak 17.12.2026'da alınmıştır. Çıktılar sunucunun döndürdüğü metnin aynısıdır (yalnızca okunabilirlik için girintilenmiştir).

| Kontrol | Sonuç |
|---------|-------|
| `initialize` anahtarsız / geçersiz anahtarla | `401 Unauthorized` |
| `initialize` geçerli anahtarla | `200`, `serverInfo`: `veteriner-klinigi` `1.0.0`, protokol `2025-06-18` |
| `tools/list` | `uygun_saatler`, `asi_takvimi`, `randevularim`, `randevu_olustur` |
| `tools/call` | Her araç çalıştı; hatalı istekler `isError: true` ve Türkçe mesajla döndü |

**`uygun_saatler`** (okuma) — girdi `{"hizmet": "Diş Temizliği", "tarih": "2026-12-28", "hayvan_adi": "Tarçın"}`

Çıktı, aynı gün ve hizmet için REST API'nin `GET /api/availability?serviceId=4&date=2026-12-28&petId=7` cevabıyla **birebir aynıdır** (4. bölüm); iki kanal aynı `AppointmentService.GetAvailableVeterinariansAsync` metodunu çağırır.

```json
[
  {
    "veterinarianId": 2,
    "name": "Zeynep Kaya",
    "specialties": [
      "Cerrahi"
    ],
    "slots": [
      {
        "start": "2026-12-28T15:30:00",
        "end": "2026-12-28T16:30:00"
      },
      {
        "start": "2026-12-28T15:45:00",
        "end": "2026-12-28T16:45:00"
      },
      {
        "start": "2026-12-28T16:00:00",
        "end": "2026-12-28T17:00:00"
      },
      {
        "start": "2026-12-28T16:15:00",
        "end": "2026-12-28T17:15:00"
      },
      {
        "start": "2026-12-28T16:30:00",
        "end": "2026-12-28T17:30:00"
      },
      {
        "start": "2026-12-28T16:45:00",
        "end": "2026-12-28T17:45:00"
      },
      {
        "start": "2026-12-28T17:00:00",
        "end": "2026-12-28T18:00:00"
      }
    ]
  }
]
```

**`asi_takvimi`** (okuma) — girdi `{"hayvan_adi": "Tarçın"}`

```json
[
  {
    "petId": 7,
    "petName": "Tarçın",
    "species": "Kedi",
    "ownerName": "Selin Kara",
    "history": [
      {
        "id": 8,
        "vaccineName": "İç parazit",
        "administeredDate": "2026-11-20T00:00:00",
        "nextDueDate": "2027-02-20",
        "veterinarianName": "Zeynep Kaya",
        "batchNumber": null,
        "notes": null
      },
      {
        "id": 6,
        "vaccineName": "Karma (FVRCP)",
        "administeredDate": "2025-12-30T00:00:00",
        "nextDueDate": "2026-12-30",
        "veterinarianName": "İlker Hekim",
        "batchNumber": null,
        "notes": null
      },
      {
        "id": 7,
        "vaccineName": "Kuduz",
        "administeredDate": "2025-12-05T00:00:00",
        "nextDueDate": "2026-12-05",
        "veterinarianName": "İlker Hekim",
        "batchNumber": null,
        "notes": null
      }
    ],
    "upcoming": [
      {
        "vaccineName": "Karma (FVRCP)",
        "dueDate": "2026-12-30",
        "daysLeft": 13
      },
      {
        "vaccineName": "İç parazit",
        "dueDate": "2027-02-20",
        "daysLeft": 65
      }
    ],
    "overdue": [
      {
        "vaccineName": "Kuduz",
        "dueDate": "2026-12-05",
        "daysLeft": -12
      }
    ]
  }
]
```

**`randevu_olustur`** (yazma) — girdi `{"hayvan_adi": "Tarçın", "hizmet": "Genel Muayene", "hekim_id": 1, "baslangic": "2026-12-29T10:30", "notlar": "Yıllık kontrol"}`

```json
{
  "id": 1013,
  "petId": 7,
  "petName": "Tarçın",
  "veterinarianId": 1,
  "veterinarianName": "İlker Hekim",
  "serviceName": "Genel Muayene",
  "price": 750.00,
  "start": "2026-12-29T10:30:00",
  "end": "2026-12-29T11:00:00",
  "status": "Pending",
  "statusText": "Bekliyor",
  "statusReason": null
}
```

Kayıt veritabanına `Pending` (`Bekliyor`) durumunda, 750,00 ₺ ve 30 dakika ile, oluşturan kullanıcı örnek üye olarak yazılmıştır; web arayüzünde hekimin onay ekranında görünür.

**`randevularim`** (okuma) — girdi yok; kullanıcının bugünden itibaren randevuları (REST ve MCP ile oluşturulanlar birlikte):

```json
[
  {
    "id": 1011,
    "petId": 7,
    "petName": "Tarçın",
    "veterinarianId": 2,
    "veterinarianName": "Zeynep Kaya",
    "serviceName": "Diş Temizliği",
    "price": 2500.00,
    "start": "2026-12-28T13:30:00",
    "end": "2026-12-28T14:30:00",
    "status": "Pending",
    "statusText": "Bekliyor",
    "statusReason": null
  },
  {
    "id": 1012,
    "petId": 7,
    "petName": "Tarçın",
    "veterinarianId": 1,
    "veterinarianName": "İlker Hekim",
    "serviceName": "Genel Muayene",
    "price": 750.00,
    "start": "2026-12-28T15:00:00",
    "end": "2026-12-28T15:30:00",
    "status": "Pending",
    "statusText": "Bekliyor",
    "statusReason": null
  },
  {
    "id": 1013,
    "petId": 7,
    "petName": "Tarçın",
    "veterinarianId": 1,
    "veterinarianName": "İlker Hekim",
    "serviceName": "Genel Muayene",
    "price": 750.00,
    "start": "2026-12-29T10:30:00",
    "end": "2026-12-29T11:00:00",
    "status": "Pending",
    "statusText": "Bekliyor",
    "statusReason": null
  },
  {
    "id": 1014,
    "petId": 7,
    "petName": "Tarçın",
    "veterinarianId": 1,
    "veterinarianName": "İlker Hekim",
    "serviceName": "Genel Muayene",
    "price": 750.00,
    "start": "2026-12-29T11:00:00",
    "end": "2026-12-29T11:30:00",
    "status": "Pending",
    "statusText": "Bekliyor",
    "statusReason": null
  }
]
```

**Hatalı ve yetkisiz istekler** (hepsi `isError: true`):

| Çağrı | Mesaj |
|-------|-------|
| `randevu_olustur` aynı saat ikinci kez (`hekim_id` 1, `2026-12-29T10:30`) | Bu saat aralığında hekimin başka bir randevusu var. |
| `randevu_olustur` hekimin vermediği hizmet (`Tıraş ve Bakım`, `hekim_id` 1) | Seçilen hekim bu hizmeti vermiyor. |
| `uygun_saatler` yanlış tarih biçimi (`29.12.2026`) | Tarih yyyy-MM-dd biçiminde olmalıdır, örn. 2026-12-21. |
| `asi_takvimi` başka bir üyenin anahtarıyla `Tarçın` | 'Tarçın' adında, erişebileceğiniz bir evcil hayvan bulunamadı. |
| `randevu_olustur` başka bir üyenin anahtarıyla `Tarçın` | 'Tarçın' adında, randevu alabileceğiniz bir evcil hayvan bulunamadı. |

### Bağlanma

Yerel testte uygulamayı `http` profiliyle başlatın (`dotnet run --project src/VetClinic.Web --launch-profile http`, adres `http://localhost:5063`). Node.js tabanlı istemciler ASP.NET geliştirme sertifikasına varsayılan olarak güvenmediği için `https://localhost:7132` adresi ek ayar gerektirir. Erişim anahtarını yalnızca yerel makinede düz HTTP üzerinden gönderin.

**MCP Inspector (CLI)** ile:

```bash
# Araç listesi
npx @modelcontextprotocol/inspector@0.22.0 --cli http://localhost:5063/mcp --transport http \
  --header "Authorization: Bearer vc_..." --method tools/list

# Araç çağrısı
npx @modelcontextprotocol/inspector@0.22.0 --cli http://localhost:5063/mcp --transport http \
  --header "Authorization: Bearer vc_..." --method tools/call --tool-name asi_takvimi --tool-arg hayvan_adi=Pamuk
```

Inspector'ın görsel arayüzü için `npx @modelcontextprotocol/inspector@0.22.0` çalıştırıp *Transport: Streamable HTTP*, *URL: http://localhost:5063/mcp* ve `Authorization` başlığını girin. (Inspector'ın 2.x sürümleri daha yeni bir Node.js sürümü ister; Node 24.21 ile 2.19.0 sürümü araç listesini boş döndürdüğü için testlerde 0.22.0 kullanılmıştır.)

**Protokol düzeyinde (curl)** — istemci olmadan doğrudan JSON-RPC:

```bash
curl http://localhost:5063/mcp \
  -H "Authorization: Bearer vc_..." -H "Content-Type: application/json" \
  -H "Accept: application/json, text/event-stream" \
  -d '{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"uygun_saatler","arguments":{"hizmet":"Genel Muayene","tarih":"2026-12-21"}}}'
```

**Yapay zekâ asistanları:** Streamable HTTP destekleyen MCP istemcilerinde sunucu adresi olarak `http://localhost:5063/mcp` ve başlık olarak `Authorization: Bearer vc_...` tanımlanması yeterlidir.

### Testler

`tests/VetClinic.Tests/Mcp` klasöründeki uçtan uca testler, gerçek uygulamayı (`Program.cs`) geçici bir LocalDB veritabanıyla bellekte çalıştırır ve resmi **MCP C# istemcisi** ile `/mcp` adresine gerçek HTTP istekleri gönderir. Doğrulananlar:

- Anahtarsız, geçersiz ve iptal edilmiş anahtar → 401; geçerli anahtar → 200.
- Gerekli üç aracın listelenmesi ve okuma/yazma işaretleri.
- `uygun_saatler` sonucunun doğrudan `AppointmentService` sonucu ile aynı olması; hayvan adıyla çakışan saatlerin çıkarılması; Türkçe harfli hekim filtresi.
- `randevu_olustur` ile oluşan kaydın SQL Server'da (`Bekliyor`, doğru hekim/saat/süre/oluşturan kullanıcı) bulunması, aynı kaydın REST API'den okunabilmesi ve saatin artık uygun görünmemesi.
- Dolu saate ikinci randevunun reddedilmesi; başka sahibin hayvanına randevu alınamaması; hekimin randevu oluşturamaması.
- `asi_takvimi`'nin yaklaşan/geciken dozları doğru hesaplaması ve başka kullanıcının hayvanını göstermemesi.

```bash
dotnet test --filter "FullyQualifiedName~VetClinic.Tests.Mcp"
```

## 6. Kurulum ve Çalıştırma

Gereksinimler: .NET 10 SDK, SQL Server LocalDB.

```bash
git clone https://github.com/abdulwahab-24/veteriner-klinigi-randevu.git
cd veteriner-klinigi-randevu

# NuGet paketlerini indir (yeni klonda "dotnet ef" komutu bu adım olmadan NETSDK1004 hatası verir)
dotnet restore

# Admin hesabı (depoya yazılmaz, yalnızca yerel makinede saklanır)
dotnet user-secrets set "AdminAccount:Email" "ogrencinumarasi@sakarya.edu.tr" --project src/VetClinic.Web
dotnet user-secrets set "AdminAccount:Password" "<ADMIN_SIFRESI>" --project src/VetClinic.Web

# Veritabanını oluştur
dotnet tool install --global dotnet-ef --version 10.0.16
# (dotnet-ef daha eski bir sürümle zaten kuruluysa: dotnet tool update --global dotnet-ef --version 10.0.16)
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
tests/VetClinic.Tests   xUnit: randevu kuralları ve eşzamanlılık, erişim kuralları, aşı takvimi, güvenlik, uçtan uca MCP testleri
```

## 8. Katkılar

Her madde `main` dalındaki commit'lere dayanır (`git log` ile doğrulanabilir).

| Üye | Katkılar |
|-----|----------|
| **abdulwahab-24** (Abdulwahab) | Proje iskeleti ve ilk README; EF Core modeli, ilk migration ve yerel Türkiye saati; başlangıç verisi, kimlik doğrulama, sahip/evcil hayvan/hekim/hizmet/uzmanlık/çalışma saati/aşı yönetimi; randevu sistemi (uygun saat, çakışma ve eşzamanlılık), REST API ve MCP sunucusu; tasarım sistemi, ortak yerleşim ve herkese açık sayfalar; randevu değiştirme; evcil hayvan fotoğrafı; randevu listesinde arama; yeni klonda veritabanı kurulum düzeltmesi; yetkilendirme entegrasyon testleri; okunabilir hata sayfası ve arayüz düzeltmeleri; geçmiş güne randevu mesajının düzeltilmesi; gerçek örneklerle REST API ve MCP belgeleri ve MCP istemci ekran görüntüsü; yeni klonla son doğrulama |
| **yaslam222** | Yalnızca Admin'e açık randevu silme (onay sayfası ile); satır içi JavaScript olaylarının `data-*` özniteliklerine taşınması; güvenlik yanıt başlıkları (middleware); MCP araçlarında iyileştirmeler ve uçtan uca MCP testleri; hekim için "Çalışma Saatlerim" sayfası; üye profili "Profilim"; güvenlik açığı bulunan NuGet paketlerinin güncellenmesi; README ekran görüntüleri; README ve ilerleme belgeleri; üç rolün elle test edilmesi |

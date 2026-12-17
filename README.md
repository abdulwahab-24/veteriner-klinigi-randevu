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

## 5. Yapay Zekâ Entegrasyonu (MCP Sunucusu)

Uygulama, `/mcp` adresinde bir **Model Context Protocol (MCP)** sunucusu sunar. MCP, yapay zekâ asistanlarının dış sistemlerdeki araçları standart bir protokolle (JSON-RPC 2.0) çağırmasını sağlar. Böylece MCP destekleyen herhangi bir yapay zekâ asistanı, kullanıcı adına uygun saatleri sorgulayabilir, aşı takvimini okuyabilir ve randevu talebi oluşturabilir.

- Projede **ücretli bir yapay zekâ API'si veya gömülü bir sohbet botu yoktur.** Uygulama yalnızca araçları sunar; dil modelini, kullanıcının kendi seçtiği MCP istemcisi çalıştırır.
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
| `randevu_olustur` | **Yazma** | `hayvan_adi`, `hizmet`, `hekim_id`, `baslangic` (yyyy-MM-ddTHH:mm), isteğe bağlı `notlar` | `Bekliyor` durumunda randevu talebi oluşturur ve veritabanına kaydeder. Hekim onaylayınca kesinleşir. |

Okuma araçları MCP'de `readOnlyHint` ile işaretlidir; böylece istemci yazma işleminden önce kullanıcıdan onay isteyebilir. Hatalı istekler (yanlış tarih biçimi, dolu saat, bulunamayan hayvan, yetkisiz işlem) Türkçe açıklamalı MCP hata sonucu (`isError: true`) olarak döner; asistan bu mesajı kullanıcıya aktarabilir.

### Örnek kullanım akışı

Kullanıcı asistana *"Pamuk için 21 Aralık'ta İlker Hekim'den genel muayene randevusu al"* dediğinde asistan araçları şu sırayla çağırır:

1. `uygun_saatler` → `{"hizmet": "Genel Muayene", "tarih": "2026-12-21", "hekim": "ilker", "hayvan_adi": "Pamuk"}`
2. Kullanıcıya boş saatleri sunar, kullanıcı 10:00'ı seçer.
3. `randevu_olustur` → `{"hayvan_adi": "Pamuk", "hizmet": "Genel Muayene", "hekim_id": 1, "baslangic": "2026-12-21T10:00"}`

Örnek yanıt:

```json
{"id":1,"petId":1,"petName":"Pamuk","veterinarianId":1,"veterinarianName":"İlker Hekim","serviceName":"Genel Muayene",
 "price":750.00,"start":"2026-12-21T10:00:00","end":"2026-12-21T10:30:00","status":"Pending","statusText":"Bekliyor","statusReason":null}
```

Aynı saat ikinci kez istenirse: `isError: true` — *"Bu saat aralığında hekimin başka bir randevusu var."*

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
| **abdulwahab-24** (Abdulwahab) | Proje iskeleti ve ilk README; EF Core modeli, ilk migration ve yerel Türkiye saati; başlangıç verisi, kimlik doğrulama, sahip/evcil hayvan/hekim/hizmet/uzmanlık/çalışma saati/aşı yönetimi; randevu sistemi (uygun saat, çakışma ve eşzamanlılık), REST API ve MCP sunucusu; tasarım sistemi, ortak yerleşim ve herkese açık sayfalar; randevu değiştirme; evcil hayvan fotoğrafı; randevu listesinde arama; yeni klonda veritabanı kurulum düzeltmesi; yetkilendirme entegrasyon testleri |
| **yaslam222** | Yalnızca Admin'e açık randevu silme (onay sayfası ile); satır içi JavaScript olaylarının `data-*` özniteliklerine taşınması; güvenlik yanıt başlıkları (middleware); MCP araçlarında iyileştirmeler ve uçtan uca MCP testleri; hekim için "Çalışma Saatlerim" sayfası; üye profili "Profilim"; güvenlik açığı bulunan NuGet paketlerinin güncellenmesi; README ekran görüntüleri; README ve ilerleme belgeleri; üç rolün elle test edilmesi |

# VetClinic yerel kabul testi

17 Aralık 2026 tarihinde temiz `main` dalında, `2fbb6564854460df8f00ac4f0ad9e2cb28aeaf43` üzerinde başlandı. Yerel iki commit `ad542c6` ve `2fbb656` idi. Aşağıdaki sonuçlar yerel değişiklikleri içerir.

## Başlangıç ve bitiş

SQL Server LocalDB üzerindeki **VetClinicDb** için başlangıç ve temizlik sonrası satır sayıları eşleşti.

| Tablolar | Her tablodaki satır sayısı |
|---|---:|
| AspNetUsers, AspNetUserRoles, VeterinarianServices | 8 |
| AspNetRoles, Veterinarians | 3 |
| AspNetRoleClaims, AspNetUserClaims, AspNetUserLogins, AspNetUserTokens | 0 |
| Owners, Pets, Appointments | 4 |
| Services, Specialties, VeterinarianSpecialties | 5 |
| ClinicWorkingHours | 7 |
| VeterinarianAvailabilities | 11 |
| ExaminationRecords, Vaccinations, VeterinarianTimeOffs | 0 |
| McpAccessTokens | 2 |
| __EFMigrationsHistory | 1 |

Önceki kabul klasöründe 11 görüntü bulundu. Hesap dosyasındaki iki kabul üyesinden yalnızca birinin adresi veritabanındaki kullanıcı adıyla eşleşiyordu. Önceki veriler korundu. 21 Aralık tarihli 1–4 numaralı randevuların süreleri sırasıyla 30, 30, 120 ve 60 dakika, durumları onaylı, reddedildi, onaylı ve bekliyor olarak kaldı.

22 birincil anahtar, 27 etkin ve güvenilir yabancı anahtar, 102 boş bırakılamayan kolon bulundu. DBCC CHECKCONSTRAINTS ihlal bildirmedi. Yinelenen normalize e-posta ve aynı hekim veya hayvan için çakışan randevu bulunmadı. EF modeli ile kayıtlı tek migration `20261207233551_InitialCreate` uyumlu.

## Tarayıcı ve HTTP

Chromium ile 1400 ve 390 piksel genişlikte oturumlar açıldı. Form isteklerinde gerçek oturum çerezleri ve doğrulama alanları kullanıldı. Kontrollerin bir kısmı tarayıcı oturumundan doğrudan HTTP istekleriyle yapıldı. Her formun her iki genişlikte tüm olasılıkları denenmedi.

| Alan | Gözlem |
|---|---|
| Hekimler | Üç demo hekimi giriş yaptı. Listeler 1, 3 ve 0 randevu gösterdi. Yazma işlemleri yeni hekimle denendi. Başka hekimin onay isteği 404 döndürdü. |
| Çalışma saatleri | Hekim kendi saat ve iznini ekledi ve sildi. Yinelenen gönderimler ikinci kayıt oluşturmadı. Başkasının takvimine yazma erişim engeliyle sonuçlandı. Randevu bulunan aralık silinemedi. |
| Klinik | Açılışın kapanıştan geç olması tarayıcıda engellendi. Randevuyu dışarıda bırakan saat sunucuda reddedildi. Cumartesi kapanışı 14.15 olarak kaydedilip 14.00 değerine geri getirildi. |
| Yönetim | Hizmet, uzmanlık, sahip ve hekim ekleme, okuma, düzenleme ve silme denendi. Yönetici ve ilgili hekim ayrı randevuları onayladı ve reddetti. |
| Üye | Kayıt, giriş, profil adresi, iki hayvan, fotoğraf yükleme ve kaldırma, düzenleme, silme, aşı geçmişi ve sonraki doz doğrulandı. Başka üyenin hayvan ve randevu detayları 404 döndürdü. |
| Randevu | MVC kaydı 11, REST kayıtları 6–10, MCP kayıtları 5 ve 12 oluşturuldu. Üye 9'u iptal etti, 10'u 16.00'dan 09.30'a aldı. İzin sırasında ve aynı hayvanın farklı hekimle çakışan randevusu reddedildi. |
| Muayene | Yalnızca geçici 5 numaralı kayıt SQL ile 14 Aralık'a taşındı. Hekim muayeneyi yazınca durum Completed oldu. Günlük raporda 1 muayene ve 750 TL görüldü. |

## Gerçek REST ve MCP örnekleri

Geçici kimlikler temizlikten önceki yanıtlara aittir. Yanıtlar ilgili alanlarla kısaltıldı.

```http
POST /api/appointments
Content-Type: application/json

{"petId":6,"serviceId":1,"veterinarianId":5,"start":"2026-12-28T12:00"}
```

Yetkili üye oturumunda HTTP 201 alındı. Yetkilendirme başlığı belgeye eklenmedi.

```json
{"id":6,"status":"Pending","start":"2026-12-28T12:00:00","end":"2026-12-28T12:30:00"}
```

Boş istek 400, anahtarsız hayvan listesi 401, üyenin gelir raporu 403, başka üyeye ait hayvan 404, yetkili liste 200 döndürdü. Randevu ve rapor sorgularında üst tarih sınırı, raporda ayrıca alt tarih sınırı ile alınan üç 500 hatası düzeltildi. Aynı sorgular 200 döndürdü.

MCP üzerinde 2025-06-18 protokolüyle initialize, notifications/initialized, tools/list ve tools/call çalıştırıldı. Anahtarsız istek 401 döndürdü. Dört aracın zorunlu alanları README tablosuyla eşleşti.

- `uygun_saatler` 09.00–09.30 aralığını gösterdi, 11.00–12.00 iznini dışarıda bıraktı.
- `asi_takvimi` 1 Aralık uygulamasını ve 1 Ocak 2027 sonraki dozu döndürdü. Düzenlenen aşı adı yeniden okunabildi.
- `randevu_olustur` 5 numaralı randevuyu oluşturdu. REST üzerinden Pending durumu ve SQL üzerinden kalıcılık doğrulandı. 09.15 çakışması ve başka üyenin hayvanı için isError true döndü.
- `randevularim` oluşturulan kaydı gösterdi. Geçmişe alınan muayene, yaklaşan randevu listesine girmedi.

Geçici veriler silindi. Kimlik sayaçları geri alınmadı. Gerçek MCP Inspector görselinin teslim kontrolü Abdulwahab'a aittir.

## Kalan kontroller

Öğrenci numaraları, ad soyad ve ders grubu için doğrulanmış bilgiler bekleniyor. Son derlemede uyarı veya hata yoktu. Listelenen 215 testin 42 model ve güvenlik testi geçti. Kalan 173 test çalıştırılmadı. Tam xUnit paketi yeni LocalDB veritabanları oluşturup sonunda silen TestDatabase kullanıyor. Veritabanı silme yasağı nedeniyle bu paket için tam çalıştırma sonucu yoktur.

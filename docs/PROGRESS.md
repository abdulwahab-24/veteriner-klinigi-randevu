# Geliştirme İlerlemesi

Ödev koşulu: en az 10 farklı günde en az 10 commit. Kesin commit tarihleri ve hash değerleri için `git log` esas alınır.

| Tarih | Yapılan İş |
|-------|------------|
| 2026-12-08 | Proje iskeleti, EF Core modeli ve ilk migration; yerel Türkiye saati |
| 2026-12-08 | Başlangıç verisi ve Admin hesabı, kayıt/giriş, rol tabanlı menü ve paneller; sahip, evcil hayvan, hekim, hizmet, uzmanlık, çalışma saati ve aşı yönetimi |
| 2026-12-09 | Randevu sistemi (uygun saatler, çakışma ve eşzamanlılık kontrolü, onay akışı), muayene kayıtları, REST API, erişim anahtarları, MCP sunucusu |
| 2026-12-13 | Yapay zekâ entegrasyonu: MCP araçlarında düzeltmeler (hayvana göre uygun saat, Türkçe hekim filtresi, boş girdi kontrolü), uçtan uca MCP testleri, README belgeleri |
| 2026-12-14 | Veritabanı doğrulaması (Abdulwahab): geçici, ayrı bir LocalDB veritabanı migration ile sıfırdan oluşturuldu; başlangıç verisi (3 rol, Admin hesabı, 5 uzmanlık alanı, 5 hizmet, 7 günlük çalışma saati) oluştu ve uygulama yeniden başlatıldığında kopya kayıt oluşmadı; `user-secrets` ile Admin girişi başarılı; `dotnet ef migrations has-pending-model-changes`: model ile migration uyumlu. Yeni klonda README adımları `dotnet ef database update` sırasında NETSDK1004 hatası verdiği için README'ye `dotnet restore` adımı eklendi; düzeltmeden sonra kurulum yeni klonda baştan sona çalıştı. Geliştirme veritabanına dokunulmadı. |
| 2026-12-15 | Yetkilendirme entegrasyon testleri (Abdulwahab): `tests/VetClinic.Tests/Integration/` altında 59 yeni test. Uygulama `WebApplicationFactory` ile geçici bir LocalDB veritabanında gerçek haliyle çalıştırılır; Admin, iki üye ve iki hekim gerçek giriş formundan (anti-forgery token ile) oturum açar ve sayfalar HTTP üzerinden çağrılır. Kapsam: oturumsuz kullanıcı giriş sayfasına yönlendirilir; yalnızca Admin, yalnızca Hekim ve Üye/Admin sayfalarında yetkisiz rol "Erişim engellendi" sayfasına gider; bir üye adres çubuğunda veya formda id değiştirerek başka üyenin hayvanını, randevusunu, muayene kaydını göremez, değiştiremez, iptal edemez, onun hayvanına randevu alamaz (404, veritabanı değişmez); listeler ve aramalar yalnızca kullanıcının kendi kayıtlarını gösterir; hekim başka hekimin hastasını, randevusunu, muayene ve aşı kaydını göremez/değiştiremez; başka kullanıcının erişim anahtarı iptal edilemez. REST API: anahtarsız veya geçersiz anahtarla 401, oturum çerezi kabul edilmez, başka üyenin kaydı 404, raporlar yalnızca Admin (diğerleri 403), iptal edilen anahtar reddedilir. Testlerde yetki hatası bulunmadı; uygulama kodu değiştirilmedi. Tüm test paketi: 170 test başarılı. |
| 2026-12-16 | Üye profili "Profilim" (yaslam222): üye kendi ad, soyad, telefon ve adres bilgisini görür ve günceller; e-posta giriş adı olduğu için yalnızca gösterilir. Profil her zaman oturumdaki kullanıcıdan alınır; adresteki veya formdaki id, e-posta ve aktiflik değerleri dikkate alınmaz. Doğrulama kuralları Admin'in hayvan sahibi formuyla aynıdır (sunucu ve istemci tarafı); güncellemede hesabın ad ve telefonu da eşitlenir. Admin ve hekim "Erişim engellendi" sayfasına, oturumsuz kullanıcı giriş sayfasına yönlendirilir; menüde yalnızca üyelere "Profilim" bağlantısı eklendi. 9 yeni entegrasyon testi (`MemberProfileTests`). Tüm test paketi: 180 test başarılı. |
| 2026-12-17 | Güvenlik paketi güncellemesi (yaslam222): `dotnet list package --vulnerable --include-transitive` iki uyarı verdi: `Microsoft.AspNetCore.Identity.EntityFrameworkCore` 10.0.15 (orta, GHSA-47j5-f64q-w7xc) ve testlerde dolaylı gelen `Microsoft.Extensions.Identity.Core` 10.0.15 (yüksek, GHSA-fq9x-gv3c-8fxr). Düzeltilmiş 10.0.16 yamasına geçildi: Identity.EntityFrameworkCore, aynı yama düzeyinde EF Core (`SqlServer`, `Design`) ve testlerde `Mvc.Testing`. Güvenlikle ilgisi olmayan paketler (test SDK, xunit runner) değiştirilmedi. Sonuç: güvenlik açığı bulunan paket yok; `dotnet build --no-incremental` 0 uyarı, 0 hata (önce 8 uyarı); migration ile model uyumlu; 203 test başarılı. README'deki `dotnet-ef` sürümü 10.0.16 yapıldı. Not: bilgisayardaki ASP.NET Core çalışma zamanı 10.0.8; çalışma zamanının da güncellenmesi için SDK 10.0.405 kurulumu ayrıca onay gerektirir. |

## Durum

| Bölüm | Durum |
|-------|-------|
| Veritabanı modeli, migration, başlangıç verisi | Tamamlandı |
| Kimlik doğrulama ve yetkilendirme (Admin, Hekim, Üye) | Tamamlandı |
| Sahip, evcil hayvan, hekim, hizmet, uzmanlık, çalışma saatleri | Tamamlandı |
| Aşı ve muayene kayıtları | Tamamlandı |
| Randevu sistemi ve onay akışı | Tamamlandı |
| REST API | Tamamlandı |
| MCP sunucusu | Tamamlandı |
| README ekran görüntüleri | Bekliyor |
| Güvenlik açığı bulunan paketler | Tamamlandı |

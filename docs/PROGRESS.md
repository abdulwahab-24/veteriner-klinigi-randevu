# Geliştirme İlerlemesi

Ödev koşulu: en az 10 farklı günde en az 10 commit. Kesin commit tarihleri ve hash değerleri için `git log` esas alınır.

| Tarih | Yapılan İş |
|-------|------------|
| 2026-12-08 | Proje iskeleti, EF Core modeli ve ilk migration; yerel Türkiye saati |
| 2026-12-08 | Başlangıç verisi ve Admin hesabı, kayıt/giriş, rol tabanlı menü ve paneller; sahip, evcil hayvan, hekim, hizmet, uzmanlık, çalışma saati ve aşı yönetimi |
| 2026-12-09 | Randevu sistemi (uygun saatler, çakışma ve eşzamanlılık kontrolü, onay akışı), muayene kayıtları, REST API, erişim anahtarları, MCP sunucusu |
| 2026-12-13 | Yapay zekâ entegrasyonu: MCP araçlarında düzeltmeler (hayvana göre uygun saat, Türkçe hekim filtresi, boş girdi kontrolü), uçtan uca MCP testleri, README belgeleri |
| 2026-12-14 | Veritabanı doğrulaması (Abdulwahab): geçici, ayrı bir LocalDB veritabanı migration ile sıfırdan oluşturuldu; başlangıç verisi (3 rol, Admin hesabı, 5 uzmanlık alanı, 5 hizmet, 7 günlük çalışma saati) oluştu ve uygulama yeniden başlatıldığında kopya kayıt oluşmadı; `user-secrets` ile Admin girişi başarılı; `dotnet ef migrations has-pending-model-changes`: model ile migration uyumlu. Yeni klonda README adımları `dotnet ef database update` sırasında NETSDK1004 hatası verdiği için README'ye `dotnet restore` adımı eklendi; düzeltmeden sonra kurulum yeni klonda baştan sona çalıştı. Geliştirme veritabanına dokunulmadı. |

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

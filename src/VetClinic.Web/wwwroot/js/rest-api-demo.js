(() => {
    const tokenInput = document.getElementById('apiToken');
    if (!tokenInput) return;
    const connectButton = document.getElementById('connectApi');
    const connectionStatus = document.getElementById('connectionStatus');
    const serviceSelect = document.getElementById('serviceSelect');
    const petSelect = document.getElementById('petSelect');
    const buttons = [...document.querySelectorAll('[data-execute]')];
    let connectedToken = '';
    async function request(path, token = connectedToken) {
        const response = await fetch(path, { method: 'GET', headers: { Accept: 'application/json', Authorization: `Bearer ${token}` }, credentials: 'same-origin' });
        const text = await response.text(); let body;
        try { body = text ? JSON.parse(text) : null; } catch { body = { detail: text || 'Sunucudan JSON yanıtı alınamadı.' }; }
        return { response, body };
    }
    function setOptions(select, items, prompt) {
        select.replaceChildren(new Option(items.length ? prompt : 'Kayıt bulunamadı', ''));
        for (const item of items) select.add(new Option(item.label, String(item.id)));
        select.disabled = items.length === 0;
    }
    connectButton.addEventListener('click', async () => {
        const token = tokenInput.value.trim(); connectedToken = '';
        buttons.forEach(button => button.disabled = true); serviceSelect.disabled = true; petSelect.disabled = true;
        if (!token) { connectionStatus.textContent = 'API anahtarı girin.'; return; }
        connectButton.disabled = true; connectionStatus.textContent = 'Kimlik doğrulaması ve gerçek kataloglar yükleniyor…';
        try {
            const [vets, services, pets] = await Promise.all([request('/api/veterinarians', token), request('/api/services', token), request('/api/pets', token)]);
            const failed = [vets, services, pets].find(result => !result.response.ok);
            if (failed) { connectionStatus.textContent = `Bağlantı kurulamadı (HTTP ${failed.response.status}): ${failed.body?.detail || failed.body?.title || 'API isteği başarısız.'}`; return; }
            connectedToken = token;
            setOptions(serviceSelect, services.body.map(s => ({ id: s.id, label: `${s.name} — ${s.durationMinutes} dk` })), 'Hizmet seçin');
            setOptions(petSelect, pets.body.map(p => ({ id: p.id, label: `${p.name} (${p.species})` })), 'Evcil hayvan seçin');
            buttons.forEach(button => button.disabled = false);
            connectionStatus.textContent = `Bağlantı başarılı. Veteriner: ${vets.body.length}, hizmet: ${services.body.length}, yetkili evcil hayvan: ${pets.body.length}. Ciro raporu Admin rolü gerektirir.`;
        } catch { connectionStatus.textContent = 'Ağa erişilemedi. Uygulamanın çalıştığını kontrol edin.'; }
        finally { connectButton.disabled = false; }
    });
    function showError(kind, message) { document.querySelector(`[data-summary="${kind}"]`).textContent = message; }
    async function execute(kind, button) {
        let path;
        if (kind === 'veterinarians') path = '/api/veterinarians';
        if (kind === 'availability') {
            const serviceId = serviceSelect.value, date = document.getElementById('availabilityDate').value;
            if (!serviceId || !date) return showError(kind, 'Tarih ve hizmet seçin.');
            path = `/api/availability?serviceId=${encodeURIComponent(serviceId)}&date=${encodeURIComponent(date)}`;
        }
        if (kind === 'vaccinations') {
            const petId = petSelect.value; if (!petId) return showError(kind, 'Bir evcil hayvan seçin.');
            path = `/api/pets/${encodeURIComponent(petId)}/vaccinations`;
        }
        if (kind === 'revenue') {
            const from = document.getElementById('reportFrom').value, to = document.getElementById('reportTo').value;
            if (!from || !to) return showError(kind, 'Başlangıç ve bitiş tarihlerini seçin.');
            path = `/api/reports/revenue-by-service?from=${encodeURIComponent(from)}&to=${encodeURIComponent(to)}`;
        }
        button.disabled = true;
        const summary = document.querySelector(`[data-summary="${kind}"]`), output = document.querySelector(`[data-json="${kind}"]`);
        summary.textContent = 'Gerçek API isteği gönderiliyor…';
        try {
            const { response, body } = await request(path);
            const count = Array.isArray(body) ? `${body.length} kayıt${body.length === 0 ? ' · Sonuç bulunamadı' : ''}`
                : kind === 'vaccinations' ? `geçmiş ${body?.history?.length ?? 0}, yaklaşan ${body?.upcoming?.length ?? 0}, gecikmiş ${body?.overdue?.length ?? 0}`
                : kind === 'revenue' ? `${body?.services?.length ?? 0} hizmet grubu` : 'yanıt';
            summary.textContent = `HTTP ${response.status} ${response.statusText} · ${count}`;
            output.textContent = JSON.stringify(body, null, 2) || '(boş yanıt)';
        } catch { showError(kind, 'API isteği sırasında ağ hatası oluştu.'); }
        finally { button.disabled = false; }
    }
    buttons.forEach(button => button.addEventListener('click', () => execute(button.dataset.execute, button)));
})();

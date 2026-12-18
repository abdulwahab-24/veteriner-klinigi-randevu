(() => {
    const root = document.querySelector('#vc-ai');
    const get = id => root.querySelector('#ai-' + id);
    const panel = get('panel'), input = get('input'), log = get('log'), feed = get('feed');
    let chat = crypto.randomUUID(), busy = false, ready = false;

    function add(parent, tag, text, cls = '') {
        const el = document.createElement(tag);
        el.className = cls;
        el.textContent = text;
        el.dir = 'auto';
        parent.append(el);
        return el;
    }
    function availability(ok) {
        ready = ok;
        get('status').textContent = ok ? 'Çevrimiçi · Yerel model' : 'Asistan çevrimdışı · Yeniden açarak deneyin';
        get('status').classList.toggle('ready', ok);
        toggle(busy);
    }
    function toggle(value) {
        busy = value;
        get('typing').hidden = !busy;
        get('clear').disabled = busy;
        get('compose').querySelector('button').disabled = busy || !ready;
        input.disabled = busy || !ready;
        get('ideas').querySelectorAll('button').forEach(b => b.disabled = busy || !ready);
    }
    function button(parent, label, action, key, cls) {
        const el = add(parent, 'button', label, cls);
        el.type = 'button';
        el.onclick = () => send(action, null, key);
    }
    function render(data) {
        const item = add(log, 'article', '');
        add(item, 'p', data.text);
        const groups = new Map();
        for (const card of data.cards || []) {
            if (card.choice) {
                if (!groups.has(card.title)) {
                    add(item, 'strong', card.title);
                    groups.set(card.title, add(item, 'div', '', 'ai-slots'));
                }
                button(groups.get(card.title), card.detail, 'select', card.choice);
            } else {
                add(item, 'strong', card.title);
                add(item, 'p', card.detail);
            }
        }
        if (data.confirmation) {
            button(item, 'Talebi onayla', 'confirm', data.confirmation, 'ai-yes');
            button(item, 'Vazgeç', 'cancel');
        }
        feed.scrollTop += item.getBoundingClientRect().top - feed.getBoundingClientRect().top - 12;
    }
    async function send(action, message, key) {
        if (busy || (action === 'message' && (!message || !ready))) return;
        toggle(true);
        log.querySelectorAll('button').forEach(b => b.disabled = true);
        get('ideas').hidden = true;
        if (message) {
            add(log, 'p', message, 'ai-me');
            input.value = '';
        }
        feed.scrollTop = feed.scrollHeight;
        try {
            const res = await fetch(root.dataset.send, {
                method: 'POST', redirect: 'error', cache: 'no-store',
                headers: { 'Content-Type': 'application/json',
                    RequestVerificationToken: root.querySelector('[name=__RequestVerificationToken]').value },
                body: JSON.stringify({ chat, action, message, key }),
                signal: AbortSignal.timeout(95000)
            });
            if (res.status === 429) {
                render({ text: 'Çok sayıda istek gönderdiniz. Bir dakika bekleyin.' });
                return;
            }
            const data = await res.json();
            if (res.status === 503) availability(false);
            if (!res.ok && !data.text) throw new Error();
            if (action === 'clear' && res.ok) {
                log.replaceChildren();
                chat = crypto.randomUUID();
                get('ideas').hidden = false;
            } else render(data);
        } catch {
            render({ text: action === 'confirm' ? 'Sonuç belirsiz. Tekrar denemeden önce Randevularım sayfasını kontrol edin.' :
                'Bağlantı kurulamadı. Oturumunuzu kontrol edip yeniden deneyin.' });
        } finally {
            toggle(false);
            if (panel.open) input.focus({ preventScroll: true });
        }
    }
    get('launch').onclick = async () => {
        get('launch').setAttribute('aria-expanded', 'true');
        toggle(busy);
        panel.showModal();
        try {
            const res = await fetch(root.dataset.status, { cache: 'no-store', redirect: 'error' });
            availability(res.ok && (await res.json()).ready);
            if (panel.open) input.focus({ preventScroll: true });
        } catch { availability(false); }
    };
    function close() {
        panel.classList.add('closing');
        setTimeout(() => {
            panel.close();
            panel.classList.remove('closing');
            get('launch').setAttribute('aria-expanded', 'false');
            get('launch').focus({ preventScroll: true });
        }, 155);
    }
    get('close').onclick = close;
    panel.oncancel = e => { e.preventDefault(); close(); };
    get('clear').onclick = () => send('clear');
    get('ideas').querySelectorAll('button').forEach(b => b.onclick = () => send('message', b.textContent.trim()));
    get('compose').onsubmit = e => { e.preventDefault(); send('message', input.value.trim()); };
    input.onkeydown = e => {
        if (e.key === 'Enter' && !e.shiftKey && !e.isComposing) {
            e.preventDefault();
            get('compose').requestSubmit();
        }
    };
    window.addEventListener('pagehide', () => {
        log.replaceChildren();
        input.value = '';
        chat = crypto.randomUUID();
        get('ideas').hidden = false;
    });
})();

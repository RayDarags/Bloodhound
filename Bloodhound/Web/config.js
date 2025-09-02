// Web/config.js
(function () {
  const $ = (id) => document.getElementById(id);
  const setVal = (id, v) => { const el = $(id); if (el) el.value = v ?? ''; };
  const setPh  = (id, v) => { const el = $(id); if (el) el.placeholder = v ?? ''; };
  const status = (msg) => { const el = $('bh-status'); if (el) el.textContent = msg || ''; };

  // Grab Jellyfin auth token in a tolerant way
  function getToken() {
    try {
      if (window.ApiClient) {
        if (ApiClient.accessToken) return ApiClient.accessToken;
        if (ApiClient._accessToken) return ApiClient._accessToken;
        if (ApiClient.getCurrentApiClient && ApiClient.getCurrentApiClient().accessToken) {
          return ApiClient.getCurrentApiClient().accessToken;
        }
      }
    } catch {}
    return null;
  }

  function commonHeaders() {
    const t = getToken();
    const h = { 'Accept': 'application/json' };
    if (t) {
      // Some builds accept either name; include both to be safe
      h['X-Emby-Token'] = t;
      h['X-MediaBrowser-Token'] = t;
    }
    return h;
  }

  async function j(url, opt) {
    const r = await fetch(url, Object.assign({
      credentials: 'include',
      headers: commonHeaders()
    }, opt || {}));
    if (!r.ok) {
      const msg = await r.text().catch(() => r.statusText);
      throw new Error(msg || `HTTP ${r.status}`);
    }
    const ct = r.headers.get('content-type') || '';
    return ct.includes('application/json') ? r.json() : r.text();
  }

  async function prefill() {
    try {
      status('Loading…');
      // cache-bust in case the dashboard cached responses
      const c = await j('/Bloodhound/config?ts=' + Date.now());

      if (c.hasConfig) {
        // Fill inputs with real values
        setVal('bh-url',  c.radarrUrl || '');
        setVal('bh-key',  c.radarrApiKey || '');
        setVal('bh-prof', c.defaultQualityProfileId ?? '');
        setVal('bh-root', c.rootFolderPath || '');
        setVal('bh-tags', (c.defaultTags || []).join(', '));

        // Clear placeholders so you only see real values
        setPh('bh-url',''); setPh('bh-key',''); setPh('bh-prof','');
        setPh('bh-root',''); setPh('bh-tags','');
      } else {
        // No saved config yet → show helpful examples as placeholders
        setVal('bh-url','');  setPh('bh-url','http://localhost:7878');
        setVal('bh-key','');  setPh('bh-key','paste API key');
        setVal('bh-prof',''); setPh('bh-prof','1');
        setVal('bh-root',''); setPh('bh-root','D:\\Media\\Movies');
        setVal('bh-tags',''); setPh('bh-tags','requested-via-jellyfin');
      }

      status('');
    } catch (e) {
      const msg = (e && e.message) ? e.message : String(e);
      // Common: not logged in or no token → 401/403 from controller
      if (/401|403/.test(msg)) {
        status('You must be logged in to view settings.');
      } else {
        status('Failed to load config: ' + msg);
      }
    }
  }

  async function saveJson(ev) {
    if (ev) ev.preventDefault();
    status('Saving…');

    const body = {
      radarrUrl: $('bh-url')?.value.trim() || '',
      radarrApiKey: $('bh-key')?.value.trim() || '',
      defaultQualityProfileId: Number($('bh-prof')?.value) || null,
      rootFolderPath: $('bh-root')?.value.trim() || '',
      defaultTags: ($('bh-tags')?.value || '')
        .split(',')
        .map(s => s.trim())
        .filter(Boolean)
    };

    try {
      await j('/Bloodhound/config', {
        method: 'POST',
        headers: Object.assign({ 'Content-Type': 'application/json' }, commonHeaders()),
        body: JSON.stringify(body)
      });
      // Back to Plugins page
      window.location.href = '/web/index.html#/dashboard/plugins';
    } catch (e) {
      status('Save failed: ' + (e.message || e));
    }
  }

  async function testRadarr() {
    const badge = $('bh-test-badge'); const btn = $('bh-test');
    if (!badge || !btn) return;
    btn.disabled = true;
    badge.textContent = 'Testing…';
    badge.style.background = '#757575';
    try {
      // Simple, safe test: GET profiles via our controller
      const res = await j('/Bloodhound/profiles');
      const ok = Array.isArray(res);
      badge.textContent = ok ? 'Connected' : 'Failed';
      badge.style.background = ok ? '#2e7d32' : '#c62828';
    } catch (e) {
      badge.textContent = 'Failed';
      badge.style.background = '#c62828';
    } finally {
      btn.disabled = false;
    }
  }

  function wire() {
    // Prevent the plain form POST if your HTML has a <form>
    const form = $('bh-form');
    if (form) form.addEventListener('submit', (e) => { e.preventDefault(); saveJson(); });

    const saveBtn = $('bh-save');
    if (saveBtn) saveBtn.addEventListener('click', saveJson);

    const testBtn = $('bh-test');
    if (testBtn) testBtn.addEventListener('click', (e) => { e.preventDefault(); testRadarr(); });

    prefill();
  }

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', wire);
  } else {
    wire();
  }
})();

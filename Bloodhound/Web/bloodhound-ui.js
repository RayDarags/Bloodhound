// Web/bloodhound-ui.js
(function () {
  const pageSelector = '#bloodhoundUiPage';
  let wired = false;

  // ---------- tiny helpers ----------
  function $(id) { return document.getElementById(id); }
  function setStatus(msg) { const el = $('bh-status'); if (el) el.textContent = msg || ''; }
  function log(...a) { try { console.debug('[Bloodhound UI]', ...a); } catch {} }

  // Jellyfin ApiClient (injects auth token). We’ll still add headers ourselves.
  const api = window.ApiClient || null;
  function apiBase() {
    const b = api && (api.serverAddress || api._serverAddress) || '';
    return (b || '').replace(/\/+$/, '');
  }
  function apiToken() {
    return api && (api.accessToken || api._accessToken) || null;
  }
  function buildUrl(path) { return apiBase() + '/' + path.replace(/^\//, ''); }

  async function jfGet(path) {
    const url = buildUrl(path);
    const headers = {};
    const token = apiToken();
    if (token) headers['X-Emby-Token'] = token;
    const r = await fetch(url, { headers, credentials:'include' });
    if (!r.ok) throw new Error(await r.text().catch(()=>r.statusText));
    return r.json();
  }
  async function jfPost(path, body) {
    const url = buildUrl(path);
    const headers = { 'Content-Type':'application/json' };
    const token = apiToken();
    if (token) headers['X-Emby-Token'] = token;
    const r = await fetch(url, { method:'POST', headers, credentials:'include', body: JSON.stringify(body||{}) });
    if (!r.ok) throw new Error(await r.text().catch(()=>r.statusText));
    return r.json();
  }

  // ---------- state ----------
  let profiles = [];
  let rootFolders = [];
  let defaults = { profileId: null, rootFolderPath: null };

  // ---------- UI builders ----------
  function posterOf(it) {
    if (it.remotePoster) return it.remotePoster;
    if (Array.isArray(it.images) && it.images.length && it.images[0].url) return it.images[0].url;
    return '';
  }
  function esc(s){ return String(s??'').replace(/[&<>"']/g, c=>({ '&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;' }[c])); }
  function cardHtml(it, exists) {
    const year = it.year ? ` (${it.year})` : '';
    const tmdb = it.tmdbId || '';
    const badge = exists ? `<span class="bh-chip">Already in Radarr</span>` : '';
    const btn   = exists ? '' : `<button is="emby-button" class="raised" data-add="${tmdb}">Add</button>`;
    const ov    = it.overview ? `<div class="bh-muted" style="margin-top:6px;max-height:4.2em;overflow:hidden;">${esc(it.overview)}</div>` : '';
    return `
      <div class="bh-card">
        <img class="bh-poster" src="${posterOf(it)}" onerror="this.style.display='none'">
        <div style="flex:1">
          <div class="bh-title">${esc(it.title || 'Unknown')}${year}</div>
          <div class="bh-muted">TMDb: ${tmdb}</div>
          ${ov}
          <div class="bh-opts">
            ${btn} ${badge}
          </div>
        </div>
      </div>`;
  }

  function fillProfiles(list, preferredId) {
    const sel = $('bh-prof'); if (!sel) return;
    sel.innerHTML = '';
    (list || []).forEach(p => {
      const opt = document.createElement('option');
      opt.value = p.id;
      opt.textContent = p.name || ('Profile #' + p.id);
      sel.appendChild(opt);
    });
    if (preferredId != null) sel.value = String(preferredId);
  }
  function fillRootFolders(list, preferredPath) {
    const sel = $('bh-root'); if (!sel) return;
    sel.innerHTML = '';
    (list || []).forEach(rf => {
      const opt = document.createElement('option');
      opt.value = rf.path;
      opt.textContent = rf.path;
      sel.appendChild(opt);
    });
    if (preferredPath) sel.value = String(preferredPath);
  }

  // ---------- data loaders ----------
  async function loadLists() {
    try {
      setStatus('Loading Radarr options…');
      const cfg = await jfGet('Bloodhound/config');
      defaults.profileId = cfg.defaultQualityProfileId ?? null;
      defaults.rootFolderPath = cfg.rootFolderPath ?? null;

      profiles = await jfGet('Bloodhound/profiles');
      rootFolders = await jfGet('Bloodhound/rootfolders');

      fillProfiles(profiles, defaults.profileId);
      fillRootFolders(rootFolders, defaults.rootFolderPath);
      setStatus('');
    } catch (e) {
      console.error(e);
      setStatus('Failed to load Radarr options: ' + (e.message || e));
    }
  }

  async function checkExists(tmdbId) {
    try {
      const r = await jfGet('Bloodhound/exists?tmdbId=' + encodeURIComponent(tmdbId));
      return !!(r && r.exists);
    } catch {
      return false;
    }
  }

  // ---------- actions ----------
  async function doSearch() {
    const term = $('bh-term').value.trim();
    $('bh-results').innerHTML = '';
    if (!term) { setStatus('Type something to search.'); return; }

    setStatus('Searching…');
    try {
      const res = await jfGet('Bloodhound/search?term=' + encodeURIComponent(term));
      if (!res || !res.length) {
        setStatus('No matches.');
        return;
      }

      // check existence for each result in parallel
      const existsList = await Promise.all(res.map(x => checkExists(x.tmdbId || 0)));
      $('bh-results').innerHTML = res.map((it, i) => cardHtml(it, existsList[i])).join('');
      setStatus('');

      // bind Add buttons
      document.querySelectorAll('button[data-add]').forEach(btn => {
        btn.addEventListener('click', () => add(Number(btn.getAttribute('data-add') || 0)));
      });
    } catch (e) {
      console.error(e);
      setStatus('Search failed: ' + (e.message || e));
    }
  }

  async function add(tmdbId) {
    if (!tmdbId) { setStatus('Missing TMDb id.'); return; }
    const profileId = Number($('bh-prof').value || 0) || null;
    const rootFolderPath = $('bh-root').value || '';
    const searchNow = $('bh-searchnow').checked;

    setStatus('Adding…');
    try {
      await jfPost('Bloodhound/add', {
        tmdbId,
        qualityProfileId: profileId,
        rootFolderPath: rootFolderPath || null,
        tags: null,                 // Radarr expects int[] for tags; using none by default
        searchNow: !!searchNow
      });
      setStatus('Added ✔  Check Radarr queue.');
      // Re-run the search to refresh badges
      doSearch().catch(()=>{});
    } catch (e) {
      console.error(e);
      setStatus('Add failed: ' + (e.message || e));
    }
  }

  // ---------- wiring ----------
  function wire() {
    if (wired) return;
    wired = true;

    $('bh-search')?.addEventListener('click', doSearch);
    $('bh-term')?.addEventListener('keydown', e => { if (e.key === 'Enter') doSearch(); });
    $('bh-clear')?.addEventListener('click', () => {
      $('bh-term').value = '';
      $('bh-results').innerHTML = '';
      setStatus('');
      $('bh-term').focus();
    });

    loadLists();
  }

  function onViewShow() {
    log('viewshow');
    wire();
  }

  function boot() {
    const page = document.querySelector(pageSelector);
    if (!page) return setTimeout(boot, 50);
    // Jellyfin fires this when the config page becomes active
    page.addEventListener('viewshow', onViewShow, { once: true });
    // Also wire immediately, in case the event already fired
    wire();
  }

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', boot);
  } else {
    boot();
  }
})();

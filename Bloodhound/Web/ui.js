(function () {
  function $(id){ return document.getElementById(id); }

  async function j(url, opt) {
    const r = await fetch(url, Object.assign({ credentials: 'include' }, opt || {}));
    if (!r.ok) throw new Error(await r.text().catch(() => r.statusText));
    const ct = r.headers.get('content-type') || '';
    return ct.includes('application/json') ? r.json() : r.text();
  }

  function posterFrom(it){
    if (it.remotePoster) return it.remotePoster;
    if (it.images && it.images.length && it.images[0].url) return it.images[0].url;
    return '';
  }

  function resultCard(it){
    const year = it.year ? ' (' + it.year + ')' : '';
    const tmdb = it.tmdbId || '';
    return `
      <div class="card">
        <img class="poster" src="${posterFrom(it)}" onerror="this.style.display='none'">
        <div style="flex:1">
          <div class="title">${(it.title || 'Unknown') + year}</div>
          <div class="muted">TMDb: ${tmdb}</div>
          <div style="margin-top:8px">
            <button data-add="${tmdb}">Add via Radarr</button>
          </div>
        </div>
      </div>`;
  }

  async function search(){
    const t = $('term').value.trim() || 'Big Buck Bunny';
    $('status').textContent = 'Searching…';
    $('results').innerHTML = '';
    try{
      const res = await j('/Bloodhound/search?term=' + encodeURIComponent(t));
      if (!res || !res.length){
        $('status').textContent = 'No matches.';
        return;
      }
      $('status').textContent = '';
      $('results').innerHTML = res.map(resultCard).join('');
      document.querySelectorAll('button[data-add]').forEach(btn => {
        btn.addEventListener('click', () => addTmdb(Number(btn.getAttribute('data-add'))));
      });
    }catch(e){
      $('status').textContent = 'Search failed: ' + (e.message || e);
    }
  }

  async function addTmdb(tmdbId){
    if (!tmdbId){ alert('No TMDb id on this item'); return; }
    $('status').textContent = 'Adding…';
    try{
      await j('/Bloodhound/add', {
        method:'POST',
        headers: { 'Content-Type':'application/json' },
        body: JSON.stringify({ tmdbId: tmdbId, searchNow: true })
      });
      $('status').textContent = 'Added ✔  Check Radarr queue.';
    }catch(e){
      $('status').textContent = 'Add failed: ' + (e.message || e);
    }
  }

  $('go').addEventListener('click', search);
  $('term').addEventListener('keydown', e => { if (e.key === 'Enter') search(); });

  // initial search hint
  try { $('term').focus(); } catch {}
})();

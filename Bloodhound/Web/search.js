define(['loading','apiClient','toast'], function (loading, apiClient, toast) {
  'use strict';

  async function j(url, opt) {
    const r = await apiClient.fetch(Object.assign({ url }, opt || {}));
    if (!r.ok) throw new Error(await r.text());
    return r.json();
  }

  function cardHtml(it){
    const poster = it.remotePoster
      || (it.images && it.images[0] && it.images[0].url) || '';
    const year = it.year ? ` (${it.year})` : '';
    return `
      <div style="display:flex;gap:10px;border:1px solid #ddd;border-radius:8px;padding:8px;align-items:flex-start">
        <img src="${poster}" style="width:80px;height:120px;object-fit:cover;border-radius:4px" onerror="this.style.display='none'">
        <div style="flex:1">
          <div style="font-weight:600;margin-bottom:6px">${it.title || 'Unknown'}${year}</div>
          <button is="emby-button" class="raised" data-tmdb="${it.tmdbId||''}">Add via Radarr</button>
        </div>
      </div>`;
  }

  return function(view){
    const term   = () => (view.querySelector('#bh-term').value || '').trim() || 'Big Buck Bunny';
    const msgEl  = view.querySelector('#bh-msg');
    const listEl = view.querySelector('#bh-results');

    async function run(){
      loading.show();
      msgEl.textContent = 'Searching…';
      listEl.innerHTML = '';
      try{
        const res = await j('/Bloodhound/search?term=' + encodeURIComponent(term()));
        if (!res || !res.length){ msgEl.textContent = 'No matches.'; return; }
        msgEl.textContent = '';
        listEl.innerHTML = res.map(cardHtml).join('');
        listEl.querySelectorAll('button[data-tmdb]').forEach(btn=>{
          btn.addEventListener('click', async ()=>{
            const tmdbId = Number(btn.getAttribute('data-tmdb'));
            loading.show();
            try{
              await j('/Bloodhound/add', {
                method:'POST',
                headers:{'Content-Type':'application/json'},
                body: JSON.stringify({ tmdbId, searchNow:true })
              });
              toast('Added to Radarr');
            }catch(e){ toast('Add failed: ' + (e.message||e)); }
            finally{ loading.hide(); }
          });
        });
      }catch(e){
        msgEl.textContent = 'Search failed: ' + (e.message || e);
        toast('Search failed');
      }finally{ loading.hide(); }
    }

    view.addEventListener('viewshow', ()=> { msgEl.textContent=''; listEl.innerHTML=''; });
    view.querySelector('#bh-go').addEventListener('click', run);
  };
});

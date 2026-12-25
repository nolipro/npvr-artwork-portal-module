'use strict';

(function (P) {
  const { $, esc, escAttr, KINDS, KIND_META, fmtBytes, fmtNum, fmtDateTime, thumbUrl, toast, confirmDialog, state, t } = P;
  const I18n = window.I18n;

  const els = {
    sessionView: $('#sessionView'), sessionMessage: $('#sessionMessage'),
    mainView: $('#mainView'), stats: $('#stats'), grid: $('#grid'), empty: $('#empty'), pager: $('#pager'),
    resultCount: $('#resultCount'), metaLine: $('#metaLine'), searchInput: $('#searchInput'), sortSelect: $('#sortSelect'),
    btnOpenNPVR: $('#btnOpenNPVR'), btnLogout: $('#btnLogout'), btnRefresh: $('#btnRefresh'),
    btnClearCache: $('#btnClearCache'), btnResetFilters: $('#btnResetFilters'),
    btnBackups: $('#btnBackups'), btnDiagnostics: $('#btnDiagnostics'),
    readOnlyBadge: $('#readOnlyBadge'), readOnlyNotice: $('#readOnlyNotice'),
    backupsDialog: $('#backupsDialog'), backupsList: $('#backupsList'),
    closeBackups: $('#closeBackups'), backupsClose: $('#backupsClose'),
    diagnosticsDialog: $('#diagnosticsDialog'), diagnosticsJson: $('#diagnosticsJson'),
    closeDiagnostics: $('#closeDiagnostics'), diagnosticsClose: $('#diagnosticsClose'), diagnosticsCopy: $('#diagnosticsCopy'),
  };

  const FILTERS = [
    { id: 'all', stat: 'shows', labelKey: 'filter.all' },
    { id: 'incomplete', stat: 'incomplete', labelKey: 'filter.incomplete', cls: 'chip-warn' },
    { id: 'no-poster', stat: 'missingPoster', labelKey: 'filter.noPoster', cls: 'chip-warn' },
    { id: 'suspect', stat: 'suspectShows', labelKey: 'filter.suspect', cls: 'chip-bad' },
    { id: 'no-catalog', stat: 'noCatalog', labelKey: 'filter.noCatalog', cls: 'chip-info' },
  ];

  function initialOf(title) {
    const m = String(title || '').match(/[\p{L}\p{N}]/u);
    return m ? m[0].toUpperCase() : '?';
  }

  // ---------- session NextPVR / vues ----------

  // L’authentification est celle de NextPVR : cette vue explique pourquoi
  // le portail n’est pas accessible et renvoie vers ./index.html pour
  // redéclencher la redirection de connexion NextPVR.
  function showSession(messageKey) {
    if (window.Detail && window.Detail.isOpen()) window.Detail.close();
    state.authed = false;
    els.mainView.classList.add('hidden');
    els.sessionView.classList.remove('hidden');
    els.sessionMessage.dataset.i18n = messageKey;
    els.sessionMessage.textContent = t(messageKey);
  }

  async function showApp() {
    els.sessionView.classList.add('hidden');
    els.mainView.classList.remove('hidden');
    state.authed = true;
    applyReadOnly();
    await loadStatus();
    await loadShows();
    await initTvtvBatchValidation();
    await initTvtvHtmlImport();
  }

  function applyReadOnly() {
    const ro = !!state.readOnly;
    if (els.readOnlyBadge) els.readOnlyBadge.hidden = !ro;
    if (els.readOnlyNotice) els.readOnlyNotice.hidden = !ro;
    if (els.btnClearCache) {
      els.btnClearCache.disabled = ro;
      els.btnClearCache.classList.toggle('disabled', ro);
      els.btnClearCache.title = ro ? t('readOnly.blocked') : '';
    }
  }

  // ---------- statut ----------

  async function loadStatus(refresh = false) {
    try {
      const st = await P.api(`api/status${refresh ? '?refresh=1' : ''}`);
      state.status = st;
      if (typeof st.readOnly === 'boolean') state.readOnly = st.readOnly;
      applyReadOnly();
      if (st.nextpvrUrl) {
        els.btnOpenNPVR.href = st.nextpvrUrl;
        els.btnOpenNPVR.hidden = false;
      } else {
        els.btnOpenNPVR.removeAttribute('href');
        els.btnOpenNPVR.hidden = true;
      }
      if (st.stats) state.stats = st.stats;
      renderMeta();
      if (st.error) toast(st.error, 'warn');
    } catch (e) {
      if (state.authed) toast(e.message, 'error');
    }
    renderMeta();
  }

  // ---------- liste ----------

  let showsSeq = 0;

  async function loadShows(opts = {}) {
    const my = ++showsSeq;
    els.grid.classList.add('loading');
    const params = new URLSearchParams({ q: state.q, filter: state.filter, sort: state.sort, page: String(state.page) });
    if (opts.refresh) params.set('refresh', '1');
    try {
      const data = await P.api(`api/shows?${params.toString()}`);
      if (my !== showsSeq) return;
      state.items = data.items;
      state.stats = data.stats;
      state.total = data.total;
      state.pages = data.pages;
      state.page = data.page;
      renderStats();
      renderGrid();
      renderPager();
      renderMeta();
    } catch (e) {
      if (my !== showsSeq) return;
      if (state.authed) toast(e.message, 'error');
    } finally {
      if (my === showsSeq) els.grid.classList.remove('loading');
    }
  }

  function renderStats() {
    const s = state.stats || {};
    els.stats.innerHTML = FILTERS.map((f) => {
      const active = state.filter === f.id;
      return `<button type="button" class="chip ${f.cls || ''} ${active ? 'active' : ''}" data-filter="${f.id}" aria-pressed="${active}">
        <span>${esc(t(f.labelKey))}</span><span class="num">${fmtNum(s[f.stat] || 0)}</span>
      </button>`;
    }).join('');
  }

  function cardHtml(s) {
    const missingMain = s.missing.filter((k) => k !== 'banner');
    const flags = [];
    if (s.suspect.length) flags.push(`<span class="flag flag-warn" title="${esc(t('app.flag.suspect'))}">!</span>`);
    if (!s.hasCatalog) flags.push(`<span class="flag flag-cat" title="${esc(t('app.flag.noCatalog'))}">cat</span>`);
    let statusTxt = 'OK';
    if (missingMain.length) statusTxt = t('app.status.missing', { n: missingMain.length });
    else if (s.suspect.length) statusTxt = t('app.status.suspect');
    else if (!s.hasCatalog) statusTxt = t('app.status.noCatalog');
    const poster = s.arts.poster;
    const posterHtml = poster
      ? `<img loading="lazy" decoding="async" src="${thumbUrl(s.base, 'poster', poster.mtimeMs)}" alt="${esc(t('app.posterAlt', { title: s.title }))}">`
      : `<div class="no-poster"><span>${esc(initialOf(s.title))}</span><small>${esc(t('app.noPoster'))}</small></div>`;
    const dots = KINDS.map((k) => {
      const a = s.arts[k];
      const cls = a ? (a.suspect ? 'dot-suspect' : 'dot-on') : 'dot-off';
      const stateTxt = a ? (a.suspect ? t('common.suspect') : t('common.present')) : t('common.missing');
      const tip = `${KIND_META[k].label}${t('common.colon')}${stateTxt}`;
      return `<span class="dot ${cls}" title="${esc(tip)}">${KIND_META[k].label[0]}</span>`;
    }).join('');
    const hasIssue = missingMain.length > 0 || s.suspect.length > 0 || !s.hasCatalog;
    return `<article class="card ${hasIssue ? 'has-issue' : ''}" data-base="${esc(s.base)}" tabindex="0" role="button" aria-label="${esc(t('app.cardAria', { title: s.title }))}">
      <div class="card-poster">${posterHtml}<div class="card-flags">${flags.join('')}</div></div>
      <div class="card-body">
        <h3 class="card-title" title="${esc(s.title)}">${esc(s.title)}</h3>
        <div class="card-dots">${dots}<span class="card-missing">${esc(statusTxt)}</span></div>
      </div>
    </article>`;
  }

  function renderGrid() {
    const total = state.total;
    els.resultCount.textContent = total ? t('app.resultCount', { n: fmtNum(total), s: total > 1 ? 's' : '' }) : '';
    if (!state.items.length) {
      els.grid.innerHTML = '';
      els.empty.classList.remove('hidden');
      return;
    }
    els.empty.classList.add('hidden');
    els.grid.innerHTML = state.items.map(cardHtml).join('');
  }

  function pageNumbers(cur, total) {
    const out = [];
    if (total <= 1) return out;
    out.push(1);
    const start = Math.max(2, cur - 1);
    const end = Math.min(total - 1, cur + 1);
    if (start > 2) out.push('…');
    for (let i = start; i <= end; i++) out.push(i);
    if (end < total - 1) out.push('…');
    if (total > 1) out.push(total);
    return out;
  }

  function renderPager() {
    if (state.pages <= 1) {
      els.pager.classList.add('hidden');
      els.pager.innerHTML = '';
      return;
    }
    const nums = pageNumbers(state.page, state.pages).map((n) => {
      if (n === '…') return '<span class="dots">…</span>';
      const active = n === state.page;
      return `<button type="button" data-page="${n}" class="${active ? 'active' : ''}" ${active ? 'aria-current="page"' : ''} aria-label="${esc(t('app.pageAria', { n }))}">${n}</button>`;
    }).join('');
    els.pager.innerHTML = `
      <button type="button" data-page="${state.page - 1}" ${state.page <= 1 ? 'disabled' : ''} aria-label="${esc(t('app.prevPageAria'))}">${esc(t('app.prevPage'))}</button>
      ${nums}
      <button type="button" data-page="${state.page + 1}" ${state.page >= state.pages ? 'disabled' : ''} aria-label="${esc(t('app.nextPageAria'))}">${esc(t('app.nextPage'))}</button>
      <div class="pager-info">${esc(t('app.pagerInfo', { page: state.page, pages: state.pages, total: fmtNum(state.total), s: state.total > 1 ? 's' : '' }))}</div>`;
    els.pager.classList.remove('hidden');
  }


 // Credits: independent of renderMeta(), which replaces the footer contents.
 const creditsButton = document.getElementById('btnPortalCredits');
 const creditsDialog = document.getElementById('portalCreditsDialog');
 if (creditsButton && creditsDialog) {
   const creditsClose = document.getElementById('closePortalCredits');
   const creditsDesc = document.getElementById('portalCreditsDescription');
   const creditsLogo = document.getElementById('portalTmdbLogo');
   const logoImg = creditsLogo?.querySelector('img');
   if (logoImg) {
     logoImg.addEventListener('load', () => { creditsLogo.hidden = false; });
     logoImg.addEventListener('error', () => { creditsLogo.hidden = true; });
   }
   creditsButton.addEventListener('click', () => {
     const fr = (document.documentElement.lang || navigator.language || 'en').toLowerCase().startsWith('fr');
     creditsDesc.textContent = fr ? 'Sources des illustrations et métadonnées :' : 'Artwork and metadata sources:';
     creditsDialog.showModal();
   });
   creditsClose.addEventListener('click', () => creditsDialog.close());
   creditsDialog.addEventListener('click', e => { if (e.target === creditsDialog) creditsDialog.close(); });
 }

 function renderMeta() {
    const s = state.stats || {};
    const st = state.status;
    const parts = [];
    if (s.images != null) parts.push(`<span>${esc(t('app.meta.images', { images: fmtNum(s.images), bytes: fmtBytes(s.totalBytes) }))}</span>`);
    if (st && st.backups) parts.push(`<span>${esc(t('app.meta.backups', { count: fmtNum(st.backups.count), bytes: fmtBytes(st.backups.bytes) }))}</span>`);
    if (st && st.showsDir) parts.push(`<span>${esc(t('app.meta.folder'))} <span class="mono">${esc(st.showsDir)}</span></span>`);
    els.metaLine.innerHTML = parts.join('');
  }

  // ---------- événements ----------

  els.btnLogout.addEventListener('click', async () => {
    els.btnLogout.disabled = true;
    // Déconnexion de la session NextPVR elle-même, puis oubli du cookie « remember me ».
    try {
      await fetch('../service?method=session.logout', { credentials: 'same-origin', cache: 'no-store' });
    } catch (_) { /* ignore */ }
    try {
      document.cookie = 'nextpvr_plc=; Max-Age=0; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/';
    } catch (_) { /* ignore */ }
    window.location.href = './index.html';
  });

  let searchTimer = null;
  els.searchInput.addEventListener('input', () => {
    clearTimeout(searchTimer);
    searchTimer = setTimeout(() => {
      state.q = els.searchInput.value.trim();
      state.page = 1;
      loadShows();
    }, 260);
  });

  els.sortSelect.addEventListener('change', () => {
    state.sort = els.sortSelect.value;
    state.page = 1;
    loadShows();
  });

  els.stats.addEventListener('click', (e) => {
    const chip = e.target.closest('[data-filter]');
    if (!chip) return;
    state.filter = chip.dataset.filter;
    state.page = 1;
    loadShows();
  });

  els.btnResetFilters.addEventListener('click', () => {
    clearTimeout(searchTimer);
    state.q = '';
    state.filter = 'all';
    state.sort = 'title';
    state.page = 1;
    els.searchInput.value = '';
    els.sortSelect.value = 'title';
    loadShows();
  });

  els.btnRefresh.addEventListener('click', async () => {
    els.btnRefresh.classList.add('busy');
    try {
      await loadStatus(true);
      await loadShows({ refresh: true });
      toast(t('app.refreshed'), 'success');
    } finally {
      els.btnRefresh.classList.remove('busy');
    }
  });

  els.btnClearCache.addEventListener('click', async () => {
    if (state.readOnly) { toast(t('readOnly.blocked'), 'warn'); return; }
    const ok = await confirmDialog(t('app.clearCacheConfirm'));
    if (!ok) return;
    els.btnClearCache.classList.add('busy');
    try {
      const r = await P.api('api/cache/clear', { method: 'POST' });
      toast(t('app.cacheCleared', { message: r.message, bytes: fmtBytes(r.removedBytes) }), 'success');
      await loadShows();
    } catch (e) {
      toast(e.message, 'error');
    } finally {
      els.btnClearCache.classList.remove('busy');
    }
  });

  els.grid.addEventListener('click', (e) => {
    const card = e.target.closest('.card');
    if (card && card.dataset.base) window.Detail.open(card.dataset.base);
  });

  els.grid.addEventListener('keydown', (e) => {
    if (e.key !== 'Enter' && e.key !== ' ') return;
    const card = e.target.closest('.card');
    if (!card) return;
    e.preventDefault();
    window.Detail.open(card.dataset.base);
  });

  // Image cassée / disparue → placeholder
  els.grid.addEventListener('error', (e) => {
    const img = e.target;
    if (!img || img.tagName !== 'IMG' || !img.closest('.card-poster')) return;
    const ph = document.createElement('div');
    ph.className = 'no-poster';
    ph.innerHTML = `<span>!</span><small>${esc(t('app.imageBroken'))}</small>`;
    img.replaceWith(ph);
  }, true);

  els.pager.addEventListener('click', (e) => {
    const btn = e.target.closest('button[data-page]');
    if (!btn || btn.disabled) return;
    const p = Number(btn.dataset.page);
    if (!p || p === state.page) return;
    state.page = p;
    loadShows();
    window.scrollTo({ top: 0, behavior: 'smooth' });
  });

  // ---------- sauvegardes ----------

  function backupActionLabel(action) {
    const key = `backups.actions.${action}`;
    const label = t(key);
    return label === key ? action : label;
  }

  function backupTime(raw) {
    const ms = Date.parse(raw || '');
    return Number.isFinite(ms) ? fmtDateTime(ms) : (raw || '—');
  }

  function renderBackups(data) {
    if (!els.backupsList) return;
    const list = (data && data.backups) || [];
    if (!list.length) {
      els.backupsList.innerHTML = `<p class="hint">${esc(t('backups.empty'))}</p>`;
      return;
    }
    els.backupsList.innerHTML = list.map((b) => {
      const files = Array.isArray(b.files) ? b.files : [];
      const added = Array.isArray(b.addedFiles) ? b.addedFiles : [];
      const savedImage = typeof b.thumbnailFile === 'string' && b.thumbnailFile.length > 0;
      const thumb = savedImage
        ? `<img class="backup-thumb-img" src="api/backups/thumbnail?name=${encodeURIComponent(b.name)}" alt="${escAttr(t('backups.thumbnailAlt'))}" loading="lazy" decoding="async">`
        : `<span class="backup-thumb-empty" aria-label="${escAttr(t('backups.noThumbnail'))}">▧</span>`;
      const filesText = files.length
        ? files.map((f) => esc(f)).join(', ')
        : esc(t('backups.noFiles'));
      const addedText = added.length ? ` · + ${added.map((f) => esc(f)).join(', ')}` : '';
      const disabled = state.readOnly ? ' disabled' : '';
      return `<div class="backup-item" role="listitem">
        <div class="backup-thumb" title="${escAttr(savedImage ? b.thumbnailFile : t('backups.noThumbnail'))}">${thumb}</div>
        <div class="backup-main">
          <strong>${esc(backupActionLabel(b.action))} · ${esc(b.base)}</strong>
          <small>${esc(backupTime(b.time))} · <code>${esc(b.name)}</code></small>
          <div class="backup-files">${filesText}${addedText}</div>
        </div>
        <div class="backup-actions">
          <button type="button" class="btn btn-ghost btn-sm" data-action="restore-backup" data-name="${escAttr(b.name)}"${disabled}>${esc(t('backups.restore'))}</button>
          <button type="button" class="btn btn-danger-ghost btn-sm" data-action="delete-backup" data-name="${escAttr(b.name)}"${disabled}>${esc(t('backups.delete'))}</button>
        </div>
      </div>`;
    }).join('');
  }

  async function loadBackups() {
    if (!els.backupsList) return;
    els.backupsList.innerHTML = `<p class="hint">${esc(t('backups.loading'))}</p>`;
    try {
      renderBackups(await P.api('api/backups'));
    } catch (e) {
      els.backupsList.innerHTML = `<p class="hint">${esc(t('backups.loadFailed'))} — ${esc(e.message)}</p>`;
    }
  }

  // If a saved image cannot be decoded, retain the entry metadata and actions.
  if (els.backupsList) els.backupsList.addEventListener('error', (event) => {
    const img = event.target;
    if (img && img.matches && img.matches('img.backup-thumb-img')) {
      const placeholder = document.createElement('span');
      placeholder.className = 'backup-thumb-empty';
      placeholder.textContent = '▧';
      placeholder.setAttribute('aria-label', t('backups.noThumbnail'));
      img.replaceWith(placeholder);
    }
  }, true);

  function openBackups() {
    if (!els.backupsDialog) return;
    if (typeof els.backupsDialog.showModal === 'function' && !els.backupsDialog.open) els.backupsDialog.showModal();
    loadBackups();
  }

  function closeDialog(dlg) {
    if (dlg && dlg.open) dlg.close();
  }

  if (els.btnBackups) els.btnBackups.addEventListener('click', openBackups);
  if (els.backupsList) els.backupsList.addEventListener('click', async (e) => {
    const restoreBtn = e.target.closest('[data-action="restore-backup"]');
    const deleteBtn = e.target.closest('[data-action="delete-backup"]');
    if (!restoreBtn && !deleteBtn) return;
    if (state.readOnly) { toast(t('readOnly.blocked'), 'warn'); return; }
    const btn = restoreBtn || deleteBtn;
    const name = btn.dataset.name || '';
    if (deleteBtn) {
      // Permanent deletion: ask for an explicit confirmation before erasing the backup.
      const ok = await confirmDialog(t('backups.deleteConfirm', { name }));
      if (!ok) return;
      btn.disabled = true;
      try {
        const r = await P.api('api/backups/delete', { method: 'POST', body: { name } });
        toast(r.message || t('backups.deleted'), 'success');
        await loadStatus();
        await loadBackups();
      } catch (err) {
        toast(err.message, 'error');
        btn.disabled = false;
      }
      return;
    }
    const ok = await confirmDialog(t('backups.confirm', { name }));
    if (!ok) return;
    btn.disabled = true;
    try {
      const r = await P.api('api/backups/restore', { method: 'POST', body: { name } });
      toast(r.message || t('backups.restored'), 'success');
      await loadStatus();
      await loadShows({ refresh: true });
      if (window.Detail && window.Detail.isOpen()) window.Detail.refresh();
      await loadBackups();
    } catch (err) {
      toast(err.message, 'error');
      btn.disabled = false;
    }
  });
  if (els.closeBackups) els.closeBackups.addEventListener('click', () => closeDialog(els.backupsDialog));
  if (els.backupsClose) els.backupsClose.addEventListener('click', () => closeDialog(els.backupsDialog));
  if (els.backupsDialog) els.backupsDialog.addEventListener('click', (e) => { if (e.target === els.backupsDialog) closeDialog(els.backupsDialog); });

  // ---------- diagnostic ----------

  let diagnosticsText = '';

  async function loadDiagnostics() {
    if (!els.diagnosticsJson) return;
    diagnosticsText = '';
    els.diagnosticsJson.textContent = t('diagnostics.loading');
    if (els.diagnosticsCopy) els.diagnosticsCopy.disabled = true;
    try {
      const data = await P.api('api/diagnostics');
      diagnosticsText = JSON.stringify(data, null, 2);
      els.diagnosticsJson.textContent = diagnosticsText;
      if (els.diagnosticsCopy) els.diagnosticsCopy.disabled = false;
    } catch (e) {
      els.diagnosticsJson.textContent = `${t('diagnostics.loadFailed')} — ${e.message}`;
    }
  }

  function openDiagnostics() {
    if (!els.diagnosticsDialog) return;
    if (typeof els.diagnosticsDialog.showModal === 'function' && !els.diagnosticsDialog.open) els.diagnosticsDialog.showModal();
    loadDiagnostics();
  }

  if (els.btnDiagnostics) els.btnDiagnostics.addEventListener('click', openDiagnostics);
  if (els.diagnosticsCopy) els.diagnosticsCopy.addEventListener('click', async () => {
    if (!diagnosticsText) return;
    try {
      await navigator.clipboard.writeText(diagnosticsText);
      toast(t('diagnostics.copied'), 'success');
    } catch (_) {
      toast(t('diagnostics.copyFail'), 'warn');
    }
  });
  if (els.closeDiagnostics) els.closeDiagnostics.addEventListener('click', () => closeDialog(els.diagnosticsDialog));
  if (els.diagnosticsClose) els.diagnosticsClose.addEventListener('click', () => closeDialog(els.diagnosticsDialog));
  if (els.diagnosticsDialog) els.diagnosticsDialog.addEventListener('click', (e) => { if (e.target === els.diagnosticsDialog) closeDialog(els.diagnosticsDialog); });

  // ---------- changement de langue ----------

  I18n.onChange(() => {
    applyReadOnly();
    if (state.authed) {
      renderStats();
      renderGrid();
      renderPager();
      renderMeta();
      if (window.Detail && window.Detail.isOpen()) window.Detail.refresh();
    }
  });

  // BEGIN TVTV_HTML_IMPORT_TEST_UI — test only, never for production hosts.
  async function initTvtvHtmlImport() {
    // The test module is mounted on this loopback port; never expose upload UI
    // when the same artwork-portal bundle is used by a production hostname.
    if (window.location.protocol !== 'http:' ||
        !['localhost', '127.0.0.1'].includes(window.location.hostname) ||
        window.location.port !== '18867' || !state.authed) return;

    let config;
    try {
      const res = await fetch('api/epg/tvtv', {
        method: 'GET', credentials: 'same-origin', cache: 'no-store',
        headers: { 'Accept': 'application/json' }
      });
      if (!res.ok) return;
      config = await res.json();
    } catch (_) { return; }
    if (!config || config.enabled !== true) return;
    const slot = $('#tvtvHtmlImportSlot');
    if (!slot || $('#tvtvHtmlImportTest')) return;

    const section = document.createElement('section');
    section.id = 'tvtvHtmlImportTest';
    section.setAttribute('aria-label', 'Importation HTML TVTV (test)');
    section.className = 'epg-tool-content';

    const title = document.createElement('h3');
    title.textContent = 'TVTV · Importation HTML (TEST uniquement)';
    title.style.cssText = 'margin:0 0 .5rem;font-size:1.1rem';
    const explanation = document.createElement('p');
    explanation.textContent = 'Choisir 73120-fragment.html. Le fichier est envoyé seulement au serveur de test local ; aucun téléchargement depuis TVTV.ca ni mise à jour EPG NextPVR.';
    explanation.style.cssText = 'margin:.3rem 0 .8rem';

    const fileInput = document.createElement('input');
    fileInput.type = 'file';
    fileInput.id = 'tvtvHtmlFile';
    fileInput.accept = '.html,.htm,text/html';
    fileInput.setAttribute('aria-label', 'Choisir un fragment HTML TVTV');
    fileInput.style.cssText = 'display:block;max-width:100%;margin:.5rem 0';

    const upload = document.createElement('button');
    upload.type = 'button';
    upload.id = 'btnTvtvHtmlImport';
    upload.textContent = 'Importer le HTML';
    upload.style.cssText = 'padding:.5rem 1rem;border-radius:6px;border:1px solid #7299c9;background:#25486c;color:white;cursor:pointer';
    upload.disabled = !!state.readOnly;

    const status = document.createElement('p');
    status.id = 'tvtvHtmlImportStatus';
    status.setAttribute('role', 'status');
    status.setAttribute('aria-live', 'polite');
    status.style.cssText = 'margin:.7rem 0 .25rem';
    status.textContent = state.readOnly ? 'Lecture seule : importation désactivée.' : 'Aucun fichier importé.';

    const result = document.createElement('pre');
    result.id = 'tvtvHtmlImportResult';
    result.setAttribute('aria-label', 'Réponse de l’API TVTV');
    result.style.cssText = 'white-space:pre-wrap;overflow-wrap:anywhere;margin:.3rem 0 0';

    const details = document.createElement('details');
    details.className = 'epg-technical';
    const technicalTitle = document.createElement('summary');
    technicalTitle.textContent = 'Afficher les détails techniques';
    details.append(technicalTitle, result);
    section.append(title, explanation, fileInput, upload, status, details);
    // Place it inside the authenticated application rather than a standalone
    // page, so NextPVR session cookies and same-origin CSRF policy apply.
    const panel = document.createElement('details');
    panel.className = 'epg-panel';
    const summary = document.createElement('summary');
    summary.textContent = 'Importer un fichier HTML (test local)';
    panel.append(summary, section);
    slot.append(panel);

    const maxBytes = 32 * 1024 * 1024;
    fileInput.addEventListener('change', () => {
      result.textContent = '';
      status.textContent = fileInput.files && fileInput.files[0]
        ? `Fichier choisi : ${fileInput.files[0].name}` : 'Aucun fichier choisi.';
    });
    upload.addEventListener('click', async () => {
      if (state.readOnly) { status.textContent = 'Lecture seule : importation désactivée.'; return; }
      if (upload.dataset.busy === '1') return;
      const file = fileInput.files && fileInput.files[0];
      if (!file) { status.textContent = 'Choisir d’abord le fichier 73120-fragment.html.'; return; }
      if (!/\.html?$/i.test(file.name)) { status.textContent = 'Fichier .html ou .htm requis.'; return; }
      if (!file.size || file.size > maxBytes) {
        status.textContent = 'Le fichier doit contenir des données et ne pas dépasser 32 Mio.';
        return;
      }
      upload.dataset.busy = '1';
      upload.disabled = true;
      fileInput.disabled = true;
      status.textContent = 'Importation en cours…';
      result.textContent = '';
      try {
        const response = await fetch('api/epg/tvtv', {
          method: 'POST',
          credentials: 'same-origin',
          cache: 'no-store',
          headers: {
            'Content-Type': 'text/html; charset=utf-8',
            'Accept': 'application/json',
            'X-Portal-Action': '1' // required by CheckCsrf in HostingStartup.cs
          },
          body: file // RAW HTML bytes, not multipart/form-data or JSON
        });
        const payload = await response.json().catch(() => null);
        result.textContent = JSON.stringify(payload || { error: 'Réponse non JSON.' }, null, 2);
        if (response.status === 401 && typeof state.onUnauthorized === 'function') {
          state.onUnauthorized();
        }
        if (!response.ok || !payload || payload.ok !== true) {
          status.textContent = `Échec de l’importation (HTTP ${response.status}).`;
          return;
        }
        status.textContent = `Importation réussie : ${payload.channels} chaîne(s), ${payload.programmes} émission(s).`;
        const guideStatus = document.getElementById('epgTvtvGuideStatus');
        if (guideStatus) {
          guideStatus.textContent = `Guide XMLTV disponible : ${payload.programmes} émissions. Importation locale fonctionnelle. Actualisation automatique TVTV.ca non configurée.`;
        }
        // Confirm presence of the generated independent XMLTV file.
        try {
          const check = await fetch('api/epg/tvtv', {
            method: 'GET', credentials: 'same-origin', cache: 'no-store',
            headers: { 'Accept': 'application/json' }
          });
          if (check.ok) {
            const current = await check.json();
            result.textContent = JSON.stringify({ import: payload, verification: current }, null, 2);
          }
        } catch (_) { /* successful import is still reported above */ }
      } catch (_) {
        status.textContent = 'Connexion au serveur local impossible.';
        result.textContent = '';
      } finally {
        upload.dataset.busy = '0';
        upload.disabled = !!state.readOnly;
        fileInput.disabled = false;
      }
    });
  }
  // END TVTV_HTML_IMPORT_TEST_UI
  // BEGIN TVTV_BATCH_VALIDATION_TEST_UI — strictly loopback test instance.
  async function initTvtvBatchValidation() {
    const allowedHost = window.location.protocol === 'http:' &&
      ['localhost', '127.0.0.1'].includes(window.location.hostname) &&
      window.location.port === '18867';
    const slot = $('#tvtvBatchValidationSlot');
    if (!allowedHost || !state.authed || !slot || $('#tvtvBatchValidationTest')) return;
    const endpoint = 'api/epg/tvtv';
    const getStatus = async () => {
      const response = await fetch(endpoint, {
        method: 'GET', credentials: 'same-origin', cache: 'no-store',
        headers: { 'Accept': 'application/json' }
      });
      if (response.status === 401 && typeof state.onUnauthorized === 'function') state.onUnauthorized();
      if (!response.ok) throw new Error(`État TVTV indisponible (HTTP ${response.status}).`);
      return response.json();
    };
    const isReady = data => data && data.enabled === true && data.present === true &&
      typeof data.sha256 === 'string' && /^[a-f0-9]{64}$/i.test(data.sha256) &&
      typeof data.semanticSha256 === 'string' && /^[a-f0-9]{64}$/i.test(data.semanticSha256) &&
      typeof data.bytes === 'number' && data.bytes > 0;
    let initial;
    try { initial = await getStatus(); } catch (_) { return; }
    if (!initial || initial.enabled !== true) return;
    const section = document.createElement('section');
    section.id = 'tvtvBatchValidationTest';
    section.setAttribute('aria-label', 'Validation XMLTV par lot (test isolé)');
    section.className = 'epg-tool-content';
    const title = document.createElement('h3');
    title.textContent = 'XMLTV · Validation par lot (TEST local uniquement)';
    const info = document.createElement('p');
    info.textContent = 'Les Schtroumpfs 2 · MV004992140000 · tvtv.ca.73120 · 113 min · PG. Un seul programme déjà vérifié. Aucun appel à TVTV.ca.';
    const button = document.createElement('button');
    button.type = 'button';
    button.id = 'btnTvtvBatchValidation';
    button.textContent = 'Valider l’API par lot';
    button.style.cssText = 'padding:.5rem 1rem;border-radius:6px;border:1px solid #7299c9;background:#25486c;color:white;cursor:pointer';
    button.disabled = !!state.readOnly || !isReady(initial);
    const status = document.createElement('p');
    status.id = 'tvtvBatchValidationStatus';
    status.setAttribute('role', 'status');
    status.setAttribute('aria-live', 'polite');
    status.textContent = state.readOnly ? 'Lecture seule : validation désactivée.' :
      isReady(initial) ? 'Prêt — comparaison SHA-256 du fichier XMLTV avant et après.' :
      'Validation désactivée : API de test sans empreintes XMLTV. Installer le complément de validation serveur.';
    const result = document.createElement('pre');
    result.id = 'tvtvBatchValidationResult';
    result.setAttribute('aria-label', 'Code HTTP, réponse JSON et contrôle de préservation');
    result.style.cssText = 'white-space:pre-wrap;overflow-wrap:anywhere;margin:.3rem 0 0';
    const details = document.createElement('details');
    details.className = 'epg-technical';
    const technicalTitle = document.createElement('summary');
    technicalTitle.textContent = 'Afficher les détails techniques';
    details.append(technicalTitle, result);
    section.append(title, info, button, status, details);
    const panel = document.createElement('details');
    panel.className = 'epg-panel';
    const summary = document.createElement('summary');
    summary.textContent = 'Enrichissement XMLTV et validation (test local)';
    panel.append(summary, section);
    slot.append(panel);
    let busy = false;
    button.addEventListener('click', async () => {
      if (busy || state.readOnly || !state.authed || !allowedHost) return;
      busy = true;
      button.disabled = true;
      status.textContent = 'Validation en cours…';
      result.textContent = '';
      let before;
      let after;
      let http = null;
      let responseJson = null;
      let responseText = null;
      let error = null;
      try {
        before = await getStatus();
        if (!isReady(before)) throw new Error('Fichier ou empreinte SHA-256 de référence indisponible : POST annulé.');
        const response = await fetch(endpoint, {
          method: 'POST', credentials: 'same-origin', cache: 'no-store',
          headers: {
            'Content-Type': 'application/json', 'Accept': 'application/json',
            'X-Portal-Action': '1'
          },
          body: JSON.stringify({
            operation: 'enrich-offline-batch',
            programs: [{
              programId: 'MV004992140000',
              title: 'Les Schtroumpfs 2',
              channel: 'tvtv.ca.73120',
              descriptionFr: 'Les Schtroumpfs se réunissent avec leurs amis humains pour sauver la Schtroumpfette des griffes du machiavélique sorcier Gargamel.',
              lengthMinutes: 113,
              ratingMpa: 'PG'
            }]
          })
        });
        http = response.status;
        if (http === 401 && typeof state.onUnauthorized === 'function') state.onUnauthorized();
        responseText = await response.text();
        try { responseJson = JSON.parse(responseText); } catch (_) { /* non-JSON response */ }
        try { after = await getStatus(); } catch (e) { error = `Contrôle après POST impossible : ${e.message}`; }
      } catch (e) { error = e.message || 'Erreur de réseau.'; }
      const bytesIdentical = isReady(before) && isReady(after) &&
        before.sha256.toLowerCase() === after.sha256.toLowerCase() && before.bytes === after.bytes;
      const preserved = isReady(before) && isReady(after) &&
        before.semanticSha256.toLowerCase() === after.semanticSha256.toLowerCase();
      const accepted = http === 200 && responseJson && responseJson.ok === true;
      const report = responseJson && typeof responseJson === 'object' ? responseJson : {};
      const summary = [
        Number.isInteger(report.programmes) && report.programmes >= 0 ? `${report.programmes} programme(s) vérifié(s)` : null,
        Number.isInteger(report.channels) && report.channels >= 0 ? `${report.channels} chaîne(s)` : null
      ].filter(Boolean).join(' · ');
      if (accepted && preserved) {
        status.textContent = (summary ? summary + ' · ' : '') + (bytesIdentical
          ? 'SUCCÈS : HTTP 200 ; XMLTV strictement identique (SHA-256 et taille). Métadonnées préservées.'
          : 'SUCCÈS : HTTP 200 ; contenu XMLTV identique (empreinte XML normalisée). Sérialisation octet différente.');
      } else if (http === null) {
        status.textContent = 'ÉCHEC : requête POST non envoyée ou connexion interrompue.';
      } else if (!accepted) {
        status.textContent = `ÉCHEC : HTTP ${http}. ${preserved ? 'XMLTV inchangé.' : 'Préservation non confirmée.'}`;
      } else {
        status.textContent = 'ATTENTION : HTTP 200, mais l’identité du fichier XMLTV avant/après n’est pas confirmée. Vérifier la sauvegarde locale.';
      }
      result.textContent = JSON.stringify({
        httpStatus: http,
        responseJson,
        responseText: responseJson === null ? responseText : undefined,
        verification: {
          preservationConfirmed: !!preserved,
          bytesIdentical: !!bytesIdentical,
          semanticSha256Before: before?.semanticSha256 || null,
          semanticSha256After: after?.semanticSha256 || null,
          sha256Before: before?.sha256 || null,
          sha256After: after?.sha256 || null,
          bytesBefore: before?.bytes ?? null,
          bytesAfter: after?.bytes ?? null,
          method: 'SHA-256 des octets, taille et SHA-256 du contenu XMLTV normalisé, côté serveur de test'
        },
        error
      }, null, 2);
      busy = false;
      button.disabled = !!state.readOnly || !state.authed || !isReady(after || before);
    });
  }
  // END TVTV_BATCH_VALIDATION_TEST_UI
  // ---------- démarrage ----------

  async function boot() {
    state.onUnauthorized = () => {
      if (state.authed) showSession('app.sessionExpired');
    };
    state.onShowChanged = () => {
      loadStatus();
      loadShows();
    };
    try {
      const res = await fetch('api/me', { credentials: 'same-origin', cache: 'no-store' });
      const me = await res.json();
      if (me && me.authed) {
        state.readOnly = !!me.readOnly;
        await showApp();
        return;
      }
    } catch (_) { /* serveur injoignable */ }
    showSession('session.required');
  }

  boot();
})(window.P);

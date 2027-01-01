'use strict';

(function (P) {
  const { $, $$, esc, escAttr, KINDS, KIND_META, fmtBytes, fmtDate, artUrl, toast, confirmDialog, t } = P;

  let seq = 0;
  let base = null;
  let detail = null;
  let onlineRequest = 0;

  function els() {
    return { drawer: $('#drawer'), overlay: $('#drawerOverlay') };
  }

  function notifyChanged() {
    if (typeof P.state.onShowChanged === 'function') P.state.onShowChanged();
  }

  function isReadOnly() {
    return !!(P.state && P.state.readOnly);
  }

  function readOnlyBlocked() {
    if (!isReadOnly()) return false;
    toast(t('readOnly.blocked'), 'warn');
    return true;
  }

  function skeletonHtml() {
    return `<div class="drawer-inner">
      <div class="d-head">
        <div class="d-head-main"><div class="skel" style="height:24px;width:65%"></div><div class="skel" style="height:12px;width:42%;margin-top:9px"></div></div>
        <button class="icon-btn" type="button" data-action="close-drawer" aria-label="${escAttr(t('common.close'))}">✕</button>
      </div>
      <div class="slots-grid">
        <div class="skel" style="height:250px"></div><div class="skel" style="height:250px"></div>
        <div class="skel" style="height:250px"></div><div class="skel" style="height:250px"></div>
      </div>
    </div>`;
  }

  function slotHtml(k, d) {
    const m = KIND_META[k];
    const a = d.arts[k];
    const statusPill = !a.exists
      ? `<span class="pill pill-muted">${esc(t('detail.status.missing'))}</span>`
      : a.suspect
        ? `<span class="pill pill-warn" title="${escAttr(t('detail.status.suspectTitle'))}">${esc(t('detail.status.suspect'))}</span>`
        : `<span class="pill pill-ok">${esc(t('detail.status.present'))}</span>`;
    const offRatio = a.exists && a.width && a.height && m.aspectRatio
      && Math.abs((a.width / a.height) / m.aspectRatio - 1) > 0.06;
    const preview = a.exists
      ? `<img src="${artUrl(d.base, k, a.mtimeMs)}" alt="${escAttr(m.label)}" loading="lazy">`
      : `<div class="slot-empty">${esc(t('detail.empty'))}<br><small>${t('detail.emptyHint')}</small></div>`;
    const dims = a.exists && a.width && a.height ? `${a.width}×${a.height} · ` : '';
    const ratioWarn = offRatio
      ? ` · <span class="ratio-warn" title="${escAttr(t('detail.ratioWarnTitle', { ratio: m.ratio }))}">${esc(t('detail.ratioWarn', { ratio: m.ratio }))}</span>`
      : '';
    const metaTxt = a.exists
      ? `${dims}${fmtBytes(a.size)} · ${esc(t('detail.modifiedOn', { date: fmtDate(a.mtimeMs) }))}${ratioWarn}`
      : esc(t('detail.noFile'));
    const ro = isReadOnly();
    const roAttr = ro ? ' disabled aria-disabled="true"' : '';
    const roTitle = ro ? ` title="${escAttr(t('readOnly.blocked'))}"` : '';
    return `<section class="slot ${a.exists ? '' : 'is-missing'}" data-kind="${k}">
      <div class="slot-head">
        <div><h4 class="slot-title">${esc(m.label)}</h4><code class="slot-file">${esc(d.base + m.suffix)}</code></div>
        ${statusPill}
      </div>
      <div class="slot-guide" title="${escAttr(t('detail.guideTitle'))}"><span>${esc(t('detail.ideal'))}</span> <strong>${esc(m.ideal)}</strong> <span>· ${esc(m.ratio)}</span></div>
      <div class="slot-preview">${preview}</div>
      <div class="slot-meta">${metaTxt}</div>
      <div class="slot-actions">
        <label class="btn btn-primary btn-sm${ro ? ' disabled' : ''}" tabindex="${ro ? '-1' : '0'}" data-upload-label="${k}"${ro ? ' aria-disabled="true"' : ''}${roTitle}>${esc(t(a.exists ? 'detail.replace' : 'detail.add'))}<input type="file" accept="image/jpeg,image/png,image/webp,image/gif" data-upload-kind="${k}"${ro ? ' disabled' : ''} hidden></label>
        <button class="btn btn-ghost btn-sm" type="button" data-action="toggle-url" data-kind="${k}"${roAttr}${roTitle}>${esc(t('detail.fromUrl'))}</button>
        <button class="btn btn-ghost btn-sm" type="button" data-action="search-online" data-kind="${k}">${esc(t('detail.searchOnline'))}</button>
        ${a.exists ? `<button class="btn btn-danger-ghost btn-sm" type="button" data-action="delete-art" data-kind="${k}"${roAttr}${roTitle}>${esc(t('common.delete'))}</button>` : ''}
      </div>
      <form class="url-form" data-url-form="${k}" hidden>
        <input type="url" inputmode="url" autocomplete="off" spellcheck="false" placeholder="${escAttr(t('detail.urlPlaceholder'))}" aria-label="${escAttr(t('detail.urlAria', { label: m.label }))}" required>
        <button class="btn btn-primary btn-sm" type="submit">${esc(t('detail.import'))}</button>
        <button class="btn btn-ghost btn-sm" type="button" data-action="toggle-url" data-kind="${k}">${esc(t('common.cancel'))}</button>
      </form>
      <div class="slot-progress" data-progress="${k}" hidden><div class="bar"><i></i></div><span class="pct">0 %</span></div>
    </section>`;
  }

  function guideHtml() {
    const rows = KINDS.map((k) => {
      const m = KIND_META[k];
      const minTxt = m.min && m.min !== '—' ? ` · min. ${m.min}` : '';
      return `<tr><th scope="row">${esc(m.label)}</th><td><strong>${esc(m.ideal)}</strong><small>${esc(m.ratio + minTxt)}</small></td></tr>`;
    }).join('');
    return `<details class="art-guide">
      <summary>${esc(t('detail.guideSummary'))}</summary>
      <table class="guide-table">
        <thead><tr><th>${esc(t('detail.guideArtwork'))}</th><th>${esc(t('detail.guideIdealSize'))}</th></tr></thead>
        <tbody>${rows}</tbody>
      </table>
      <p class="hint small">${esc(t('detail.guideHint'))}</p>
    </details>`;
  }

  function metaHtml(d) {
    const info = d.catalog.info;
    if (!info) return '';
    const chips = [];
    if (info.type) chips.push([t('detail.meta.type'), info.type]);
    if (info.year) chips.push([t('detail.meta.year'), info.year]);
    if (info.genre) chips.push([t('detail.meta.genre'), info.genre]);
    if (info.episodeCount) chips.push([t('detail.meta.episodes'), String(info.episodeCount)]);
    chips.push([t('detail.meta.catalog'), `v${info.version}`]);
    const chipsHtml = chips.map(([k, v]) => `<span class="pill pill-muted">${esc(k)}${t('common.labelSep')}<strong style="color:var(--text)">${esc(v)}</strong></span>`).join('');
    return `<div class="d-meta">
      <div class="d-chips">${chipsHtml}</div>
      ${info.description ? `<p class="d-desc clamped" id="dDesc">${esc(info.description)}</p><button class="d-meta-toggle" type="button" data-action="toggle-desc">${esc(t('detail.readMore'))}</button>` : ''}
    </div>`;
  }

  function bannerHtml(d) {
    const items = [];
    if (d.missing.length) items.push(`<li><strong>${esc(t('detail.missing'))}</strong> ${esc(d.missing.map((k) => KIND_META[k].label.toLowerCase()).join(', '))}</li>`);
    if (d.suspect.length) items.push(`<li><strong>${esc(t('detail.suspectImage'))}</strong> ${esc(d.suspect.map((k) => KIND_META[k].label.toLowerCase()).join(', '))}</li>`);
    if (!d.catalog.exists) items.push(`<li><strong>${esc(t('detail.catalogAbsentTitle'))}</strong> ${esc(t('detail.catalogAbsentBody'))}</li>`);
    else if (!d.catalog.valid) items.push(`<li><strong>${esc(t('detail.catalogUnreadableTitle'))}</strong> ${esc(d.catalog.error || t('detail.formatUnknown'))}</li>`);
    if (!items.length) return `<div class="d-banner ok">${esc(t('detail.bannerOk'))}</div>`;
    return `<div class="d-banner"><div><strong>${esc(t('detail.issues'))}</strong><ul>${items.join('')}</ul></div></div>`;
  }

  function catalogHtml(d) {
    const cat = d.catalog;
    const pill = !cat.exists
      ? `<span class="pill pill-muted">${esc(t('detail.catalog.absent'))}</span>`
      : cat.valid
        ? `<span class="pill pill-ok">${esc(t('detail.catalog.valid'))}</span>`
        : `<span class="pill pill-bad">${esc(t('detail.catalog.invalid'))}</span>`;
    let infoTxt;
    if (!cat.exists) infoTxt = t('detail.catalog.noneFound');
    else if (cat.valid) infoTxt = esc(t('detail.catalog.versionInfo', { version: cat.info.version, size: fmtBytes(cat.size), date: fmtDate(cat.mtimeMs) }));
    else infoTxt = esc(t('detail.catalog.problem', { error: cat.error || t('detail.formatUnknown'), size: fmtBytes(cat.size), date: fmtDate(cat.mtimeMs) }));
    const actions = [];
    const roAttr = isReadOnly() ? ' disabled aria-disabled="true"' : '';
    if (cat.exists && cat.valid) actions.push(`<button class="btn btn-ghost btn-sm" type="button" data-action="catalog-fix"${roAttr}>${esc(t('detail.catalog.fix'))}</button>`);
    if (!cat.exists) actions.push(`<button class="btn btn-ghost btn-sm" type="button" data-action="catalog-create"${roAttr}>${esc(t('detail.catalog.create'))}</button>`);
    if (cat.exists) actions.push(`<button class="btn btn-danger-ghost btn-sm" type="button" data-action="catalog-delete"${roAttr}>${esc(t('detail.catalog.delete'))}</button>`);
    return `<section class="catalog-box ${cat.exists ? (cat.valid ? '' : 'bad') : 'absent'}">
      <div class="catalog-head"><h4>catalog.xml</h4>${pill}</div>
      <p class="hint">${infoTxt}</p>
      <div class="catalog-actions">${actions.join('')}</div>
      <p class="hint small">${t('detail.catalog.explainHtml')}</p>
    </section>`;
  }

  function render() {
    const { drawer } = els();
    if (!drawer) return;
    const scroll = drawer.scrollTop;
    if (!detail) {
      drawer.innerHTML = skeletonHtml();
      return;
    }
    const d = detail;
    drawer.innerHTML = `<div class="drawer-inner">
      <div class="d-head">
        <div class="d-head-main">
          <h2 class="d-title">${esc(d.title)}</h2>
          <div class="d-sub"><code>${esc(d.base)}</code></div>
        </div>
        <button class="icon-btn" type="button" data-action="close-drawer" aria-label="${escAttr(t('common.close'))}">✕</button>
      </div>
      ${isReadOnly() ? `<div class="d-banner ro"><strong>${esc(t('readOnly.badge'))}</strong> · ${esc(t('readOnly.notice'))}</div>` : ''}
      <div class="d-actions-row">
        ${d.nextpvrUrl ? `<a class="btn btn-ghost btn-sm" href="${escAttr(d.nextpvrUrl)}">${esc(t('detail.openNextpvr'))}</a>` : ''}
        <span class="pill pill-muted">${esc(t('detail.maxPill', { mb: Math.round(d.limits.maxUploadBytes / 1048576) }))}</span>
      </div>
      ${bannerHtml(d)}
      ${metaHtml(d)}
      <h3 class="d-section-title">${esc(t('detail.sectionArtworks'))}</h3>
      ${guideHtml()}
      <div class="slots-grid">${KINDS.map((k) => slotHtml(k, d)).join('')}</div>
      ${catalogHtml(d)}
    </div>`;
    drawer.scrollTop = scroll;
  }

  async function open(newBase) {
    const { drawer, overlay } = els();
    if (!drawer || !overlay) return;
    base = newBase;
    detail = null;
    const my = ++seq;
    drawer.innerHTML = skeletonHtml();
    drawer.classList.add('open');
    drawer.setAttribute('aria-hidden', 'false');
    overlay.classList.remove('hidden');
    document.body.classList.add('drawer-open');
    drawer.scrollTop = 0;
    try {
      const res = await P.api(`api/show?base=${encodeURIComponent(newBase)}`);
      if (my !== seq) return;
      detail = res.show;
      render();
    } catch (e) {
      if (my !== seq) return;
      toast(e.message, 'error');
      close();
    }
  }

  async function refresh() {
    if (!base || !detail) return;
    const target = base;
    const my = seq;
    try {
      const res = await P.api(`api/show?base=${encodeURIComponent(target)}`);
      if (my !== seq || base !== target) return;
      detail = res.show;
      render();
    } catch (_) { /* conserver la vue actuelle */ }
  }

  function close() {
    const { drawer, overlay } = els();
    seq++;
    base = null;
    detail = null;
    if (drawer) {
      drawer.classList.remove('open');
      drawer.setAttribute('aria-hidden', 'true');
      drawer.innerHTML = '';
    }
    if (overlay) overlay.classList.add('hidden');
    document.body.classList.remove('drawer-open');
  }

  // ---------- upload ----------

  function finishBusy(kind) {
    const slot = $(`.slot[data-kind="${kind}"]`);
    if (slot) slot.classList.remove('busy');
    const prog = $(`[data-progress="${kind}"]`);
    if (prog) { prog.hidden = true; prog.classList.remove('indeterminate'); }
  }

  function uploadArt(kind, file) {
    if (readOnlyBlocked()) return;
    if (!file || !detail || !base) return;
    if (file.size === 0) { toast(t('detail.emptyFile'), 'error'); return; }
    const max = (detail.limits && detail.limits.maxUploadBytes) || 25 * 1024 * 1024;
    if (file.size > max) { toast(t('detail.fileTooLarge', { mb: Math.round(max / 1048576) }), 'error'); return; }
    const slot = $(`.slot[data-kind="${kind}"]`);
    const prog = $(`[data-progress="${kind}"]`);
    if (slot) slot.classList.add('busy');
    if (prog) {
      prog.hidden = false;
      prog.querySelector('.pct').textContent = '0 %';
      prog.querySelector('.bar i').style.width = '0%';
    }
    const xhr = new XMLHttpRequest();
    const targetBase = base;
    const targetKind = kind;
    xhr.open('POST', `api/art?base=${encodeURIComponent(targetBase)}&kind=${encodeURIComponent(targetKind)}`);
    xhr.withCredentials = true;
    xhr.setRequestHeader('X-Portal-Action', '1');
    xhr.setRequestHeader('X-Portal-Lang', P.lang());
    xhr.setRequestHeader('Content-Type', file.type || 'application/octet-stream');
    xhr.upload.onprogress = (e) => {
      if (!prog || !e.lengthComputable) return;
      const pct = Math.min(100, Math.round((e.loaded / e.total) * 100));
      prog.querySelector('.bar i').style.width = `${pct}%`;
      prog.querySelector('.pct').textContent = pct >= 100 ? t('detail.processing') : `${pct} %`;
    };
    const fail = (msg) => {
      finishBusy(targetKind);
      toast(msg, 'error');
    };
    xhr.onerror = () => fail(t('detail.uploadFailed'));
    xhr.onabort = () => fail(t('detail.uploadAborted'));
    xhr.onload = () => {
      let data = null;
      try { data = JSON.parse(xhr.responseText); } catch (_) { /* ignore */ }
      if (xhr.status === 401) {
        if (typeof P.state.onUnauthorized === 'function') P.state.onUnauthorized();
        close();
        return;
      }
      if (xhr.status >= 200 && xhr.status < 300 && data && data.ok) {
        if (base === targetBase) {
          detail = data.show;
          render();
        }
        const catalogMissing = data.show && data.show.catalog && !data.show.catalog.exists;
        const warning = data.warning || (catalogMissing && !data.catalogUpdated ? t('detail.catalogMissingWarn') : null);
        toast(warning ? `${data.message} — ${warning}` : data.message, warning ? 'warn' : 'success');
        notifyChanged();
      } else {
        fail((data && data.error) || t('common.errorStatus', { status: xhr.status }));
      }
    };
    xhr.send(file);
  }

  // ---------- import depuis une URL ----------

  async function importFromUrl(kind, url, form) {
    if (readOnlyBlocked()) return;
    if (!detail || !base) return;
    const targetBase = base;
    const slot = $(`.slot[data-kind="${kind}"]`);
    const prog = $(`[data-progress="${kind}"]`);
    if (slot) slot.classList.add('busy');
    if (prog) {
      prog.hidden = false;
      prog.classList.add('indeterminate');
      const pct = prog.querySelector('.pct');
      if (pct) pct.textContent = t('detail.downloading');
    }
    try {
      const r = await P.api('api/art/from-url', { method: 'POST', body: { base: targetBase, kind, url } });
      if (base === targetBase) {
        detail = r.show;
        render();
      }
      const catalogMissing = r.show && r.show.catalog && !r.show.catalog.exists;
      const warning = r.warning || (catalogMissing && !r.catalogUpdated ? t('detail.catalogMissingWarn') : null);
      toast(warning ? `${r.message} — ${warning}` : r.message, warning ? 'warn' : 'success');
      notifyChanged();
    } catch (e) {
      finishBusy(kind);
      toast(e.message, 'error');
    }
  }

  // ---------- actions ----------

  async function deleteArt(kind) {
    if (readOnlyBlocked()) return;
    if (!detail) return;
    const label = KIND_META[kind].label.toLowerCase();
    const ok = await confirmDialog(t('detail.deleteConfirm', { label, title: detail.title }));
    if (!ok) return;
    try {
      const r = await P.api('api/art/delete', { method: 'POST', body: { base: detail.base, kind } });
      toast(r.message || t('detail.imageDeleted'), 'success');
      notifyChanged();
      if (r.show) { detail = r.show; render(); } else { close(); }
    } catch (e) { toast(e.message, 'error'); }
  }

  async function catalogAction(action) {
    if (readOnlyBlocked()) return;
    if (!detail) return;
    if (action === 'delete') {
      const ok = await confirmDialog(t('detail.catalogDeleteConfirm', { title: detail.title }));
      if (!ok) return;
    } else if (action === 'create') {
      const ok = await confirmDialog(t('detail.catalogCreateConfirm', { title: detail.title }));
      if (!ok) return;
    }
    try {
      const r = await P.api('api/catalog', { method: 'POST', body: { base: detail.base, action } });
      toast(r.message || t('detail.catalogUpdated'), 'success');
      notifyChanged();
      if (r.show) { detail = r.show; render(); } else { close(); }
    } catch (e) { toast(e.message, 'error'); }
  }

  // Normalize NextPVR titles without destroying meaningful punctuation (e.g. 9-1-1).
  function normalizeArtworkTitle(value) {
    return String(value || '')
      .replace(/_[A-Za-z]{0,5}\d{5,}$/, '')
      .replace(/_/g, ' ')
      .replace(/\s+[Ss]\d{1,2}[Ee]\d{1,3}(?:\b|$)/g, '')
      .replace(/\s+\(?(?:19|20)\d{2}\)?$/, '')
      .replace(/\s+/g, ' ').trim();
  }

  // TMS guide thumbnails are typed in their asset name:
  //   p<id>_p_... = series/movie poster, p<id>_v_... = vertical poster variant,
  //   p<id>_b_v... = vertical key art (poster), p<id>_b_h... = 16:9 background,
  //   p<id>_e_... = episode still (cast/scene photo, landscape/fanart only).
  // Poster-type artwork must only be offered for Poster; horizontal backgrounds
  // and episode stills are offered for Fanart/Landscape.
  function tmsArtworkKind(url) {
    const m = /\/assets\/[^/?#]*_([a-z])_([a-z])\d*_[^/?#]*\.(?:jpe?g|png|webp)(?:[?#]|$)/i.exec(String(url || ''));
    if (!m) return '';
    const type = m[1].toLowerCase();
    const variant = m[2].toLowerCase();
    if (type === 'p' || type === 'v') return 'poster';
    if (type === 'b') return variant === 'v' ? 'poster' : (variant === 'h' ? 'landscape' : 'background');
    if (type === 'e') return 'landscape';
    return 'other';
  }

  function guideSuggestionAllowed(url, kind, orientation) {
    // Actual preview dimensions take priority over the TMS filename hint: guide
    // thumbnails mix vertical posters and horizontal stills without reliable tags.
    // Poster only accepts vertical images; landscape/fanart only horizontal ones.
    if (orientation === 'poster') return kind === 'poster';
    if (orientation === 'landscape') return kind === 'fanart' || kind === 'landscape';
    const cls = tmsArtworkKind(url);
    if (kind === 'poster') return cls === 'poster';
    if (kind === 'fanart' || kind === 'landscape') return cls === 'landscape';
    return false;
  }

  function tmsArtworkFallbackOrientation(url) {
    return tmsArtworkKind(url) === 'poster' ? 'poster' : 'landscape';
  }

  function previewOrientation(item) {
    const fallback = tmsArtworkFallbackOrientation(item && item.url);
    const src = item && item.preview;
    if (!src || typeof Image === 'undefined') return Promise.resolve(fallback);
    return new Promise((resolve) => {
      const probe = new Image();
      let settled = false;
      const finish = (value) => {
        if (settled) return;
        settled = true;
        clearTimeout(timer);
        resolve(value);
      };
      const timer = setTimeout(() => finish(fallback), 6000);
      probe.onload = () => {
        const width = Number(probe.naturalWidth) || 0;
        const height = Number(probe.naturalHeight) || 0;
        if (width > 0 && height > 0) finish(height > width ? 'poster' : 'landscape');
        else finish(fallback);
      };
      probe.onerror = () => finish(fallback);
      probe.src = src;
    });
  }

  async function searchOnline(kind) {
    if (!detail || !base) return;
    const token = ++onlineRequest;
    const currentBase = base;
    $$('.online-search', drawer).forEach(x => x.remove());
    const slot = drawer.querySelector(`.slot[data-kind="${kind}"]`);
    if (!slot) return;
    const panel = document.createElement('div'); panel.className = 'online-search';
    panel.innerHTML = `<div class="online-header"><strong>${esc(t('detail.searchOnline'))}</strong><button type="button" class="online-close" aria-label="${escAttr(t('common.close'))}">×</button></div>
      <label>${esc(t('detail.searchTitle'))} <input class="online-query" type="search"></label>
      <label>${esc(t('detail.source'))} <select class="online-source"><option value="auto" selected>${esc(t('detail.sourceAuto'))}</option><option value="tvmaze">TVmaze</option><option value="tmdb">TMDB</option><option value="grid">${esc(t('detail.sourceGrid'))}</option><option value="tvtv">${esc(t('detail.sourceTvtv'))}</option><option value="gracenote">${esc(t('detail.sourceGracenote'))}</option></select></label>
      <button type="button" class="btn btn-primary btn-sm online-go">${esc(t('detail.searchOnline'))}</button><div class="online-results" role="status"></div>`;
    const settingsBox = document.createElement('div');
    settingsBox.className = 'online-settings';
    settingsBox.innerHTML = `<button type="button" class="btn btn-ghost btn-sm online-config">${esc(t('detail.tmdbConfigure'))}</button><div class="online-settings-body" hidden></div>`;
    panel.appendChild(settingsBox);
    const configBody = settingsBox.querySelector('.online-settings-body');
    const configBtn = settingsBox.querySelector('.online-config');
    if (isReadOnly()) {
      configBtn.disabled = true;
      configBtn.classList.add('disabled');
      configBtn.title = t('readOnly.blocked');
    }
    configBtn.addEventListener('click', async () => {
      configBody.hidden = !configBody.hidden;
      if (configBody.hidden) return;
      configBody.replaceChildren();
      try {
        const state = await P.api('api/tmdb/config');
        const status = document.createElement('p');
        status.textContent = state.managedByEnvironment ? t('detail.tmdbEnv') :
          state.configured ? t('detail.tmdbConnected') : t('detail.tmdbMissing');
        configBody.appendChild(status);
        if (state.managedByEnvironment) return;
        const showTmdbAdminError = (err, passwordMode) => {
          const raw = String(err?.message || '');
          const low = raw.toLowerCase();
          let message;
          if (/too many failed attempts|\b429\b/.test(low)) message = t('detail.tmdbTooManyAttempts');
          else if (/https required/.test(low)) message = t('detail.tmdbHttpsRequired');
          else if (/invalid tmdb token|tmdb rejected the token/.test(low)) message = t('detail.tmdbTokenInvalid');
          else if (/(?:^|\D)403(?:\D|$)/.test(raw) || /administrator authorization required|invalid administrator|insufficient authorization|forbidden/i.test(raw)) {
            message = passwordMode ? t('detail.tmdbPwdDenied') : t('detail.tmdbAdminDenied');
          }
          else message = t('detail.tmdbFailure') + (raw || t('detail.tmdbUnknownError'));
          status.textContent = message;
          status.setAttribute('role', 'alert');
          toast(message, 'error');
        };
        const passwordMode = !!state.browserSetupAvailable;
        let passwordInput = null;
        let adminKey = '';
        if (passwordMode) {
          if (!state.secureTransport) {
            status.textContent = t('detail.tmdbHttpsRequired');
            status.setAttribute('role', 'alert');
            return;
          }
          const form = document.createElement('div');
          form.className = 'online-tmdb-form';
          const intro = document.createElement('p');
          intro.className = 'online-tmdb-help';
          intro.textContent = t('detail.tmdbBrowserIntro');
          form.appendChild(intro);
          const pwdLabel = document.createElement('label');
          pwdLabel.textContent = t('detail.tmdbNextPvrPassword');
          passwordInput = document.createElement('input');
          passwordInput.type = 'password'; passwordInput.autocomplete = 'current-password';
          passwordInput.placeholder = t('detail.tmdbNextPvrPassword');
          pwdLabel.appendChild(passwordInput);
          form.appendChild(pwdLabel);
          configBody.appendChild(form);
          const link = document.createElement('a');
          link.className = 'online-tmdb-link';
          link.href = 'https://www.themoviedb.org/settings/api';
          link.target = '_blank'; link.rel = 'noopener noreferrer';
          link.textContent = t('detail.setupTmdbLink');
          form.appendChild(link);
        } else if (state.webConfigurationEnabled) {
          adminKey = window.prompt(t('detail.tmdbAdminPrompt'));
          if (!adminKey) { status.textContent = t('detail.tmdbAdminRequired'); return; }
        } else {
          status.textContent = t('detail.tmdbWebDisabled');
          const help = document.createElement('div');
          help.className = 'online-setup-help';
          const heading = document.createElement('strong'); heading.textContent = t('detail.wizardTitle');
          help.appendChild(heading);
          const intro = document.createElement('p'); intro.textContent = t('detail.wizardIntro'); help.appendChild(intro);
          const platformLabel = document.createElement('label'); platformLabel.textContent = t('detail.wizardPlatform');
          const platform = document.createElement('select'); platform.className = 'online-setup-platform';
          for (const [value, key] of [['mac','detail.wizardMac'],['linux','detail.wizardLinux'],['windows','detail.wizardWindows']]) {
            const opt = document.createElement('option'); opt.value = value; opt.textContent = t(key); platform.appendChild(opt);
          }
          platformLabel.appendChild(platform); help.appendChild(platformLabel);
          const steps = document.createElement('div'); steps.className = 'online-setup-steps'; help.appendChild(steps);
          function step(titleKey, descriptionKey, command) {
            const item = document.createElement('section'); item.className = 'online-setup-step';
            const h = document.createElement('h5'); h.textContent = titleKey; item.appendChild(h);
            const p = document.createElement('p'); p.textContent = descriptionKey; item.appendChild(p);
            if (command) {
              const row = document.createElement('div'); row.className = 'online-setup-command';
              const code = document.createElement('code'); code.textContent = command; row.appendChild(code);
              const copy = document.createElement('button'); copy.type = 'button'; copy.className = 'btn btn-ghost btn-sm';
              copy.textContent = t('detail.wizardCopy');
              copy.addEventListener('click', async () => {
                try { await navigator.clipboard.writeText(command); copy.textContent = t('detail.wizardCopied'); }
                catch { toast(t('detail.wizardCopyFail'), 'warn'); }
              });
              row.appendChild(copy); item.appendChild(row);
            }
            steps.appendChild(item);
          }
          function renderSteps() {
            steps.replaceChildren();
            const win = platform.value === 'windows';
            const create = win ? 'python -c "import secrets; print(secrets.token_hex(32))"' : 'openssl rand -hex 32';
            step('1. ' + t('detail.wizardStep1'), t('detail.wizardStep1Desc'), create);
            const pathLabel = t('detail.wizardComposePath');
            const openEnv = platform.value === 'windows'
              ? 'cd "C:\\' + pathLabel + '"\nnotepad .env'
              : 'cd "' + pathLabel + '"\nnano .env';
            step(t('detail.wizardOpenEnv'), t('detail.wizardOpenEnvDesc'), openEnv);
            step('2. ' + t('detail.wizardStep2'), t('detail.wizardStep2Desc'),
              'PORTAL_ALLOW_TMDB_WEB_CONFIG=1\nPORTAL_TMDB_ADMIN_KEY=COLLER_VOTRE_CODE_ICI');
            step('3. ' + t('detail.wizardStep3'), t('detail.wizardStep3Desc'),
              'PORTAL_ALLOW_TMDB_WEB_CONFIG: "${PORTAL_ALLOW_TMDB_WEB_CONFIG:-0}"\nPORTAL_TMDB_ADMIN_KEY: "${PORTAL_TMDB_ADMIN_KEY:-}"');
            step('4. ' + t('detail.wizardStep4'), t('detail.wizardStep4Desc'),
              'docker compose up -d --no-deps --force-recreate nextpvr');
            step('5. ' + t('detail.wizardStep5'), t('detail.wizardStep5Desc'), null);
            const warning = document.createElement('p'); warning.className = 'online-setup-warning';
            warning.textContent = t('detail.wizardWarning'); steps.appendChild(warning);
          }
          platform.addEventListener('change', renderSteps);
          renderSteps();
          const link = document.createElement('a'); link.href = 'https://www.themoviedb.org/settings/api';
          link.target = '_blank'; link.rel = 'noopener noreferrer'; link.textContent = t('detail.setupTmdbLink');
          help.appendChild(link);
          configBody.appendChild(help);
          return;
        }
        const field = document.createElement('input');
        field.type = 'password'; field.autocomplete = 'off'; field.placeholder = 'TMDB API Read Access Token';
        field.setAttribute('aria-label', t('detail.tmdbTokenLabel'));
        if (passwordMode) {
          const tokenLabel = document.createElement('label');
          tokenLabel.textContent = t('detail.tmdbTokenLabel');
          tokenLabel.appendChild(field);
          configBody.querySelector('.online-tmdb-form').appendChild(tokenLabel);
        } else {
          configBody.appendChild(field);
        }
        const actions = document.createElement('div');
        actions.className = 'online-tmdb-actions';
        configBody.appendChild(actions);
        const authHeaders = () => passwordMode ? {} : { 'X-Portal-Tmdb-Admin': adminKey };
        const authBody = (extra) => passwordMode ? { ...extra, adminPassword: passwordInput.value } : extra;
        const requirePassword = () => {
          if (!passwordMode || passwordInput.value) return true;
          status.textContent = t('detail.tmdbNextPvrPasswordRequired');
          status.setAttribute('role', 'alert');
          passwordInput.focus();
          return false;
        };
        const save = document.createElement('button'); save.type = 'button'; save.className = 'btn btn-primary btn-sm';
        save.textContent = t('detail.tmdbSave'); actions.appendChild(save);
        save.addEventListener('click', async () => {
          if (!requirePassword()) return;
          save.disabled = true;
          try {
            await P.api('api/tmdb/config', { method: 'POST', headers: authHeaders(), body: authBody({ token: field.value, action: 'save' }) });
            field.value = '';
            if (passwordMode) passwordInput.value = '';
            status.textContent = t('detail.tmdbConnected');
            status.removeAttribute('role');
            toast(t('detail.tmdbConnected'));
          } catch (err) { showTmdbAdminError(err, passwordMode); }
          finally { save.disabled = false; }
        });
        if (state.configured) {
          const remove = document.createElement('button'); remove.type = 'button';
          remove.className = 'btn btn-ghost btn-sm'; remove.textContent = t('detail.tmdbRemove');
          actions.appendChild(remove);
          remove.addEventListener('click', async () => {
            if (!requirePassword()) return;
            if (!await confirmDialog(t('detail.tmdbRemoveConfirm'))) return;
            remove.disabled = true;
            try {
              await P.api('api/tmdb/config', { method: 'POST', headers: authHeaders(), body: authBody({ action: 'remove' }) });
              if (passwordMode) passwordInput.value = '';
              status.textContent = t('detail.tmdbMissing'); status.removeAttribute('role'); remove.remove();
            } catch (err) { showTmdbAdminError(err, passwordMode); }
            finally { remove.disabled = false; }
          });
        }
      } catch (err) { toast(err.message, 'error'); }
    });
    const attribution = document.createElement('p');
    attribution.className = 'tmdb-attribution';
    attribution.textContent = 'This product uses the TMDB API but is not endorsed or certified by TMDB.';
    panel.appendChild(attribution);
    slot.appendChild(panel);
    const dismiss = () => { ++onlineRequest; panel.remove(); };
    panel.querySelector('.online-close').addEventListener('click', dismiss);
    panel.addEventListener('keydown', e => { if (e.key === 'Escape') { e.preventDefault(); dismiss(); } });
    const input = panel.querySelector('.online-query');
    input.value = normalizeArtworkTitle(detail.title || detail.name || detail.base);
    const source = panel.querySelector('.online-source');
    const results = panel.querySelector('.online-results');
    async function json(url) {
      const r = await fetch(url);
      if (!r.ok) throw new Error('HTTP ' + r.status + (r.status === 503 ? ' (TMDB_READ_ACCESS_TOKEN manquant)' : ''));
      return r.json();
    }
    async function loadGuideArtwork(title, provider) {
      const guideSource = provider === 'tvtv' || provider === 'gracenote' ? provider : 'grid';
      const tvtv = guideSource === 'tvtv';
      results.textContent = t('detail.searching');
      try {
        const data = await P.api('api/' + guideSource + '/suggestions?q=' + encodeURIComponent(title));
        if (!panel.isConnected || base !== currentBase || token !== onlineRequest || provider !== source.value || source.value !== provider) return;
        results.replaceChildren();
        if (!data.available) {
          const messageKey = tvtv && data.messageKey === 'tvtv.serviceUnavailable'
            ? 'detail.tvtvServiceUnavailable'
            : (tvtv ? 'detail.tvtvUnavailable' : guideSource === 'gracenote' ? 'detail.gracenoteUnavailable' : 'detail.gridUnavailable');
          results.textContent = t(messageKey);
          return;
        }
        const allItems = Array.isArray(data.suggestions) ? data.suggestions : [];
        if (!allItems.length) { results.textContent = t(tvtv ? 'detail.tvtvNoResults' : guideSource === 'gracenote' ? 'detail.gracenoteNoResults' : 'detail.gridNoResults'); return; }
        const oriented = await Promise.all(allItems.map(async item => ({
          item,
          orientation: await previewOrientation(item)
        })));
        if (!panel.isConnected || base !== currentBase || token !== onlineRequest || provider !== source.value || source.value !== provider) return;
        const items = oriented
          .filter(entry => entry.item && guideSuggestionAllowed(entry.item.url, kind, entry.orientation))
          .map(entry => entry.item);
        if (!items.length) { results.textContent = t('detail.guideNoKindResults'); return; }
        const gallery = document.createElement('div'); gallery.className = 'online-gallery';
        for (const item of items) {
          const choice = document.createElement('button'); choice.type = 'button'; choice.className = 'online-image';
          const preview = document.createElement('img'); preview.loading = 'lazy'; preview.alt = title; preview.src = item.preview;
          choice.appendChild(preview);
          const meta = document.createElement('span'); meta.className = 'online-image-meta';
          const when = String(item.lastSeen || '').replace('T', ' ');
          meta.textContent = t('detail.gridCount', { count: item.count || 0, s: (item.count || 0) > 1 ? 's' : '', last: when || '—' });
          choice.appendChild(meta);
          choice.addEventListener('click', async () => {
            if (readOnlyBlocked()) return;
            if (await confirmDialog(t('detail.confirmOnline'))) await importFromUrl(kind, item.url, null);
          });
          gallery.appendChild(choice);
        }
        results.appendChild(gallery);
      } catch (error) {
        if (panel.isConnected && token === onlineRequest) results.textContent = error.message;
      }
    }
    async function safeJson(url) {
      try {
        const r = await fetch(url);
        if (!r.ok) return null;
        return await r.json();
      } catch {
        return null;
      }
    }
    async function loadNextPvrGroups(title, kind) {
      const data = await safeJson('api/nextpvr/artwork?q=' + encodeURIComponent(title));
      if (!data || !data.available || !Array.isArray(data.results)) return [];
      const out = [];
      for (const group of data.results) {
        const items = (Array.isArray(group.images) ? group.images : [])
          .filter(im => im && im.type === kind && im.url && im.preview)
          .map(im => ({ url: im.url, preview: im.preview, meta: [group.plugin, im.size].filter(Boolean).join(' · ') || kind }));
        if (items.length) out.push({ label: (group.plugin || t('detail.sourceAuto')) + ' · ' + group.name, items });
      }
      return out;
    }
    async function loadTmdbGroups(title, kind) {
      if (kind === 'banner') return [];
      const search = await safeJson('api/tmdb/search?q=' + encodeURIComponent(title));
      const matches = (search && Array.isArray(search.results) ? search.results : [])
        .filter(x => x && (x.media_type === 'tv' || x.media_type === 'movie')).slice(0, 3);
      const out = [];
      for (const show of matches) {
        const images = await safeJson('api/tmdb/images?type=' + encodeURIComponent(show.media_type) + '&id=' + encodeURIComponent(show.id));
        if (!images) continue;
        const list = kind === 'poster' ? images.posters : images.backdrops;
        const items = (Array.isArray(list) ? list : []).filter(x => x && x.file_path).sort((a, b) => {
          const lang = x => x.iso_639_1 === 'fr' ? 2 : x.iso_639_1 === 'en' ? 1 : 0;
          return lang(b) - lang(a) || (b.width * b.height) - (a.width * a.height) || (b.vote_average || 0) - (a.vote_average || 0);
        }).slice(0, 8).map(x => ({
          url: 'https://image.tmdb.org/t/p/original' + x.file_path,
          preview: 'api/tmdb/preview?path=' + encodeURIComponent(x.file_path),
          meta: 'TMDB',
        }));
        const date = show.first_air_date || show.release_date || '';
        if (items.length) out.push({ label: 'TMDB · ' + (show.name || show.title) + (date ? ' (' + date.slice(0, 4) + ')' : '') + (kind === 'poster' ? '' : ' · ' + kind), items });
      }
      return out;
    }
    async function loadTvmazeGroups(title, kind) {
      const search = await safeJson('api/online/search?q=' + encodeURIComponent(title));
      const matches = (Array.isArray(search) ? search.map(x => x && x.show).filter(Boolean) : []).slice(0, 3);
      const wanted = kind === 'poster' ? ['poster'] : kind === 'banner' ? ['banner'] : ['background', 'banner'];
      const out = [];
      for (const show of matches) {
        const images = await safeJson('api/online/images?id=' + encodeURIComponent(show.id));
        if (!Array.isArray(images)) continue;
        const items = images.filter(x => x && x.resolutions?.original?.url && wanted.includes(x.type)).slice(0, 8).map(x => ({
          url: x.resolutions.original.url,
          preview: 'api/online/preview?url=' + encodeURIComponent(x.resolutions.medium?.url || x.resolutions.original.url),
          meta: 'TVmaze · ' + x.type,
        }));
        if (items.length) out.push({ label: 'TVmaze · ' + (show.name || ''), items });
      }
      return out;
    }
    async function loadGuideGroups(title, kind) {
      if (kind === 'banner') return [];
      const sources = [['gracenote', 'detail.sourceGracenote'], ['tvtv', 'detail.sourceTvtv'], ['grid', 'detail.sourceGrid']];
      const groups = await Promise.all(sources.map(async ([g, key]) => {
        const data = await safeJson('api/' + g + '/suggestions?q=' + encodeURIComponent(title));
        if (!data || !data.available || !Array.isArray(data.suggestions)) return null;
        const candidates = data.suggestions.filter(x => x && x.url && x.preview);
        const oriented = await Promise.all(candidates.map(async x => ({
          x,
          orientation: await previewOrientation(x)
        })));
        const items = oriented
          .filter(entry => guideSuggestionAllowed(entry.x.url, kind, entry.orientation))
          .map(entry => {
            const x = entry.x;
            const when = String(x.lastSeen || '').replace('T', ' ');
            return {
              url: x.url,
              preview: x.preview,
              meta: t('detail.gridCount', { count: x.count || 0, s: (x.count || 0) > 1 ? 's' : '', last: when || '—' }),
            };
          });
        return items.length ? { label: t(key) + ' · ' + t('detail.autoGuideGroup'), items } : null;
      }));
      return groups.filter(Boolean);
    }
    async function loadAuto(title, kind) {
      results.textContent = t('detail.searching');
      const settled = await Promise.allSettled([
        loadGuideGroups(title, kind),
        loadNextPvrGroups(title, kind),
        loadTmdbGroups(title, kind),
        loadTvmazeGroups(title, kind),
      ]);
      if (!panel.isConnected || base !== currentBase || token !== onlineRequest || source.value !== 'auto') return;
      results.replaceChildren();
      const groups = [];
      const seen = new Set();
      for (const result of settled) {
        if (result.status !== 'fulfilled' || !Array.isArray(result.value)) continue;
        for (const group of result.value) {
          const items = [];
          for (const item of group.items) {
            if (!item || !item.url || !item.preview || seen.has(item.url)) continue;
            seen.add(item.url);
            items.push(item);
          }
          if (items.length) groups.push({ label: group.label, items });
        }
      }
      if (!groups.length) { results.textContent = t('detail.autoNoResults'); return; }
      let total = 0;
      for (const group of groups) {
        if (total >= 60) break;
        const section = document.createElement('section'); section.className = 'online-group';
        const head = document.createElement('div'); head.className = 'online-group-head'; head.textContent = group.label; section.appendChild(head);
        const gallery = document.createElement('div'); gallery.className = 'online-gallery';
        for (const item of group.items) {
          if (total >= 60) break;
          total++;
          const choice = document.createElement('button'); choice.type = 'button'; choice.className = 'online-image';
          choice.title = item.meta || group.label;
          const preview = document.createElement('img'); preview.loading = 'lazy'; preview.alt = title; preview.src = item.preview;
          choice.appendChild(preview);
          if (item.meta) {
            const meta = document.createElement('span'); meta.className = 'online-image-meta'; meta.textContent = item.meta;
            choice.appendChild(meta);
          }
          choice.addEventListener('click', async () => {
            if (readOnlyBlocked()) return;
            if (await confirmDialog(t('detail.confirmOnline'))) await importFromUrl(kind, item.url, null);
          });
          gallery.appendChild(choice);
        }
        section.appendChild(gallery);
        results.appendChild(section);
      }
    }
    async function load() {
      const title = input.value.trim(); if (!title) return;
      const provider = source.value;
      if (provider === 'auto') { await loadAuto(title, kind); return; }
      if (provider === 'grid' || provider === 'tvtv' || provider === 'gracenote') { await loadGuideArtwork(title, provider); return; }
      results.textContent = t('detail.searching');
      try {
        const matches = provider === 'tmdb'
          ? (await json('api/tmdb/search?q=' + encodeURIComponent(title))).results.filter(x => x.media_type === 'tv' || x.media_type === 'movie')
          : (await json('api/online/search?q=' + encodeURIComponent(title))).map(x => x.show).filter(Boolean);
        if (!panel.isConnected || base !== currentBase || token !== onlineRequest || provider !== source.value) return;
        results.replaceChildren();
        if (!matches.length) { results.textContent = t('detail.noOnlineResults'); return; }
        for (const show of matches.slice(0, 12)) {
          const card = document.createElement('div'); card.className = 'online-card';
          const name = document.createElement('strong');
          const date = show.premiered || show.first_air_date || show.release_date || '';
          name.textContent = (show.name || show.title) + (date ? ' (' + date.slice(0, 4) + ')' : '') + (show.media_type ? ' · ' + show.media_type : '');
          card.appendChild(name);
          const button = document.createElement('button'); button.type = 'button'; button.className = 'btn btn-ghost btn-sm';
          button.textContent = t('detail.viewOnlineImages'); card.appendChild(button);
          button.addEventListener('click', async () => {
            button.disabled = true;
            try {
              const images = provider === 'tmdb'
                ? await json('api/tmdb/images?type=' + encodeURIComponent(show.media_type) + '&id=' + encodeURIComponent(show.id))
                : await json('api/online/images?id=' + encodeURIComponent(show.id));
              if (!panel.isConnected || base !== currentBase || token !== onlineRequest) return;
              const wanted = kind === 'poster' ? ['poster'] : kind === 'banner' ? ['banner'] : ['background','banner'];
              const gallery = document.createElement('div'); gallery.className = 'online-gallery';
              let choices;
              if (provider === 'tmdb') {
                const list = kind === 'poster' ? images.posters : images.backdrops;
                choices = (list || []).filter(x => x.file_path).sort((a,b) => {
                  const lang = x => x.iso_639_1 === 'fr' ? 2 : x.iso_639_1 === 'en' ? 1 : 0;
                  return lang(b)-lang(a) || (b.width*b.height)-(a.width*a.height) || (b.vote_average || 0)-(a.vote_average || 0);
                }).slice(0, 10).map(x => ({ url: 'https://image.tmdb.org/t/p/original' + x.file_path,
                  preview: 'api/tmdb/preview?path=' + encodeURIComponent(x.file_path) }));
              } else {
                choices = images.filter(x => x.resolutions?.original?.url && wanted.includes(x.type)).slice(0, 10)
                  .map(x => ({url: x.resolutions.original.url,
                    preview: 'api/online/preview?url=' + encodeURIComponent(x.resolutions.medium?.url || x.resolutions.original.url)}));
              }
              for (const item of choices) {
                const choice = document.createElement('button'); choice.type = 'button'; choice.className = 'online-image';
                const preview = document.createElement('img'); preview.loading = 'lazy'; preview.alt = show.name || show.title;
                preview.src = item.preview; choice.appendChild(preview);
                choice.addEventListener('click', async () => {
                  if (readOnlyBlocked()) return;
                  if (await confirmDialog(t('detail.confirmOnline'))) await importFromUrl(kind, item.url, null);
                });
                gallery.appendChild(choice);
              }
              if (!choices.length) gallery.textContent = t('detail.noOnlineResults');
              button.replaceWith(gallery);
            } catch (error) { button.disabled = false; toast(error.message, 'error'); }
          });
          results.appendChild(card);
        }
      } catch (error) { results.textContent = error.message; }
    }
    panel.querySelector('.online-go').addEventListener('click', load);
    source.addEventListener('change', load);
    input.addEventListener('keydown', e => { if (e.key === 'Enter') { e.preventDefault(); load(); } });
    input.focus(); load();
  }

  // ---------- listeners ----------

  const drawer = $('#drawer');
  const overlay = $('#drawerOverlay');

  if (overlay) overlay.addEventListener('click', () => close());

  if (drawer) {
    drawer.addEventListener('click', (e) => {
      const btn = e.target.closest('[data-action]');
      if (!btn) return;
      const action = btn.dataset.action;
      if (action === 'close-drawer') { close(); return; }
      if (action === 'search-online') { searchOnline(btn.dataset.kind); return; }
      if (action === 'delete-art') { deleteArt(btn.dataset.kind); return; }
      if (action === 'toggle-url') {
        const k = btn.dataset.kind;
        const form = drawer.querySelector(`.url-form[data-url-form="${k}"]`);
        if (!form) return;
        const willShow = form.hidden;
        $$('.url-form', drawer).forEach((f) => { if (f !== form) f.hidden = true; });
        form.hidden = !willShow;
        if (willShow) {
          const inp = form.querySelector('input');
          if (inp) setTimeout(() => inp.focus(), 30);
        }
        return;
      }
      if (action === 'catalog-fix') { catalogAction('fix'); return; }
      if (action === 'catalog-create') { catalogAction('create'); return; }
      if (action === 'catalog-delete') { catalogAction('delete'); return; }
      if (action === 'toggle-desc') {
        const p = $('#dDesc');
        if (!p) return;
        const clamped = p.classList.toggle('clamped');
        btn.textContent = clamped ? t('detail.readMore') : t('detail.showLess');
      }
    });

    drawer.addEventListener('submit', (e) => {
      const form = e.target.closest('.url-form');
      if (!form) return;
      e.preventDefault();
      const kind = form.dataset.urlForm;
      const input = form.querySelector('input');
      const url = ((input && input.value) || '').trim();
      if (!url) {
        toast(t('detail.urlRequired'), 'warn');
        if (input) input.focus();
        return;
      }
      if (!/^https?:\/\//i.test(url)) {
        toast(t('detail.urlScheme'), 'error');
        if (input) input.focus();
        return;
      }
      importFromUrl(kind, url, form);
    });

    drawer.addEventListener('change', (e) => {
      const inp = e.target.closest('[data-upload-kind]');
      if (!inp) return;
      const file = inp.files && inp.files[0];
      const kind = inp.dataset.uploadKind;
      inp.value = '';
      if (file) uploadArt(kind, file);
    });

    drawer.addEventListener('keydown', (e) => {
      if (e.key !== 'Enter' && e.key !== ' ') return;
      const label = e.target.closest && e.target.closest('label[data-upload-label]');
      if (!label) return;
      e.preventDefault();
      const inp = label.querySelector('input[type="file"]');
      if (inp) inp.click();
    });

    drawer.addEventListener('dragover', (e) => {
      const slot = e.target.closest && e.target.closest('.slot');
      if (!slot) return;
      e.preventDefault();
      slot.classList.add('drag-over');
    });
    drawer.addEventListener('dragleave', (e) => {
      const slot = e.target.closest && e.target.closest('.slot');
      if (slot && !slot.contains(e.relatedTarget)) slot.classList.remove('drag-over');
    });
    drawer.addEventListener('drop', (e) => {
      const slot = e.target.closest && e.target.closest('.slot');
      if (!slot) return;
      e.preventDefault();
      slot.classList.remove('drag-over');
      const file = e.dataTransfer && e.dataTransfer.files && e.dataTransfer.files[0];
      if (file) uploadArt(slot.dataset.kind, file);
    });
  }

  document.addEventListener('keydown', (e) => {
    if (e.key !== 'Escape') return;
    const dlg = $('#confirmDialog');
    if (dlg && dlg.open) return;
    if (drawer && drawer.classList.contains('open')) close();
  });

  window.Detail = {
    open,
    close,
    refresh,
    isOpen: () => !!(drawer && drawer.classList.contains('open')),
  };
})(window.P);

'use strict';
// Guide TV / EPG : configuration simplifiée TVTV.ca + acquisition automatique.
(function (P) {
  const el = (id) => document.getElementById(id);
  const dialog = el('epgDialog');
  if (!dialog) return;
  const t = (key, vars) => (window.I18n ? window.I18n.t(key, vars) : key);

  let config = null;
  let lineups = [];
  let lookupSeq = 0;
  let lookupTimer = null;
  let pollTimer = null;
  let saving = false;
  let sourceState = '';
  let sourcePathTried = '';
  let sourceCheckInFlight = false;

  const readonly = () => !!P.state.readOnly;
  const compactPostal = (value) => String(value || '').trim().replace(/\s+/g, '').toUpperCase();
  const receptionLabel = (value) => {
    if (value === 'iptv') return 'IPTV';
    return t('epg.' + value, {});
  };
  const formatDay = (value) => {
    const date = new Date(value);
    if (Number.isNaN(date.getTime())) return '—';
    return date.toLocaleDateString(P.lang() === 'fr' ? 'fr-CA' : 'en-CA', { day: 'numeric', month: 'short', year: 'numeric' });
  };
  const formatDateTime = (value) => {
    const date = new Date(value);
    if (Number.isNaN(date.getTime())) return '—';
    return date.toLocaleString(P.lang() === 'fr' ? 'fr-CA' : 'en-CA',
      { day: 'numeric', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' });
  };

  function setMessage(text, bad = false) {
    const target = el('epgMessage');
    target.textContent = text || '';
    target.classList.toggle('is-error', !!bad);
  }

  function setSourceStatus(key, path, bad) {
    const node = el('epgNextpvrSource');
    if (!node) return;
    if (!key) {
      node.hidden = true;
      node.textContent = '';
      node.classList.remove('is-error');
      return;
    }
    node.hidden = false;
    node.textContent = t(key, { path: path || '' });
    node.classList.toggle('is-error', !!bad);
  }

  function resetNextPvrSourceCheck() {
    sourceState = '';
    sourcePathTried = '';
  }

  function normalizeNextPvrSourcePath(value) {
    return String(value || '').replace(/\\/g, '/').replace(/\/+$/, '').toLowerCase();
  }

  function hasNextPvrXmltvSource(sources, path) {
    const wanted = normalizeNextPvrSourcePath(path);
    if (!wanted || !Array.isArray(sources)) return false;
    return sources.some((item) => {
      if (!item || typeof item.name !== 'string') return false;
      const name = item.name.trim();
      const match = /^XMLTV\s*\[(.*)\]$/i.exec(name);
      return normalizeNextPvrSourcePath(match ? match[1] : name) === wanted;
    });
  }

  async function nextPvrServiceCall(method, params) {
    let url = '../services/service?method=' + encodeURIComponent(method) + '&format=json';
    if (params) {
      Object.keys(params).forEach((key) => {
        url += '&' + encodeURIComponent(key) + '=' + encodeURIComponent(params[key]);
      });
    }
    const response = await fetch(url, {
      credentials: 'same-origin',
      cache: 'no-store',
      headers: { 'Accept': 'application/json' }
    });
    if (!response.ok) throw new Error('HTTP ' + response.status);
    const data = await response.json();
    if (data && typeof data === 'object' && !Array.isArray(data) && data.stat && data.stat !== 'ok')
      throw new Error(data.msg || data.stat);
    return data;
  }

  async function ensureNextPvrSource(data) {
    const path = data && data.tvtvXmltvPath ? String(data.tvtvXmltvPath) : '';
    if (!data || data.source !== 'tvtv' || !data.tvtvXmltvAvailable || !path) {
      resetNextPvrSourceCheck();
      setSourceStatus('');
      return;
    }
    if (sourceCheckInFlight) return;
    if (sourcePathTried === path && sourceState) return;
    sourceCheckInFlight = true;
    sourceState = 'checking';
    sourcePathTried = path;
    setSourceStatus('epg.nextpvrSourceChecking');
    try {
      let sources = await nextPvrServiceCall('setting.epg.sources');
      let present = hasNextPvrXmltvSource(sources, path);
      let added = false;
      if (!present && !readonly()) {
        await nextPvrServiceCall('setting.xmltv.addlineup', { url: path });
        sources = await nextPvrServiceCall('setting.epg.sources');
        present = hasNextPvrXmltvSource(sources, path);
        added = present;
      }
      if (present) {
        sourceState = added ? 'added' : 'present';
        setSourceStatus(added ? 'epg.nextpvrSourceAdded' : 'epg.nextpvrSourcePresent', path, false);
        if (added && typeof window.reloadEPGSources === 'function') {
          try { window.reloadEPGSources(); } catch (_) { /* ignore */ }
        }
      } else {
        sourceState = 'manual';
        setSourceStatus('epg.nextpvrSourceManual', path, true);
      }
    } catch (_) {
      sourceState = 'manual';
      setSourceStatus('epg.nextpvrSourceManual', path, true);
    } finally {
      sourceCheckInFlight = false;
    }
  }

  function syncSource() {
    const source = el('epgSource').value || 'tvtv';
    const tvtv = source === 'tvtv';
    el('epgTvtvFields').hidden = !tvtv;
    el('epgTvtvHint').hidden = !tvtv;
    el('epgLocalPanel').hidden = tvtv;
    if (!tvtv) setSourceStatus('');
    el('epgSave').textContent = t(tvtv ? 'epg.save' : 'epg.saveLocal');
    updateControls();
  }

  function updateControls() {
    const ro = readonly();
    const source = el('epgSource').value || 'tvtv';
    for (const id of ['epgEnabled', 'epgSource', 'epgPostal', 'epgReception', 'epgAutoTime', 'epgFile'])
      el(id).disabled = ro;
    el('epgLineup').disabled = ro || source !== 'tvtv' || lineups.length === 0;
    el('epgSave').disabled = ro || saving;
    el('epgImport').disabled = ro || saving || source !== 'local' || !el('epgEnabled').checked;
  }

  function selectedProvider() {
    const index = el('epgLineup').value;
    if (index === '' || !lineups[Number(index)]) return null;
    return lineups[Number(index)];
  }

  function providerLabel(provider) {
    const name = provider.name || provider.lineupId;
    const place = provider.location ? ' — ' + provider.location : '';
    const type = provider.type === 'OTA' ? '' : '';
    return name + place + type;
  }

  function resetLineupSelect(messageKey) {
    const select = el('epgLineup');
    const option = document.createElement('option');
    option.value = '';
    option.textContent = t(messageKey || 'epg.lineupEmpty');
    select.replaceChildren(option);
    select.disabled = true;
  }

  function selectLineup(preferred) {
    const select = el('epgLineup');
    select.replaceChildren();
    const placeholder = document.createElement('option');
    placeholder.value = '';
    placeholder.textContent = lineups.length > 1 ? t('epg.lineupChoose') : t('epg.lineupEmpty');
    select.appendChild(placeholder);
    lineups.forEach((provider, index) => {
      const option = document.createElement('option');
      option.value = String(index);
      option.textContent = providerLabel(provider);
      select.appendChild(option);
    });
    const match = (wanted) => {
      if (!wanted || !wanted.lineupId) return -1;
      return lineups.findIndex((p) =>
        p.lineupId === wanted.lineupId &&
        (!wanted.headendId || p.headendId === wanted.headendId) &&
        (!wanted.device || wanted.device === undefined || p.device === wanted.device));
    };
    let index = match(preferred);
    if (index < 0 && lineups.length === 1) index = 0;
    select.value = index >= 0 ? String(index) : '';
    const hint = el('epgLineupHint');
    const chosen = selectedProvider();
    if (lineups.length === 0) {
      hint.textContent = t('epg.lineupNone');
      hint.classList.add('is-error');
    } else if (chosen) {
      hint.textContent = t('epg.lineupReady', { id: chosen.lineupId });
      hint.classList.remove('is-error');
    } else {
      hint.textContent = t('epg.lineupChooseHint');
      hint.classList.remove('is-error');
    }
  }

  async function lookupLineups() {
    const postal = el('epgPostal').value.trim();
    const reception = el('epgReception').value;
    const seq = ++lookupSeq;
    const prior = selectedProvider();
    const saved = config && config.source === 'tvtv' &&
      compactPostal(config.postalCode) === compactPostal(postal) && config.reception === reception
      ? { lineupId: config.lineupId, headendId: config.headendId, device: config.device }
      : null;
    const hint = el('epgLineupHint');
    if (!postal || !reception) {
      lineups = [];
      resetLineupSelect();
      hint.textContent = t('epg.lineupHint');
      hint.classList.remove('is-error');
      updateControls();
      return;
    }
    el('epgLineup').disabled = true;
    hint.textContent = t('epg.lineupLoading');
    hint.classList.remove('is-error');
    try {
      const data = await P.api('api/epg/providers?postalCode=' + encodeURIComponent(postal) +
        '&reception=' + encodeURIComponent(reception));
      if (seq !== lookupSeq) return;
      lineups = Array.isArray(data.providers) ? data.providers : [];
      selectLineup(prior || saved);
      if (lineups.length === 0 && data.notice) {
        hint.textContent = data.notice;
        hint.classList.add('is-error');
      }
    } catch (err) {
      if (seq !== lookupSeq) return;
      if (saved && saved.lineupId) {
        lineups = [{
          lineupId: saved.lineupId,
          headendId: saved.headendId,
          device: saved.device,
          type: config.lineupType || '',
          name: config.lineupName || config.provider || saved.lineupId,
          location: ''
        }];
        selectLineup(saved);
        hint.textContent = t('epg.lineupOffline');
        hint.classList.add('is-error');
      } else {
        lineups = [];
        resetLineupSelect();
        hint.textContent = err.message;
        hint.classList.add('is-error');
      }
    } finally {
      if (seq === lookupSeq) updateControls();
    }
  }

  function scheduleLookup(delay) {
    clearTimeout(lookupTimer);
    lookupTimer = setTimeout(() => { lookupLineups(); }, delay);
  }

  function row(list, label, value) {
    if (value === undefined || value === null || value === '' || value === '—') return;
    const dt = document.createElement('dt');
    dt.textContent = label;
    const dd = document.createElement('dd');
    dd.textContent = value;
    list.append(dt, dd);
  }

  function renderProgress(guide, available) {
    const progress = el('epgProgress');
    const bar = el('epgProgressBar');
    const message = el('epgStatusMessage');
    const running = !!(guide && guide.running);
    progress.hidden = !running;
    const percent = Math.max(0, Math.min(100, Number(guide && guide.percent) || 0));
    bar.style.width = percent + '%';
    message.classList.remove('is-error');
    if (running) {
      const detail = guide.total ? ' (' + guide.completed + '/' + guide.total + ')' : '';
      message.textContent = (guide.detail || t('epg.statusDownloading')) + detail;
    } else if (guide && guide.error) {
      message.textContent = guide.error;
      message.classList.add('is-error');
    } else if (available) {
      message.textContent = t('epg.statusReady');
    } else {
      message.textContent = t('epg.statusEmpty');
    }
  }

  function renderStatus(data) {
    config = data;
    const guide = data.guide || {};
    const list = el('epgStatusList');
    list.replaceChildren();
    row(list, t('epg.statusSource'), data.source === 'tvtv' ? t('epg.sourceTvtv') : t('epg.sourceLocal'));
    if (data.source === 'tvtv') {
      row(list, t('epg.statusLineup'), data.lineupName || guide.lineupName || data.provider || data.lineupId || '—');
      if (data.postalCode)
        row(list, t('epg.statusZone'), data.postalCode + (data.reception ? ' · ' + receptionLabel(data.reception) : ''));
      if (guide.channels) row(list, t('epg.statusChannels'), P.fmtNum(guide.channels));
      if (guide.programmes) row(list, t('epg.statusProgrammes'), P.fmtNum(guide.programmes));
      if (guide.coverageStart && guide.coverageEnd)
        row(list, t('epg.statusPeriod'), formatDay(guide.coverageStart) + ' → ' + formatDay(guide.coverageEnd));
    } else if (guide.channels) {
      row(list, t('epg.statusChannels'), P.fmtNum(guide.channels));
      row(list, t('epg.statusProgrammes'), P.fmtNum(guide.programmes));
    }
    row(list, t('epg.statusUpdated'), guide.updatedUtc ? formatDateTime(guide.updatedUtc) : t('epg.statusNever'));
    if (guide.available && guide.bytes) row(list, t('epg.statusSize'), P.fmtBytes(guide.bytes));

    const download = el('epgDownload');
    const canDownload = !!(data.enabled && data.xmltvAvailable);
    download.hidden = !canDownload;
    if (canDownload) {
      download.href = 'api/epg/xmltv?source=' + encodeURIComponent(data.source || 'tvtv');
      download.download = data.guideFile || 'guide.xml';
    }
    renderProgress(guide, !!(data.enabled && data.xmltvAvailable));
    if (data.source === 'tvtv') ensureNextPvrSource(data);
    else setSourceStatus('');
  }

  function stopPolling() {
    if (pollTimer) { clearTimeout(pollTimer); pollTimer = null; }
  }

  function schedulePoll() {
    stopPolling();
    pollTimer = setTimeout(pollOnce, 1200);
  }

  async function pollOnce() {
    pollTimer = null;
    if (!dialog.open) return;
    try {
      const data = await P.api('api/epg/config');
      const wasRunning = !!(config && config.guide && config.guide.running);
      renderStatus(data);
      if (data.guide && data.guide.running) {
        schedulePoll();
      } else if (wasRunning) {
        if (data.guide && data.guide.error) setMessage(data.guide.error, true);
        else if (data.guide && data.guide.available) setMessage(t('epg.statusDownloaded'));
        window.dispatchEvent(new Event('epg:changed'));
      }
    } catch (err) {
      setMessage(err.message, true);
      if (dialog.open) schedulePoll();
    }
  }

  function fillForm(data) {
    el('epgEnabled').checked = !!data.enabled;
    el('epgSource').value = data.source === 'local' ? 'local' : 'tvtv';
    el('epgPostal').value = data.postalCode || '';
    el('epgReception').value = data.reception || '';
    el('epgAutoTime').value = data.autoUpdateTime || '';
    syncSource();
  }

  async function load() {
    stopPolling();
    try {
      const data = await P.api('api/epg/config');
      config = data;
      fillForm(data);
      renderStatus(data);
      await lookupLineups();
      if (data.guide && data.guide.running) schedulePoll();
      setMessage('');
    } catch (err) {
      setMessage(err.message, true);
    }
  }

  function openDialog() {
    if (!dialog.open) dialog.showModal();
    load();
  }

  let autoOpened = false;
  function openFromQuery() {
    if (autoOpened) return;
    let requested = false;
    try {
      const params = new URLSearchParams(window.location.search);
      requested = params.get('open') === 'epg' || window.location.hash === '#epg';
    } catch (_) { /* URLSearchParams indisponible */ }
    if (!requested) return;
    autoOpened = true;
    openDialog();
  }
  window.addEventListener('portal:ready', openFromQuery);
  if (P.state && P.state.authed) openFromQuery();

  const btnEpg = el('btnEpg');
  if (btnEpg) btnEpg.addEventListener('click', openDialog);
  el('closeEpg').addEventListener('click', () => { stopPolling(); dialog.close(); });
  el('epgClose').addEventListener('click', () => { stopPolling(); dialog.close(); });
  dialog.addEventListener('click', (event) => {
    if (event.target === dialog) { stopPolling(); dialog.close(); }
  });
  el('epgSource').addEventListener('change', () => {
    syncSource();
    if (el('epgSource').value === 'tvtv') {
      lookupLineups();
      if (config) ensureNextPvrSource(config);
    }
  });
  el('epgEnabled').addEventListener('change', updateControls);
  el('epgPostal').addEventListener('input', () => scheduleLookup(450));
  el('epgReception').addEventListener('change', () => { clearTimeout(lookupTimer); lookupLineups(); });

  function browserTimeZone() {
    try { return Intl.DateTimeFormat().resolvedOptions().timeZone || ''; } catch (_) { return ''; }
  }

  el('epgForm').addEventListener('submit', async (event) => {
    event.preventDefault();
    if (readonly() || saving) return;
    const source = el('epgSource').value || 'tvtv';
    const enabled = el('epgEnabled').checked;
    const postal = el('epgPostal').value.trim();
    const reception = el('epgReception').value;
    const autoUpdateTime = el('epgAutoTime').value || '';
    let chosen = selectedProvider();
    if (source === 'tvtv' && enabled) {
      if (!postal) { setMessage(t('epg.needPostal'), true); el('epgPostal').focus(); return; }
      if (!reception) { setMessage(t('epg.needReception'), true); el('epgReception').focus(); return; }
      if (!chosen && reception !== 'antenna') {
        setMessage(t('epg.needLineup'), true); el('epgLineup').focus(); return;
      }
    }
    const body = {
      enabled,
      source,
      postalCode: postal,
      reception,
      provider: chosen ? chosen.name : (reception === 'antenna' ? 'Antenne locale (OTA)' : ''),
      lineupId: chosen ? chosen.lineupId : '',
      headendId: chosen ? chosen.headendId : '',
      device: chosen ? chosen.device : '',
      lineupType: chosen ? chosen.type : (reception === 'antenna' ? 'OTA' : ''),
      lineupName: chosen ? chosen.name : (reception === 'antenna' ? 'Antenne locale (OTA)' : ''),
      days: 14,
      autoUpdateTime: source === 'tvtv' ? autoUpdateTime : '',
      autoUpdateTimeZone: source === 'tvtv' && autoUpdateTime ? browserTimeZone() : ''
    };
    saving = true;
    updateControls();
    setMessage(t('epg.saving'));
    try {
      const result = await P.api('api/epg/config', { method: 'POST', body });
      config = result;
      resetNextPvrSourceCheck();
      fillForm(result);
      renderStatus(result);
      if (result.guide && result.guide.running) {
        setMessage(t('epg.savedAuto'));
        schedulePoll();
      } else {
        setMessage(t('epg.saved'));
        window.dispatchEvent(new Event('epg:changed'));
      }
      if (result.source === 'tvtv') lookupLineups();
    } catch (err) {
      setMessage(err.message, true);
    } finally {
      saving = false;
      updateControls();
    }
  });

  el('epgImport').addEventListener('click', async () => {
    const file = el('epgFile').files[0];
    if (!file || readonly() || !el('epgEnabled').checked || el('epgSource').value !== 'local') return;
    if (file.size > 2 * 1024 * 1024) { setMessage(t('epg.tooLarge'), true); return; }
    setMessage(t('epg.importing'));
    try {
      const response = await fetch('api/epg/import', {
        method: 'POST', credentials: 'same-origin',
        headers: {
          'Content-Type': 'application/json',
          'X-Portal-Action': '1',
          'X-Portal-Lang': P.lang()
        },
        body: await file.arrayBuffer(),
      });
      const result = await response.json();
      if (!response.ok) throw new Error(result.error || 'HTTP ' + response.status);
      setMessage(t('epg.imported'));
      await load();
    } catch (err) {
      setMessage(err.message, true);
    }
  });
})(window.P);

'use strict';
// Embedded Guide TV / EPG panel injected into NextPVR's /epg.html (Settings -> Guide).
(function () {
  const root = document.getElementById('nextpvr-epg-section');
  if (!root) return;
  const el = (id) => document.getElementById(id);
  const i18nNode = document.getElementById('nextpvr-epg-i18n');
  let dict = {};
  try { dict = JSON.parse(i18nNode ? i18nNode.textContent : '{}'); } catch (_) { dict = {}; }

  let currentLang = 'fr';
  let config = null;
  let lineups = [];
  let lookupSeq = 0;
  let lookupTimer = null;
  let pollTimer = null;
  let saving = false;
  let readOnly = false;
  let sourceState = '';
  let sourcePathTried = '';
  let sourceCheckInFlight = false;

  function uiLang() {
    try {
      const preferred = window.localStorage ? window.localStorage.getItem('preferredLanguage') : null;
      if (preferred == null) return 'en';
      const value = String(preferred).replace(/^\s+|\s+$/g, '').toLowerCase();
      return (value === '' || value === 'default' || value === 'english') ? 'en' : 'fr';
    } catch (_) {
      return 'en';
    }
  }

  function t(key, vars) {
    const table = dict[currentLang] || dict.en || {};
    let text = table[key] != null ? table[key] : key;
    if (vars) {
      Object.keys(vars).forEach((name) => {
        text = text.replace('{' + name + '}', String(vars[name]));
      });
    }
    return text;
  }

  function selectedFile() {
    const input = el('apEpgFile');
    return input && input.files && input.files[0] ? input.files[0] : null;
  }

  function updateFileName() {
    const nameNode = el('apEpgFileName');
    if (!nameNode) return;
    const file = selectedFile();
    nameNode.textContent = file ? file.name : t('epg.noFile');
  }

  function applyLanguage() {
    currentLang = uiLang();
    root.setAttribute('data-ap-lang', currentLang);
    const nodes = root.querySelectorAll('[data-ap-en][data-ap-fr]');
    for (let i = 0; i < nodes.length; i++) {
      const value = nodes[i].getAttribute('data-ap-' + currentLang);
      if (value != null) nodes[i].textContent = value;
    }
    updateFileName();
  }

  function locale() { return currentLang === 'fr' ? 'fr-CA' : 'en-CA'; }
  function formatDay(value) {
    const date = new Date(value);
    if (Number.isNaN(date.getTime())) return '—';
    return date.toLocaleDateString(locale(), { day: 'numeric', month: 'short', year: 'numeric' });
  }
  function formatDateTime(value) {
    const date = new Date(value);
    if (Number.isNaN(date.getTime())) return '—';
    return date.toLocaleString(locale(), { day: 'numeric', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' });
  }
  function formatNumber(n) { return (Number(n) || 0).toLocaleString(locale()); }
  function formatBytes(n) {
    if (n == null || Number.isNaN(Number(n))) return '—';
    n = Number(n);
    if (n < 1024) return n + ' ' + t('unit.b');
    if (n < 1024 * 1024) return (n / 1024).toFixed(n < 10240 ? 1 : 0) + ' ' + t('unit.kb');
    if (n < 1024 * 1024 * 1024) return (n / 1048576).toFixed(1) + ' ' + t('unit.mb');
    return (n / 1073741824).toFixed(2) + ' ' + t('unit.gb');
  }

  function receptionLabel(value) {
    if (value === 'iptv') return 'IPTV';
    return t('epg.' + value);
  }

  async function api(path, opts) {
    opts = opts || {};
    const method = opts.method || 'GET';
    const init = { method: method, credentials: 'same-origin', headers: { 'X-Portal-Lang': currentLang } };
    if (opts.headers) {
      Object.keys(opts.headers).forEach((name) => { init.headers[name] = opts.headers[name]; });
    }
    if (opts.rawBody !== undefined) {
      init.body = opts.rawBody;
      if (!init.headers['Content-Type']) init.headers['Content-Type'] = 'application/json';
    } else if (opts.body !== undefined) {
      init.body = JSON.stringify(opts.body);
      init.headers['Content-Type'] = 'application/json';
    }
    if (method !== 'GET' && method !== 'HEAD') init.headers['X-Portal-Action'] = '1';
    let response;
    try {
      response = await fetch('artwork-portal/api/' + path, init);
    } catch (_) {
      throw new Error(t('common.serverUnreachable'));
    }
    let data = null;
    try { data = await response.json(); } catch (_) { data = null; }
    if (!response.ok) throw new Error((data && data.error) || ('HTTP ' + response.status));
    return data;
  }

  function setSourceStatus(key, path, bad) {
    const node = el('apEpgNextpvrSource');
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
      if (!present && !readOnly) {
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

  function setMessage(text, bad) {
    const target = el('apEpgMessage');
    if (!target) return;
    target.textContent = text || '';
    target.classList.toggle('is-error', !!bad);
  }

  function syncSource() {
    const source = el('apEpgSource').value || 'tvtv';
    const tvtv = source === 'tvtv';
    el('apEpgTvtvFields').hidden = !tvtv;
    el('apEpgTvtvHint').hidden = !tvtv;
    el('apEpgSchedule').hidden = !tvtv;
    el('apEpgLocalPanel').hidden = tvtv;
    if (!tvtv) setSourceStatus('');
    el('apEpgSave').textContent = t(tvtv ? 'epg.save' : 'epg.saveLocal');
    updateControls();
  }

  function updateControls() {
    const source = el('apEpgSource').value || 'tvtv';
    const ids = ['apEpgEnabled', 'apEpgSource', 'apEpgPostal', 'apEpgReception', 'apEpgAutoTime', 'apEpgFile'];
    for (let i = 0; i < ids.length; i++) {
      const node = el(ids[i]);
      if (node) node.disabled = readOnly;
    }
    const fileButton = el('apEpgFileButton');
    if (fileButton) {
      fileButton.classList.toggle('disabled', readOnly);
      fileButton.setAttribute('aria-disabled', readOnly ? 'true' : 'false');
      fileButton.tabIndex = readOnly ? -1 : 0;
    }
    el('apEpgLineup').disabled = readOnly || source !== 'tvtv' || lineups.length === 0;
    el('apEpgSave').disabled = readOnly || saving;
    el('apEpgImport').disabled = readOnly || saving || source !== 'local' || !el('apEpgEnabled').checked;
  }

  function selectedProvider() {
    const index = el('apEpgLineup').value;
    if (index === '' || !lineups[Number(index)]) return null;
    return lineups[Number(index)];
  }

  function providerLabel(provider) {
    const name = provider.name || provider.lineupId;
    return name + (provider.location ? ' — ' + provider.location : '');
  }

  function resetLineupSelect(messageKey) {
    const select = el('apEpgLineup');
    const option = document.createElement('option');
    option.value = '';
    option.textContent = t(messageKey || 'epg.lineupEmpty');
    select.replaceChildren(option);
    select.disabled = true;
  }

  function selectLineup(preferred) {
    const select = el('apEpgLineup');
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
    const hint = el('apEpgLineupHint');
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
    const postal = el('apEpgPostal').value.trim();
    const reception = el('apEpgReception').value;
    const seq = ++lookupSeq;
    const prior = selectedProvider();
    const saved = config && config.source === 'tvtv' &&
      String(config.postalCode || '').replace(/\s+/g, '').toUpperCase() === postal.replace(/\s+/g, '').toUpperCase() &&
      config.reception === reception
      ? { lineupId: config.lineupId, headendId: config.headendId, device: config.device }
      : null;
    const hint = el('apEpgLineupHint');
    if (!postal || !reception) {
      lineups = [];
      resetLineupSelect();
      hint.textContent = t('epg.lineupHint');
      hint.classList.remove('is-error');
      updateControls();
      return;
    }
    el('apEpgLineup').disabled = true;
    hint.textContent = t('epg.lineupLoading');
    hint.classList.remove('is-error');
    try {
      const data = await api('epg/providers?postalCode=' + encodeURIComponent(postal) +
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
    const progress = el('apEpgProgress');
    const bar = el('apEpgProgressBar');
    const message = el('apEpgStatusMessage');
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
    const list = el('apEpgStatusList');
    list.replaceChildren();
    row(list, t('epg.statusSource'), data.source === 'tvtv' ? t('epg.sourceTvtv') : t('epg.sourceLocal'));
    if (data.source === 'tvtv') {
      row(list, t('epg.statusLineup'), data.lineupName || guide.lineupName || data.provider || data.lineupId || '—');
      if (data.postalCode) {
        row(list, t('epg.statusZone'), data.postalCode + (data.reception ? ' · ' + receptionLabel(data.reception) : ''));
      }
      if (guide.channels) row(list, t('epg.statusChannels'), formatNumber(guide.channels));
      if (guide.programmes) row(list, t('epg.statusProgrammes'), formatNumber(guide.programmes));
      if (guide.coverageStart && guide.coverageEnd) {
        row(list, t('epg.statusPeriod'), formatDay(guide.coverageStart) + ' → ' + formatDay(guide.coverageEnd));
      }
    } else {
      if (guide.channels) row(list, t('epg.statusChannels'), formatNumber(guide.channels));
      if (guide.programmes) row(list, t('epg.statusProgrammes'), formatNumber(guide.programmes));
    }
    row(list, t('epg.statusUpdated'), guide.updatedUtc ? formatDateTime(guide.updatedUtc) : t('epg.statusNever'));
    if (guide.available && guide.bytes) row(list, t('epg.statusSize'), formatBytes(guide.bytes));

    const download = el('apEpgDownload');
    const canDownload = !!(data.enabled && data.xmltvAvailable);
    download.hidden = !canDownload;
    if (canDownload) {
      download.href = 'artwork-portal/api/epg/xmltv?source=' + encodeURIComponent(data.source || 'tvtv');
      download.download = data.guideFile || 'guide.xml';
    }
    renderProgress(guide, canDownload);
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
    try {
      const data = await api('epg/config');
      const wasRunning = !!(config && config.guide && config.guide.running);
      renderStatus(data);
      if (data.guide && data.guide.running) {
        schedulePoll();
      } else if (wasRunning) {
        if (data.guide && data.guide.error) setMessage(data.guide.error, true);
        else if (data.guide && data.guide.available) setMessage(t('epg.statusDownloaded'));
      }
    } catch (err) {
      setMessage(err.message, true);
      schedulePoll();
    }
  }

  function fillForm(data) {
    el('apEpgEnabled').checked = !!data.enabled;
    el('apEpgSource').value = data.source === 'local' ? 'local' : 'tvtv';
    el('apEpgPostal').value = data.postalCode || '';
    el('apEpgReception').value = data.reception || '';
    el('apEpgAutoTime').value = data.autoUpdateTime || '';
    syncSource();
  }

  async function load() {
    stopPolling();
    try {
      const me = await api('me');
      readOnly = !!(me && me.readOnly);
      const data = await api('epg/config');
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

  function browserTimeZone() {
    try { return Intl.DateTimeFormat().resolvedOptions().timeZone || ''; } catch (_) { return ''; }
  }

  el('apEpgSource').addEventListener('change', () => {
    syncSource();
    if (el('apEpgSource').value === 'tvtv') {
      lookupLineups();
      if (config) ensureNextPvrSource(config);
    }
  });
  el('apEpgEnabled').addEventListener('change', updateControls);
  el('apEpgPostal').addEventListener('input', () => scheduleLookup(450));
  el('apEpgReception').addEventListener('change', () => { clearTimeout(lookupTimer); lookupLineups(); });

  el('apEpgForm').addEventListener('submit', async (event) => {
    event.preventDefault();
    if (readOnly || saving) return;
    const source = el('apEpgSource').value || 'tvtv';
    const enabled = el('apEpgEnabled').checked;
    const postal = el('apEpgPostal').value.trim();
    const reception = el('apEpgReception').value;
    const autoUpdateTime = el('apEpgAutoTime').value || '';
    let chosen = selectedProvider();
    if (source === 'tvtv' && enabled) {
      if (!postal) { setMessage(t('epg.needPostal'), true); el('apEpgPostal').focus(); return; }
      if (!reception) { setMessage(t('epg.needReception'), true); el('apEpgReception').focus(); return; }
      if (!chosen && reception !== 'antenna') {
        setMessage(t('epg.needLineup'), true); el('apEpgLineup').focus(); return;
      }
    }
    const body = {
      enabled: enabled,
      source: source,
      postalCode: postal,
      reception: reception,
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
      const result = await api('epg/config', { method: 'POST', body: body });
      config = result;
      resetNextPvrSourceCheck();
      fillForm(result);
      renderStatus(result);
      if (result.guide && result.guide.running) {
        setMessage(t('epg.savedAuto'));
        schedulePoll();
      } else {
        setMessage(t('epg.saved'));
      }
      if (result.source === 'tvtv') lookupLineups();
    } catch (err) {
      setMessage(err.message, true);
    } finally {
      saving = false;
      updateControls();
    }
  });

  el('apEpgFile').addEventListener('change', updateFileName);
  el('apEpgFileButton').addEventListener('keydown', (event) => {
    if (event.key !== 'Enter' && event.key !== ' ') return;
    event.preventDefault();
    if (!readOnly) el('apEpgFile').click();
  });

  el('apEpgImport').addEventListener('click', async () => {
    const file = el('apEpgFile').files[0];
    if (!file || readOnly || saving || !el('apEpgEnabled').checked || el('apEpgSource').value !== 'local') return;
    if (file.size > 2 * 1024 * 1024) { setMessage(t('epg.tooLarge'), true); return; }
    setMessage(t('epg.importing'));
    try {
      const bytes = await file.arrayBuffer();
      await api('epg/import', { method: 'POST', rawBody: bytes, headers: { 'Content-Type': 'application/json' } });
      await load();
      setMessage(t('epg.imported'));
    } catch (err) {
      setMessage(err.message, true);
    }
  });

  function init() {
    if (window.__apNextpvrEpgWired) return;
    window.__apNextpvrEpgWired = true;
    applyLanguage();
    load();
  }

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', init);
  } else {
    init();
  }
  window.addEventListener('load', applyLanguage);
})();

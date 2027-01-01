'use strict';
// Guide TV / EPG : configuration simplifiée TVTV.ca + acquisition automatique.
(function (P) {
  const el = (id) => document.getElementById(id);
  const dialog = el('epgDialog');
  if (!dialog) return;
  const t = (key, vars) => (window.I18n ? window.I18n.t(key, vars) : key);

  let config = null;
  let lineups = [];
  let channels = [];
  let channelAssociations = [];
  let channelListSource = '';
  const pendingChannelSelections = new Map();
  const pendingChannelModes = new Map();
  let channelSelectionBeforeAll = null;
  let hideUnselected = false;
  let lastChannelMode = 'active';
  let channelLoadSeq = 0;
  let sourceLoadSeq = 0;
  let lookupSeq = 0;
  let lookupTimer = null;
  let pollTimer = null;
  let saving = false;
  let sourceLoading = false;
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

  function clampGracenoteDetailDays() {
    const daysSelect = el('epgGracenoteDays');
    const detailSelect = el('epgGracenoteDetailDays');
    if (!daysSelect || !detailSelect) return;
    const days = [7, 10, 14].includes(Number(daysSelect.value)) ? Number(daysSelect.value) : 14;
    const max = Math.min(days, 14);
    for (const option of Array.from(detailSelect.options)) {
      const allowed = Number(option.value) <= max;
      option.disabled = !allowed;
      option.hidden = !allowed;
    }
    const allowedValues = [1, 7, 14].filter((value) => value <= max);
    let detail = Number(detailSelect.value);
    if (!allowedValues.includes(detail)) {
      detail = allowedValues.length ? allowedValues[allowedValues.length - 1] : 1;
    }
    detailSelect.value = String(detail);
  }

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

  function channelMode() {
    return el('epgChannelModeSelected').checked ? 'selected'
      : el('epgChannelModeAll').checked ? 'all'
      : 'active';
  }

  function selectedChannelIds() {
    return Array.from(el('epgChannelList').querySelectorAll('input[type="checkbox"]:checked'))
      .map((input) => input.value);
  }

  async function handleChannelModeChange() {
    const mode = channelMode();
    const source = el('epgSource').value || 'tvtv';
    const inputs = Array.from(el('epgChannelList').querySelectorAll('input[type="checkbox"]'));

    if (lastChannelMode === 'selected') {
      const manual = selectedChannelIds();
      pendingChannelSelections.set(source, manual);
      channelSelectionBeforeAll = [...manual];
    }

    if (channelListSource)
      pendingChannelModes.set(channelListSource, mode);

    if (mode === 'all') {
      inputs.forEach((input) => { input.checked = true; });
    } else if (mode === 'selected') {
      const remembered = pendingChannelSelections.get(source);
      const saved = new Set(
        remembered !== undefined
          ? remembered
          : (config && config.source === source ? (config.selectedChannels || []) : [])
      );
      inputs.forEach((input) => { input.checked = saved.has(input.value); });
    } else if (mode === 'active') {
      inputs.forEach((input) => { input.checked = false; });
    }

    lastChannelMode = mode;
    updateControls();

    if (mode === 'active') await applyActiveAssociations(source, channelLoadSeq);
  }

  async function applyActiveAssociations(source, seq) {
    const list = el('epgChannelList');

    function current() {
      return seq === channelLoadSeq &&
        source === (el('epgSource').value || 'tvtv') &&
        source === channelListSource &&
        channelMode() === 'active';
    }

    if (!current()) return;

    const inputs = Array.from(list.querySelectorAll('input[type="checkbox"]'));
    // Échec fermé : aucune sélection complète par défaut.
    inputs.forEach((input) => { input.checked = false; });
    updateChannelSummary();

    try {
      const data = await P.api('api/epg/associations');
      if (!current()) return;
      if (!data || data.available !== true || !Array.isArray(data.channels))
        throw new Error(t('epg.activeChannelsError'));

      channelAssociations = data.channels;
      const activeIds = new Set(
        data.channels
          .filter((item) => item && item.source === source && typeof item.mappingId === 'string')
          .map((item) => item.mappingId.trim())
          .filter(Boolean)
      );
      inputs.forEach((input) => { input.checked = activeIds.has(input.value); });
      updateChannelSummary();
    } catch (err) {
      if (!current()) return;
      inputs.forEach((input) => { input.checked = false; });
      updateChannelSummary();
      const message = el('epgChannelMessage');
      if (message) {
        message.textContent = (err && err.message) || t('epg.activeChannelsError');
        message.classList.add('is-error');
      }
    }
  }

  function rememberChannelSelection() {
    if (!channelListSource) return;

    const mode = channelMode();
    pendingChannelModes.set(channelListSource, mode);

    if (mode === 'selected')
      pendingChannelSelections.set(channelListSource, selectedChannelIds());
  }

  function activeChannelIds() {
    const source = el('epgSource').value || 'tvtv';

    return new Set(
      channelAssociations
        .filter(item => item.source === source && item.mappingId)
        .map(item => item.mappingId)
    );
  }

  function normalizeChannelSearch(value) {
    return String(value || '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLocaleLowerCase();
  }

  function channelNumericId(channel) {
    if (channel && channel.channelId != null && String(channel.channelId).trim())
      return String(channel.channelId).trim();
    const id = String(channel && channel.id || '').trim();
    const gracenote = /\.(\d+)\.gracenote\.com$/i.exec(id);
    if (gracenote) return gracenote[1];
    const trailing = /(\d+)$/.exec(id);
    return trailing ? trailing[1] : id;
  }

  function channelLogoUrl(channel) {
    return String(channel && channel.logo || '').trim();
  }

  function updateHideUnselectedButton() {
    const button = el('epgHideUnselected');
    if (!button) return;
    const key = hideUnselected ? 'epg.showUnselected' : 'epg.hideUnselected';
    button.dataset.i18n = key;
    button.textContent = t(key);
    button.setAttribute('aria-pressed', hideUnselected ? 'true' : 'false');
  }

  function updateChannelSummary() {
    const list = el('epgChannelList');
    const query = normalizeChannelSearch(el('epgChannelFilter').value.trim());
    const items = Array.from(list.querySelectorAll('.epg-channel-item'));
    let visible = 0;
    let selected = 0;

    for (const item of items) {
      const checkbox = item.querySelector('input[type="checkbox"]');
      const matches = !query || (item.dataset.search || '').includes(query);
      const isSelected = !!(checkbox && checkbox.checked);
      const shown = matches && (!hideUnselected || isSelected);

      item.hidden = !shown;
      item.classList.toggle('is-selected', isSelected);
      if (shown) visible++;
      if (isSelected) selected++;
    }

    el('epgChannelSummary').textContent = t('epg.channelSummary', {
      shown: P.fmtNum(visible),
      total: P.fmtNum(channels.length),
      selected: P.fmtNum(selected)
    });
    updateHideUnselectedButton();
  }

  function renderChannelList(preserveSelection) {
    const list = el('epgChannelList');
    list.replaceChildren();
    const saved = new Set(preserveSelection || (config && config.source === channelListSource ? (config.selectedChannels || []) : []));
    channels.forEach((channel) => {
      const label = document.createElement('label');
      label.className = 'epg-channel-item';
      const checkbox = document.createElement('input');
      checkbox.type = 'checkbox';
      checkbox.value = channel.id;
      checkbox.checked = preserveSelection !== null && preserveSelection !== undefined
        ? saved.has(channel.id)
        : (config && config.source === channelListSource
            && channelMode() === 'selected'
            ? saved.has(channel.id)
            : true);
      const name = String(channel.name || '').trim();
      const id = String(channel.id || '').trim();
      const numbered = /^(\d+(?:\.\d+)?)\s+(.+)$/.exec(name);
      label.dataset.search = normalizeChannelSearch(name + ' ' + id + ' ' + channelNumericId(channel));
      if (numbered) {
        const number = document.createElement('span');
        number.className = 'epg-channel-number';
        number.textContent = numbered[1];
        label.append(checkbox, number);
      } else {
        label.classList.add('is-unnumbered');
        label.appendChild(checkbox);
      }
      const copy = document.createElement('span');
      copy.className = 'epg-channel-copy';
      const title = document.createElement('span');
      title.className = 'epg-channel-name';
      title.textContent = numbered ? numbered[2] : name;
      const guideId = document.createElement('span');
      guideId.className = 'epg-channel-id';
      guideId.textContent = channelNumericId(channel);
      copy.append(title, guideId);
      label.appendChild(copy);
      const logoWrap = document.createElement('span');
      logoWrap.className = 'epg-channel-logo';
      const logoUrl = channelLogoUrl(channel);
      if (logoUrl) {
        const logo = document.createElement('img');
        logo.loading = 'lazy';
        logo.alt = '';
        logo.src = logoUrl;
        logo.addEventListener('error', () => logo.remove());
        logoWrap.appendChild(logo);
      }
      label.appendChild(logoWrap);
      list.appendChild(label);
    });
    updateControls();
  }

  async function loadChannelAssociations() {
    try {
      const data = await P.api('api/epg/associations');
      channelAssociations = data.available && Array.isArray(data.channels)
        ? data.channels
        : [];
    } catch (err) {
      channelAssociations = [];
      console.warn('EPG associations:', err.message);
    }
  }

  async function loadChannels() {
    const source = el('epgSource').value || 'tvtv';
    const seq = ++channelLoadSeq;
    const message = el('epgChannelMessage');
    message.classList.remove('is-error');
    if (channelListSource && channelListSource !== source) {
      channelSelectionBeforeAll = null;
      hideUnselected = false;
    }
    const preserve = pendingChannelSelections.has(source)
      ? pendingChannelSelections.get(source)
      : (channelListSource === source && channels.length && channelMode() === 'selected'
          ? selectedChannelIds()
          : null);
    message.textContent = t('epg.channelsLoading');
    try {
      const data = await P.api('api/epg/channels?source=' + encodeURIComponent(source));
      if (seq !== channelLoadSeq || source !== el('epgSource').value) return;
      channels = Array.isArray(data.channels) ? data.channels : [];
      channelListSource = source;
      renderChannelList(preserve);
      if (channelMode() === 'active') await applyActiveAssociations(source, seq);
      if (seq !== channelLoadSeq || source !== el('epgSource').value) return;
      if (!message.classList.contains('is-error')) {
        message.textContent = data.available
          ? (channels.length ? '' : t('epg.channelsEmpty'))
          : t('epg.channelsNeedGuide');
      }
    } catch (err) {
      if (seq !== channelLoadSeq || source !== el('epgSource').value) return;
      channels = [];
      channelListSource = '';
      channelSelectionBeforeAll = null;
      renderChannelList();
      message.textContent = err.message;
      message.classList.add('is-error');
      return;
    }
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
    const sourcePath = data && data.source === 'gracenote' ? data.gracenoteXmltvPath
      : (data && data.source === 'local' ? data.localXmltvPath : data && data.tvtvXmltvPath);
    const sourceAvailable = data && (data.source === 'gracenote' ? data.gracenoteXmltvAvailable
      : (data.source === 'local' ? data.localXmltvAvailable : data.tvtvXmltvAvailable));
    const path = sourcePath ? String(sourcePath) : '';
    if (!data || (data.source !== 'tvtv' && data.source !== 'gracenote' && data.source !== 'local') || !sourceAvailable || !path) {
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
    const gracenote = source === 'gracenote';
    el('epgTvtvFields').hidden = !tvtv;
    el('epgGracenoteFields').hidden = !gracenote;
    el('epgChannelSelection').hidden = false;
    el('epgAssociationTools').hidden = false;
    const mappingHint = el('epgChannelMappingHint');
    if (mappingHint) mappingHint.hidden = false;
    const independentHint = el('epgIndependentGuideHint');
    if (independentHint) independentHint.hidden = false;
    el('epgScheduleFields').hidden = false;
    el('epgLocalAutomatic').hidden = source !== 'local';
    el('epgTvtvHint').hidden = !tvtv;
    el('epgLocalPanel').hidden = tvtv;
    el('epgImportHint').hidden = gracenote;
    el('epgGracenoteHint').hidden = !gracenote;
    el('epgLocalTitle').textContent = t(gracenote ? 'epg.gracenoteImportTitle' : 'epg.localImport');
    el('epgFileLabel').textContent = t(gracenote ? 'epg.gracenoteFile' : 'epg.file');
    el('epgFile').accept = gracenote
      ? '.xml,.xmltv,application/xml,text/xml'
      : '.json,.xml,.xmltv,application/json,application/xml,text/xml';
    el('epgImport').textContent = t(gracenote ? 'epg.gracenoteImport' : 'epg.import');
    if (!tvtv) {
      lookupSeq++;
      lineups = [];
      resetLineupSelect();
    }
    if (!tvtv) setSourceStatus('');
    el('epgSave').textContent = t(tvtv ? 'epg.save' : (gracenote ? 'epg.saveGracenote' : 'epg.saveLocal'));
    el('epgRefresh').hidden = source === 'local' &&
      !(config && config.localImportConfigured && config.source === 'local');
    updateControls();
  }

  function updateControls() {
    const ro = readonly() || sourceLoading;
    const source = el('epgSource').value || 'tvtv';
    for (const id of ['epgEnabled', 'epgSource', 'epgPostal', 'epgReception', 'epgAutoTime', 'epgAutoZone', 'epgFile', 'epgLocalMode', 'epgLocalLocation'])
      el(id).disabled = ro;
    for (const id of ['epgGracenoteCountry', 'epgGracenotePostal', 'epgGracenoteUsername', 'epgGracenotePassword'])
      el(id).disabled = ro || saving || source !== 'gracenote';
    el('epgLineup').disabled = ro || source !== 'tvtv' || lineups.length === 0;
    for (const id of ['epgGracenoteDays', 'epgGracenoteDetailDays'])
      el(id).disabled = ro || saving || source !== 'gracenote';
    const channelSelectionDisabled = ro || saving || !channels.length;
    for (const id of ['epgChannelModeActive', 'epgChannelModeAll', 'epgChannelModeSelected', 'epgLoadChannels', 'epgSelectAllChannels', 'epgClearChannels', 'epgHideUnselected'])
      el(id).disabled = channelSelectionDisabled;
    el('epgChannelList').querySelectorAll('input[type="checkbox"]').forEach((input) => {
      input.disabled = channelSelectionDisabled;
    });
    el('epgChannelFilter').disabled = channelSelectionDisabled;
    updateChannelSummary();
    el('epgSave').disabled = ro || saving;
    const removeLocal = el('epgRemoveLocal');
    removeLocal.hidden = source !== 'local';
    removeLocal.disabled = ro || saving ||
      source !== 'local' ||
      !(config && config.localImportConfigured) ||
      !!(config && config.localImport && config.localImport.running);
    el('epgRefresh').disabled = ro || saving ||
      (source === 'local' && !(config && config.localImportConfigured)) ||
      !el('epgEnabled').checked ||
      !!(config && ((config.guide && config.guide.running) ||
        (config.localImport && config.localImport.running)));
    el('epgImport').disabled = ro || saving || (source !== 'local' && source !== 'gracenote') || !el('epgEnabled').checked;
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
    if (el('epgSource').value !== 'tvtv') {
      lookupSeq++;
      lineups = [];
      resetLineupSelect();
      updateControls();
      return;
    }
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

  function formatElapsed(seconds) {
    const total = Math.max(0, Math.floor(Number(seconds) || 0));
    const minutes = Math.floor(total / 60);
    const secs = total % 60;
    return String(minutes).padStart(2, '0') + ':' + String(secs).padStart(2, '0');
  }

  function progressSummary(guide, source) {
    if (!guide || source !== 'gracenote') return '';
    const parts = [];
    if (Number(guide.downloadedBytes) > 0) {
      parts.push(t('epg.progressDownloaded', { size: P.fmtBytes(Number(guide.downloadedBytes)) }));
    }
    if (Number(guide.guideDays) > 0) {
      parts.push(t('epg.progressDuration', {
        days: String(guide.guideDays),
        detail: String(Number(guide.detailDays) || 0)
      }));
    }
    parts.push(t('epg.progressElapsed', { time: formatElapsed(guide.elapsedSeconds) }));
    return parts.join(' • ');
  }

  function renderProgress(guide, available, source) {
    const progress = el('epgProgress');
    const bar = el('epgProgressBar');
    const message = el('epgStatusMessage');
    const running = !!(guide && guide.running);
    progress.hidden = !running;
    const indeterminate = running && source === 'gracenote' && (!guide.total || guide.total <= 0);
    progress.classList.toggle('is-indeterminate', indeterminate);
    const percent = Math.max(0, Math.min(100, Number(guide && guide.percent) || 0));
    bar.style.width = indeterminate ? '35%' : percent + '%';
    message.classList.remove('is-error');
    if (running) {
      const detail = guide.total ? ' (' + guide.completed + '/' + guide.total + ')' : '';
      const extra = progressSummary(guide, source);
      message.textContent = (guide.detail || t('epg.statusDownloading')) + detail + (extra ? ' • ' + extra : '');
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
    const sourceKey = data.source === 'tvtv' ? 'epg.sourceTvtv' : (data.source === 'gracenote' ? 'epg.sourceGracenote' : 'epg.sourceLocal');
    row(list, t('epg.statusSource'), t(sourceKey));
    row(list, t('epg.activeSources'),
      'TVTV.ca: ' + t(data.tvtvEnabled ? 'epg.active' : 'epg.inactive') +
      ' · Gracenote: ' + t(data.gracenoteEnabled ? 'epg.active' : 'epg.inactive'));
    if (data.autoMapping) {
      const autoMapping = data.autoMapping;
      row(list, t('epg.autoMapping'), autoMapping.available
        ? t('epg.autoMappingStatus', {
          active: P.fmtNum(autoMapping.activeChannels),
          unmapped: P.fmtNum(autoMapping.unmappedActiveChannels)
        })
        : t('epg.autoMappingUnavailable'));
    }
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
    if (data.source === 'tvtv' || data.source === 'gracenote') {
      const totalDays = Number(guide.guideDays) || Number(data.days) || 0;
      if (totalDays > 0) {
        const detailDays = data.source === 'gracenote'
          ? (Number(guide.detailDays) || Number(data.detailDays) || 0)
          : 0;
        row(list, t('epg.statusDuration'), detailDays > 0
          ? t('epg.durationValue', { days: String(totalDays), detail: String(detailDays) })
          : t('epg.durationDays', { days: String(totalDays) }));
      }
      if ((data.source === 'gracenote' || data.source === 'tvtv') && guide.running) {
        row(list, t('epg.statusDownloadTime'), formatElapsed(Number(guide.downloadSeconds) || 0));
      }
    }
    let updatedText = guide.updatedUtc ? formatDateTime(guide.updatedUtc) : t('epg.statusNever');
    if ((data.source === 'gracenote' || data.source === 'tvtv') && !guide.running) {
      const downloadSeconds = Number(guide.downloadSeconds) || 0;
      if (downloadSeconds > 0) {
        updatedText += ' · ' + t('epg.downloadedIn', { time: formatElapsed(downloadSeconds) });
      }
    }
    row(list, t('epg.statusUpdated'), updatedText);
    if (data.source === 'local' && data.guideFile && data.localXmltvAvailable) {
      row(list, t('epg.importedFile'), data.guideFile);
    }
    if (data.source === 'local' && data.localImport) {
      const run = data.localImport;
      row(list, t('epg.localLastAttempt'), run.lastAttemptUtc ? formatDateTime(run.lastAttemptUtc) : t('epg.statusNever'));
      row(list, t('epg.localLastSuccess'), run.lastSuccessUtc ? formatDateTime(run.lastSuccessUtc) : t('epg.statusNever'));
      row(list, t('epg.localNextRun'), run.nextRunUtc ? formatDateTime(run.nextRunUtc) : t('epg.localNoSchedule'));
      row(list, t('epg.localRunState'), run.running ? t('epg.localRunning') : (run.error ? t('epg.localFailed') : t('epg.localIdle')));
      if (run.error) row(list, t('epg.localError'), t('epg.localFailed'));
    }
    if (guide.available && guide.bytes) row(list, t('epg.statusSize'), P.fmtBytes(guide.bytes));

    const download = el('epgDownload');
    const canDownload = !!(
      data.xmltvAvailable &&
      (data.source === 'gracenote' || data.enabled)
    );
    download.hidden = !canDownload;
    if (canDownload) {
      download.href = 'api/epg/xmltv?source=' + encodeURIComponent(data.source || 'tvtv');
      download.download = data.guideFile || 'guide.xml';
    }
    renderProgress(guide, !!(data.enabled && data.xmltvAvailable), data.source);
    if (data.source === 'tvtv' || data.source === 'gracenote' || data.source === 'local') ensureNextPvrSource(data);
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
    const seq = sourceLoadSeq;
    const source = config && config.source ? config.source : el('epgSource').value;
    try {
      const data = await P.api('api/epg/config?source=' + encodeURIComponent(source));
      if (seq !== sourceLoadSeq) return;
      const wasRunning = !!(config && ((config.guide && config.guide.running) ||
        (config.localImport && config.localImport.running)));
      renderStatus(data);
      if ((data.guide && data.guide.running) || (data.localImport && data.localImport.running)) {
        schedulePoll();
      } else if (wasRunning) {
        if (data.localImport && data.localImport.error) setMessage(t('epg.localFailed'), true);
        else if (data.guide && data.guide.error) setMessage(data.guide.error, true);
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
    el('epgSource').value = data.source === 'local' || data.source === 'gracenote' ? data.source : 'tvtv';
    el('epgPostal').value = data.postalCode || '';
    el('epgGracenoteCountry').value = data.country === 'US' ? 'US' : 'CA';
    el('epgGracenotePostal').value = data.postalCode || '';
    el('epgGracenoteUsername').value = '';
    el('epgGracenotePassword').value = '';
    const totalDays = [7, 10, 14].includes(Number(data.days)) ? Number(data.days) : 14;
    el('epgGracenoteDays').value = String(totalDays);
    el('epgGracenoteDetailDays').value = String(
      [1, 7, 14].includes(Number(data.detailDays)) ? Number(data.detailDays) : Math.min(totalDays, 7)
    );
    clampGracenoteDetailDays();
    const rememberedMode = pendingChannelModes.get(data.source);
    const requestedMode = rememberedMode || data.channelMode;
    const mode = ['active', 'all', 'selected'].includes(requestedMode)
      ? requestedMode
      : 'active';

    el('epgChannelModeActive').checked = mode === 'active';
    el('epgChannelModeAll').checked = mode === 'all';
    el('epgChannelModeSelected').checked = mode === 'selected';

    lastChannelMode = mode;
    channelSelectionBeforeAll = null;
    el('epgReception').value = data.reception || '';
    el('epgAutoTime').value = data.autoUpdateTime || '';
    el('epgAutoZone').value = data.autoUpdateTimeZone || browserTimeZone();
    el('epgLocalMode').value = data.localImportMode || '';
    el('epgLocalLocation').value = '';
    el('epgLocalConfigured').textContent = data.localImportConfigured ? t('epg.localStored') : t('epg.localNotStored');
    syncSource();
  }

  async function load() {
    stopPolling();
    try {
      const data = await P.api('api/epg/config');
      config = data;
      fillForm(data);
      renderStatus(data);
      await loadChannelAssociations();
      await loadChannels();
      await lookupLineups();
      if ((data.guide && data.guide.running) || (data.localImport && data.localImport.running)) schedulePoll();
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
  el('epgSource').addEventListener('change', async () => {
    rememberChannelSelection();
    const source = el('epgSource').value || 'tvtv';
    const seq = ++sourceLoadSeq;
    stopPolling();
    sourceLoading = true;
    syncSource();
    updateControls();
    setMessage('');
    try {
      const data = await P.api('api/epg/config?source=' + encodeURIComponent(source));
      if (seq !== sourceLoadSeq || source !== el('epgSource').value) return;
      config = data;
      fillForm(data);
      renderStatus(data);
      await loadChannelAssociations();
      await loadChannels();
      if (source === 'tvtv') await lookupLineups();
      if ((data.guide && data.guide.running) || (data.localImport && data.localImport.running)) schedulePoll();
    } catch (err) {
      if (seq === sourceLoadSeq) setMessage(err.message, true);
    } finally {
      if (seq === sourceLoadSeq) {
        sourceLoading = false;
        updateControls();
      }
    }
  });
  el('epgLocalMode').addEventListener('change', () => { syncSource(); updateControls(); });
  el('epgChannelModeAll').addEventListener('change', handleChannelModeChange);
  el('epgChannelModeActive').addEventListener('change', handleChannelModeChange);
  el('epgChannelModeSelected').addEventListener('change', handleChannelModeChange);
  el('epgLoadChannels').addEventListener('click', loadChannels);
  el('epgSelectAllChannels').addEventListener('click', () => {
    el('epgChannelModeSelected').checked = true;
    el('epgChannelModeAll').checked = false;
    el('epgChannelModeActive').checked = false;
    lastChannelMode = 'selected';
    if (channelListSource)
      pendingChannelModes.set(channelListSource, 'selected');
    channelSelectionBeforeAll = null;
    el('epgChannelList').querySelectorAll('input[type="checkbox"]').forEach((input) => { input.checked = true; });
    rememberChannelSelection();
    updateControls();
  });
  el('epgClearChannels').addEventListener('click', () => {
    el('epgChannelModeSelected').checked = true;
    el('epgChannelModeAll').checked = false;
    el('epgChannelModeActive').checked = false;
    lastChannelMode = 'selected';
    if (channelListSource)
      pendingChannelModes.set(channelListSource, 'selected');
    channelSelectionBeforeAll = null;
    el('epgChannelList').querySelectorAll('input[type="checkbox"]').forEach((input) => { input.checked = false; });
    rememberChannelSelection();
    updateControls();
  });
  el('epgHideUnselected').addEventListener('click', () => {
    hideUnselected = !hideUnselected;
    updateChannelSummary();
  });
  el('epgChannelFilter').addEventListener('input', updateChannelSummary);
  el('epgChannelList').addEventListener('change', () => {
    rememberChannelSelection();
    updateChannelSummary();
  });
  el('epgEnabled').addEventListener('change', updateControls);
  el('epgGracenoteDays').addEventListener('change', clampGracenoteDetailDays);
  el('epgGracenoteDetailDays').addEventListener('change', clampGracenoteDetailDays);
  el('epgPostal').addEventListener('input', () => scheduleLookup(450));
  el('epgReception').addEventListener('change', () => { clearTimeout(lookupTimer); lookupLineups(); });

  function browserTimeZone() {
    try { return Intl.DateTimeFormat().resolvedOptions().timeZone || ''; } catch (_) { return ''; }
  }

  el('epgRemoveLocal').addEventListener('click', async () => {
    if (readonly() || saving || sourceLoading) return;
    if (el('epgSource').value !== 'local') return;
    if (!config || !config.localImportConfigured) return;

    if (config.localImport && config.localImport.running) {
      setMessage(t('epg.removeLocalRunning'), true);
      return;
    }

    if (!await P.confirmDialog(t('epg.removeLocalConfirm'))) return;

    saving = true;
    updateControls();

    try {
      const result = await P.api('api/epg/local/remove', {
        method: 'POST'
      });

      config = result;
      fillForm(result);
      renderStatus(result);
      setMessage(t('epg.removeLocalSuccess'));
      window.dispatchEvent(new Event('epg:changed'));
    } catch (err) {
      setMessage(err.message, true);
    } finally {
      saving = false;
      updateControls();
    }
  });

  el('epgForm').addEventListener('submit', async (event) => {
    event.preventDefault();
    if (readonly() || saving) return;
    const source = el('epgSource').value || 'tvtv';
    const enabled = el('epgEnabled').checked;
    const postal = el('epgPostal').value.trim();
    const gracenotePostal = el('epgGracenotePostal').value.trim();
    const gracenoteUsername = el('epgGracenoteUsername').value.trim();
    const gracenotePassword = el('epgGracenotePassword').value;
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
    if (source === 'gracenote' && enabled && !gracenotePostal) {
      setMessage(t('epg.needGracenotePostal'), true); el('epgGracenotePostal').focus(); return;
    }
    if (source === 'gracenote' && !!gracenoteUsername !== !!gracenotePassword) {
      setMessage(t('epg.needGracenoteCredentials'), true);
      el(gracenoteUsername ? 'epgGracenotePassword' : 'epgGracenoteUsername').focus();
      return;
    }
    const mode = channelMode();
    const channelSelection = mode === 'selected'
      ? selectedChannelIds()
      : [];

    if (enabled && mode === 'selected' && channelSelection.length === 0) {
      setMessage(t('epg.needSelectedChannels'), true);
      el('epgChannelList').focus();
      return;
    }

    const body = {
      enabled,
      source,
      postalCode: source === 'gracenote' ? gracenotePostal : postal,
      country: source === 'gracenote' ? el('epgGracenoteCountry').value : 'CA',
      reception,
      provider: chosen ? chosen.name : (reception === 'antenna' ? 'Antenne locale (OTA)' : ''),
      lineupId: chosen ? chosen.lineupId : '',
      headendId: chosen ? chosen.headendId : '',
      device: chosen ? chosen.device : '',
      lineupType: chosen ? chosen.type : (reception === 'antenna' ? 'OTA' : ''),
      lineupName: chosen ? chosen.name : (reception === 'antenna' ? 'Antenne locale (OTA)' : ''),
      days: source === 'gracenote'
        ? Number(el('epgGracenoteDays').value)
        : 14,
      detailDays: source === 'gracenote'
        ? Number(el('epgGracenoteDetailDays').value)
        : 0,
      autoUpdateTime,
      autoUpdateTimeZone: autoUpdateTime ? (el('epgAutoZone').value.trim() || browserTimeZone()) : '',
      localImportMode: source === 'local' ? el('epgLocalMode').value : '',
      localImportLocation: source === 'local' ? el('epgLocalLocation').value.trim() : '',
      gracenoteUsername: source === 'gracenote' ? gracenoteUsername : '',
      gracenotePassword: source === 'gracenote' ? gracenotePassword : '',
      channelMode: mode,
      selectedChannels: channelSelection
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

  el('epgRefresh').addEventListener('click', async () => {
    const source = el('epgSource').value || 'tvtv';
    if (readonly() || saving || (source === 'local' && !(config && config.localImportConfigured)) ||
        !el('epgEnabled').checked ||
        (config && ((config.guide && config.guide.running) ||
          (config.localImport && config.localImport.running)))) return;

    saving = true;
    updateControls();
    setMessage(t('epg.refreshStarting'));

    try {
      const result = await P.api('api/epg/refresh?source=' + encodeURIComponent(source), {
        method: 'POST'
      });

      if (!result || !result.started) {
        throw new Error(t('epg.refreshFailed'));
      }

      setMessage(t('epg.refreshStarted'));
      await load();
      schedulePoll();
    } catch (err) {
      setMessage(err.message || t('epg.refreshFailed'), true);
    } finally {
      saving = false;
      updateControls();
    }
  });

  el('epgImport').addEventListener('click', async () => {
    const file = el('epgFile').files[0];
    const gracenote = el('epgSource').value === 'gracenote';
    if (!file || readonly() || !el('epgEnabled').checked || (!gracenote && el('epgSource').value !== 'local')) return;
    const isXmltv = gracenote || /\.(xml|xmltv)$/i.test(file.name);
 const maxBytes = isXmltv ? 64 * 1024 * 1024 : 2 * 1024 * 1024;
 if (file.size > maxBytes) {
   setMessage(t('epg.tooLarge'), true);
   return;
 }
    setMessage(t(gracenote ? 'epg.gracenoteImporting' : 'epg.importing'));
    try {
      const response = await fetch('api/epg/import?source=' + encodeURIComponent(el('epgSource').value) +
        '&filename=' + encodeURIComponent(file.name), {
        method: 'POST', credentials: 'same-origin',
        headers: {
          'Content-Type': (
          gracenote || /\.(xml|xmltv)$/i.test(file.name)
        ) ? 'application/xml' : 'application/json',
          'X-Portal-Action': '1',
          'X-Portal-Lang': P.lang()
        },
        body: await file.arrayBuffer(),
      });
      const result = await response.json();
      if (!response.ok) throw new Error(result.error || 'HTTP ' + response.status);
      setMessage(t(gracenote ? 'epg.gracenoteImported' : 'epg.imported'));
      await load();
    } catch (err) {
      setMessage(err.message, true);
    }
  });
})(window.P);

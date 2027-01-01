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
  let channels = [];
  let channelListSource = '';
  let channelSelectionBeforeAll = null;
  let hideUnselected = false;
  const pendingChannelSelections = new Map();
  const pendingChannelModes = new Map();
  let pendingGracenoteDays = null;
  let pendingGracenoteDetailDays = null;

  function rememberCurrentProvider() {
    const source = config && config.source;
    if (source !== 'gracenote' && source !== 'tvtv' && source !== 'local') return;

    const mode = channelMode();
    pendingChannelModes.set(source, mode);

    if (mode === 'selected') {
      pendingChannelSelections.set(source, selectedChannelIds());
    } else if (channelSelectionBeforeAll !== null) {
      pendingChannelSelections.set(source, [...channelSelectionBeforeAll]);
    }

    if (source === 'gracenote') {
      pendingGracenoteDays = el('apEpgGracenoteDays').value;
      if (el('apEpgGracenoteDetailDays')) {
        pendingGracenoteDetailDays = el('apEpgGracenoteDetailDays').value;
      }
    }
  }

  function restoreProviderState(source) {
    const mode = pendingChannelModes.get(source);
    if (mode) {
      for (const value of ['active', 'all', 'selected']) {
        el('apEpgChannelMode' +
          value.charAt(0).toUpperCase() +
          value.slice(1)).checked = value === mode;
      }
      lastChannelMode = mode;
    }

    if (source === 'gracenote' &&
        pendingGracenoteDays !== null) {
      el('apEpgGracenoteDays').value = pendingGracenoteDays;
    }
    if (source === 'gracenote' &&
        pendingGracenoteDetailDays !== null &&
        el('apEpgGracenoteDetailDays')) {
      el('apEpgGracenoteDetailDays').value = pendingGracenoteDetailDays;
    }
    if (source === 'gracenote') clampGracenoteDetailDays();
  }

  function clampGracenoteDetailDays() {
    const daysSelect = el('apEpgGracenoteDays');
    const detailSelect = el('apEpgGracenoteDetailDays');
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
  let lastChannelMode = 'all';
  let channelLoadSeq = 0;
  let sourceLoadSeq = 0;
  let lookupSeq = 0;
  let lookupTimer = null;
  let pollTimer = null;
  let saving = false;
  let sourceLoading = false;
  let readOnly = false;
  let sourceState = '';
  let sourcePathTried = '';
  let sourceCheckInFlight = false;

  function uiLang() {
    // Follow the Artwork Portal language toggle (npvr_portal_lang) first, then
    // the same browser-language detection used by the portal itself.
    try {
      const stored = window.localStorage ? window.localStorage.getItem('npvr_portal_lang') : null;
      if (stored != null) {
        const value = String(stored).trim().toLowerCase();
        if (value.startsWith('fr')) return 'fr';
        if (value.startsWith('en')) return 'en';
      }
    } catch (_) { /* storage unavailable */ }
    try {
      const langs = [];
      if (navigator.language) langs.push(navigator.language);
      if (Array.isArray(navigator.languages)) langs.push(...navigator.languages);
      for (const raw of langs) {
        const value = String(raw || '').trim().toLowerCase();
        if (value.startsWith('fr')) return 'fr';
        if (value.startsWith('en')) return 'en';
      }
    } catch (_) { /* navigator unavailable */ }
    return 'en';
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
    const placeholders = root.querySelectorAll('[data-ap-en-placeholder][data-ap-fr-placeholder]');
    for (let i = 0; i < placeholders.length; i++) {
      const value = placeholders[i].getAttribute('data-ap-' + currentLang + '-placeholder');
      if (value != null) placeholders[i].setAttribute('placeholder', value);
    }
    updateFileName();
    updateChannelSummary();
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
    if (n < 1024) return n + ' ' + (locale().toLowerCase().startsWith('fr') ? 'octets' : 'bytes');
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
    if (!response.ok) {
      const error = new Error((data && data.error) || ('HTTP ' + response.status));
      error.authRequired = response.status === 401;
      throw error;
    }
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

  function channelMode() {
    const selected = document.querySelector('input[name="apEpgChannelMode"]:checked');
    return selected ? selected.value : 'all';
  }

  function selectedChannelIds() {
    return Array.from(el('apEpgChannelList').querySelectorAll('input[type="checkbox"]:checked'))
      .map((input) => input.value);
  }

  async function handleChannelModeChange() {
    const mode = channelMode();
    const source = el('apEpgSource').value || 'tvtv';
    const inputs = Array.from(
      el('apEpgChannelList').querySelectorAll('input[type="checkbox"]')
    );

    if (lastChannelMode === 'selected') {
      const manual = selectedChannelIds();
      pendingChannelSelections.set(source, manual);
      channelSelectionBeforeAll = [...manual];
    }

    pendingChannelModes.set(source, mode);

    if (mode === 'all') {
      inputs.forEach((input) => { input.checked = true; });
    } else if (mode === 'selected') {
      const remembered = pendingChannelSelections.get(source);
      const saved = new Set(
        remembered !== undefined
          ? remembered
          : (config && config.source === source
              ? (config.selectedChannels || [])
              : [])
      );
      inputs.forEach((input) => {
        input.checked = saved.has(input.value);
      });
    } else if (mode === 'active') {
      inputs.forEach((input) => { input.checked = false; });
    }

    lastChannelMode = mode;
    updateChannelControls();

    if (mode === 'active') {
      await applyActiveAssociations(
        source, channelLoadSeq
      );
    }
  }

  async function applyActiveAssociations(source, seq) {
    const list = el('apEpgChannelList');

    function current() {
      return seq === channelLoadSeq &&
        source === el('apEpgSource').value &&
        source === channelListSource &&
        channelMode() === 'active';
    }

    if (!current()) return;

    const inputs = Array.from(
      list.querySelectorAll('input[type="checkbox"]')
    );

    // Echec ferme : aucune selection complete par defaut.
    inputs.forEach((input) => { input.checked = false; });
    updateChannelSummary();

    try {
      const data = await api('epg/associations');

      if (!current()) return;

      if (!data || data.available !== true ||
          !Array.isArray(data.channels)) {
        throw new Error('Associations NextPVR indisponibles.');
      }

      const activeIds = new Set(
        data.channels
          .filter((item) =>
            item &&
            item.source === source &&
            typeof item.mappingId === 'string'
          )
          .map((item) => item.mappingId.trim())
          .filter(Boolean)
      );

      inputs.forEach((input) => {
        input.checked = activeIds.has(input.value);
      });

      updateChannelSummary();
    } catch (err) {
      if (!current()) return;

      inputs.forEach((input) => { input.checked = false; });
      updateChannelSummary();

      const message = el('apEpgChannelMessage');
      message.textContent =
        err && err.message
          ? err.message
          : t('epg.activeChannelsError');
      message.classList.add('is-error');
    }
  }

  function normalizeChannelSearch(value) {
    return String(value || '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLocaleLowerCase();
  }

  function updateIncludedStatus() {
    const node = el('apEpgIncludedCount');
    if (!node) return;

    const mode = channelMode();
    const included = selectedChannelIds().length;
    const available = channels.length;

    const active = config && config.autoMapping &&
      config.autoMapping.available === true
      ? Number(config.autoMapping.activeChannels)
      : null;

    const validActive = Number.isFinite(active) && active >= 0;

    const denominator = mode === 'all'
      ? available
      : (validActive ? active : null);

    const count = denominator === null
      ? formatNumber(included)
      : formatNumber(included) + ' / ' +
        formatNumber(denominator);

    const key = mode === 'all'
      ? 'epg.includedAvailable'
      : (validActive
          ? 'epg.includedActive'
          : 'epg.includedUnknown');

    node.textContent = t(key, { count });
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
    const logo = String(channel && channel.logo || '').trim();
    if (!logo) return '';
    return logo.startsWith('api/') ? 'artwork-portal/' + logo : logo;
  }

  function updateHideUnselectedButton() {
    const button = el('apEpgHideUnselected');
    if (!button) return;
    const key = hideUnselected ? 'epg.showUnselected' : 'epg.hideUnselected';
    button.setAttribute('data-ap-en', (dict.en && dict.en[key]) || key);
    button.setAttribute('data-ap-fr', (dict.fr && dict.fr[key]) || key);
    button.textContent = t(key);
    button.setAttribute('aria-pressed', hideUnselected ? 'true' : 'false');
  }

  function bindHideUnselectedButton() {
    ensureHideUnselectedButton();
    const button = el('apEpgHideUnselected');
    if (!button || button.dataset.wired === '1') return;
    button.dataset.wired = '1';
    button.addEventListener('click', () => {
      hideUnselected = !hideUnselected;
      updateChannelSummary();
    });
  }

  function ensureHideUnselectedButton() {
    if (el('apEpgHideUnselected')) return;
    const clear = el('apEpgClearChannels');
    if (!clear || !clear.parentNode) return;
    const button = document.createElement('button');
    button.id = 'apEpgHideUnselected';
    button.type = 'button';
    button.className = 'btn btn-secondary btn-sm';
    button.setAttribute('aria-pressed', 'false');
    button.setAttribute('data-ap-en', (dict.en && dict.en['epg.hideUnselected']) || 'Hide unselected');
    button.setAttribute('data-ap-fr', (dict.fr && dict.fr['epg.hideUnselected']) || 'Masquer les non sélectionnées');
    button.textContent = t('epg.hideUnselected');
    clear.insertAdjacentElement('afterend', button);
  }

  function updateChannelSummary() {
    const list = el('apEpgChannelList');
    if (!list || !el('apEpgChannelFilter') || !el('apEpgChannelSummary')) return;
    const query = normalizeChannelSearch(el('apEpgChannelFilter').value.trim());
    const items = Array.from(list.querySelectorAll('.ap-epg-channel-item'));
    let visible = 0;
    for (const item of items) {
      const matches = !query || (item.dataset.search || '').includes(query);
      const isSelected = !!item.querySelector('input[type="checkbox"]')?.checked;
      const shown = matches && (!hideUnselected || isSelected);
      item.hidden = !shown;
      item.classList.toggle('is-selected', isSelected);
      if (shown) visible++;
    }
    el('apEpgChannelSummary').textContent = t('epg.channelSummary', {
      shown: formatNumber(visible),
      total: formatNumber(channels.length),
      selected: formatNumber(selectedChannelIds().length)
    });
    updateHideUnselectedButton();
    updateIncludedStatus();
  }

  function updateChannelControls() {
    const locked = readOnly || sourceLoading || saving;
    el('apEpgChannelModeActive').disabled = locked || !channels.length;
    el('apEpgChannelModeAll').disabled = locked || !channels.length;
    el('apEpgChannelModeSelected').disabled = locked || !channels.length;
    el('apEpgLoadChannels').disabled = locked;
    el('apEpgSelectAllChannels').disabled = locked || !channels.length;
    el('apEpgClearChannels').disabled = locked || !channels.length;
    const hideButton = el('apEpgHideUnselected');
    if (hideButton) hideButton.disabled = locked || !channels.length;
    el('apEpgChannelList').querySelectorAll('input[type="checkbox"]').forEach((input) => {
      input.disabled = locked || !channels.length;
    });
    el('apEpgChannelFilter').disabled = locked || !channels.length;
    updateChannelSummary();
  }

  function renderChannelList(preserveSelection) {
    const list = el('apEpgChannelList');
    list.replaceChildren();
    const remembered = pendingChannelSelections.get(channelListSource);
    const selection = remembered !== undefined
      ? remembered
      : (preserveSelection !== null &&
         preserveSelection !== undefined
          ? preserveSelection
          : (config && config.source === channelListSource
              ? (config.selectedChannels || [])
              : []));
    const saved = new Set(selection);
    channels.forEach((channel) => {
      const label = document.createElement('label');
      label.className = 'ap-epg-channel-item';
      const checkbox = document.createElement('input');
      checkbox.type = 'checkbox';
      checkbox.value = channel.id;
      checkbox.checked = channelMode() === 'all' ||
        (channelMode() === 'selected' && saved.has(channel.id));
      const name = String(channel.name || '').trim();
      const id = String(channel.id || '').trim();
      const numbered = /^(\d+(?:\.\d+)?)\s+(.+)$/.exec(name);
      label.dataset.search = normalizeChannelSearch(name + ' ' + id + ' ' + channelNumericId(channel));
      if (numbered) {
        const number = document.createElement('span');
        number.className = 'ap-epg-channel-number';
        number.textContent = numbered[1];
        label.append(checkbox, number);
      } else {
        label.classList.add('is-unnumbered');
        label.appendChild(checkbox);
      }
      const copy = document.createElement('span');
      copy.className = 'ap-epg-channel-copy';
      const title = document.createElement('span');
      title.className = 'ap-epg-channel-name';
      title.textContent = numbered ? numbered[2] : name;
      const guideId = document.createElement('span');
      guideId.className = 'ap-epg-channel-id';
      guideId.textContent = channelNumericId(channel);
      copy.append(title, guideId);
      label.appendChild(copy);
      const logoWrap = document.createElement('span');
      logoWrap.className = 'ap-epg-channel-logo';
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
    updateChannelControls();
  }

  async function loadChannels() {
    const source = el('apEpgSource').value || 'tvtv';
    const seq = ++channelLoadSeq;
    const message = el('apEpgChannelMessage');
    message.classList.remove('is-error');
    if (channelListSource && channelListSource !== source) {
      channelSelectionBeforeAll = null;
      hideUnselected = false;
    }
    const preserve = channelListSource === source && channels.length && channelMode() === 'selected'
      ? selectedChannelIds()
      : null;
    message.textContent = t('epg.channelsLoading');
    try {
      const data = await api('epg/channels?source=' + encodeURIComponent(source));
      if (seq !== channelLoadSeq || source !== el('apEpgSource').value) return;
      channels = Array.isArray(data.channels) ? data.channels : [];
      channelListSource = source;
      renderChannelList(preserve);
      if (channelMode() === 'active') {
        await applyActiveAssociations(source, seq);
      }
      if (seq !== channelLoadSeq ||
          source !== el('apEpgSource').value) return;
      if (!message.classList.contains('is-error')) {
        message.textContent = data.available
          ? (channels.length ? '' : t('epg.channelsEmpty'))
          : t('epg.channelsNeedGuide');
      }
    } catch (err) {
      if (seq !== channelLoadSeq || source !== el('apEpgSource').value) return;
      channels = [];
      channelListSource = '';
      channelSelectionBeforeAll = null;
      renderChannelList();
      if (err.authRequired) showSessionNotice(message);
      else {
        message.textContent = err.message;
        message.classList.add('is-error');
      }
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

  function showSessionNotice(target) {
    if (!target) return;
    const message = document.createTextNode(t('epg.sessionRequired') + ' ');
    const link = document.createElement('a');
    link.href = 'artwork-portal/index.html?open=epg';
    link.target = '_blank';
    link.rel = 'noopener';
    link.textContent = t('epg.sessionSignIn');
    target.replaceChildren(message, link);
    target.classList.add('is-error');
  }

  function ensureGracenoteControls() {
    const source = el('apEpgSource');
    if (!source.querySelector('option[value="gracenote"]')) {
      const option = document.createElement('option');
      option.value = 'gracenote';
      option.textContent = t('epg.sourceGracenote');
      const localOption = source.querySelector('option[value="local"]');
      source.insertBefore(option, localOption || null);
    }

    const panel = el('apEpgLocalPanel');
    const importHint = panel.querySelector('.ap-epg-hint');
    if (importHint) {
      importHint.id = 'apEpgImportHint';
      let gracenoteHint = el('apEpgGracenoteHint');
      if (!gracenoteHint) {
        gracenoteHint = document.createElement('p');
        gracenoteHint.id = 'apEpgGracenoteHint';
        gracenoteHint.className = importHint.className;
        importHint.insertAdjacentElement('afterend', gracenoteHint);
      }
      gracenoteHint.textContent = t('epg.gracenoteHint');
      gracenoteHint.hidden = true;
    }

    const file = el('apEpgFile');
    if (file.previousElementSibling) file.previousElementSibling.id = 'apEpgFileLabel';

    function localized(node, key) {
      node.setAttribute('data-ap-en', (dict.en && dict.en[key]) || key);
      node.setAttribute('data-ap-fr', (dict.fr && dict.fr[key]) || key);
      node.textContent = t(key);
      return node;
    }

    if (!el('apEpgGracenoteFields')) {
      const fields = document.createElement('div');
      fields.id = 'apEpgGracenoteFields';
      fields.className = 'ap-epg-fields';
      fields.hidden = true;
      const countryLabel = localized(document.createElement('label'), 'epg.country');
      countryLabel.htmlFor = 'apEpgGracenoteCountry';
      const country = document.createElement('select');
      country.id = 'apEpgGracenoteCountry';
      country.className = 'form-control form-control-sm';
      for (const [value, key] of [['CA', 'epg.countryCanada'], ['US', 'epg.countryUsa']]) {
        const option = localized(document.createElement('option'), key);
        option.value = value;
        country.appendChild(option);
      }
      const postalLabel = localized(document.createElement('label'), 'epg.gracenotePostal');
      postalLabel.htmlFor = 'apEpgGracenotePostal';
      const postal = document.createElement('input');
      postal.id = 'apEpgGracenotePostal';
      postal.type = 'text';
      postal.maxLength = 10;
      postal.autocomplete = 'postal-code';
      postal.className = 'form-control form-control-sm';
      const usernameLabel = localized(document.createElement('label'), 'epg.gracenoteUsername');
      usernameLabel.htmlFor = 'apEpgGracenoteUsername';
      const username = document.createElement('input');
      username.id = 'apEpgGracenoteUsername';
      username.type = 'text';
      username.maxLength = 320;
      username.autocomplete = 'username';
      username.className = 'form-control form-control-sm';
      const passwordLabel = localized(document.createElement('label'), 'epg.gracenotePassword');
      passwordLabel.htmlFor = 'apEpgGracenotePassword';
      const password = document.createElement('input');
      password.id = 'apEpgGracenotePassword';
      password.type = 'password';
      password.maxLength = 1024;
      password.autocomplete = 'new-password';
      password.className = 'form-control form-control-sm';
      const accountHint = localized(document.createElement('p'), 'epg.gracenoteAccountHint');
      accountHint.className = 'ap-epg-hint ap-epg-span';
      fields.append(countryLabel, country, postalLabel, postal, usernameLabel, username, passwordLabel, password, accountHint);
      el('apEpgTvtvFields').insertAdjacentElement('afterend', fields);
    }

    if (!el('apEpgIndependentGuideHint')) {
      const hint = localized(document.createElement('p'), 'epg.independentGuideHint');
      hint.id = 'apEpgIndependentGuideHint';
      hint.className = 'ap-epg-hint ap-epg-span';
      el('apEpgTvtvFields').insertAdjacentElement('beforebegin', hint);
    }
    if (!el('apEpgChannelMappingHint')) {
      const hint = localized(document.createElement('p'), 'epg.channelMappingHint');
      hint.id = 'apEpgChannelMappingHint';
      hint.className = 'ap-epg-hint ap-epg-span';
      el('apEpgGracenoteFields').insertAdjacentElement('afterend', hint);
    }
    if (!el('apEpgChannelSelection')) {
      const section = document.createElement('div');
      section.id = 'apEpgChannelSelection';
      section.className = 'ap-epg-fields';
      section.hidden = true;
      const title = localized(document.createElement('span'), 'epg.channelMode');
      title.id = 'apEpgChannelModeLabel';
      title.className = 'ap-epg-field-label';
      const modes = document.createElement('div');
      modes.className = 'ap-epg-channel-mode';
      for (const [id, value, key, checked] of [
        ['apEpgChannelModeActive', 'active', 'epg.channelModeActive', false],
        ['apEpgChannelModeAll', 'all', 'epg.channelModeAll', true],
        ['apEpgChannelModeSelected', 'selected', 'epg.channelModeSelected', false]
      ]) {
        const label = document.createElement('label');
        const radio = document.createElement('input');
        radio.id = id;
        radio.name = 'apEpgChannelMode';
        radio.type = 'radio';
        radio.value = value;
        radio.checked = checked;
        const text = localized(document.createElement('span'), key);
        label.append(radio, text);
        modes.appendChild(label);
      }
      const tools = document.createElement('div');
      tools.className = 'ap-epg-channel-tools ap-epg-span';
      for (const [id, key] of [
        ['apEpgLoadChannels', 'epg.loadChannels'],
        ['apEpgSelectAllChannels', 'epg.selectAllChannels'],
        ['apEpgClearChannels', 'epg.clearChannels'],
        ['apEpgHideUnselected', 'epg.hideUnselected']
      ]) {
        const button = localized(document.createElement('button'), key);
        button.id = id;
        button.type = 'button';
        button.className = 'btn btn-secondary btn-sm';
        tools.appendChild(button);
      }
      const message = document.createElement('p');
      message.id = 'apEpgChannelMessage';
      message.className = 'ap-epg-hint ap-epg-span';
      message.setAttribute('role', 'status');
      message.setAttribute('aria-live', 'polite');
      const filter = document.createElement('div');
      filter.className = 'ap-epg-channel-filter ap-epg-span';
      const filterLabel = localized(document.createElement('label'), 'epg.channelFilter');
      filterLabel.htmlFor = 'apEpgChannelFilter';
      const filterInput = document.createElement('input');
      filterInput.id = 'apEpgChannelFilter';
      filterInput.type = 'search';
      filterInput.autocomplete = 'off';
      filterInput.className = 'form-control form-control-sm';
      filterInput.placeholder = t('epg.channelFilterPlaceholder');
      filterInput.setAttribute('data-ap-en-placeholder', (dict.en && dict.en['epg.channelFilterPlaceholder']) || '');
      filterInput.setAttribute('data-ap-fr-placeholder', (dict.fr && dict.fr['epg.channelFilterPlaceholder']) || '');
      const summary = document.createElement('span');
      summary.id = 'apEpgChannelSummary';
      summary.className = 'ap-epg-channel-summary';
      summary.setAttribute('role', 'status');
      summary.setAttribute('aria-live', 'polite');
      filter.append(filterLabel, filterInput, summary);
      const list = document.createElement('div');
      list.id = 'apEpgChannelList';
      list.className = 'ap-epg-channel-list ap-epg-span';
      list.setAttribute('role', 'group');
      list.setAttribute('aria-labelledby', 'apEpgChannelModeLabel');
      section.append(title, modes, tools, message, filter, list);
      el('apEpgGracenoteFields').insertAdjacentElement('afterend', section);
    }
  }

  function positionGracenoteDays() {
    const select = el('apEpgGracenoteDays');
    const modes = root.querySelector('.ap-epg-channel-mode');
    if (!select || !modes) return;

    const label = root.querySelector(
      'label[for="apEpgGracenoteDays"]'
    );

    if (!label) return;

    let wrapper = el('apEpgGracenoteDaysGroup');

    if (!wrapper) {
      wrapper = document.createElement('div');
      wrapper.id = 'apEpgGracenoteDaysGroup';
      wrapper.className = 'ap-epg-gracenote-days-group';
    }

    const detailSelect = el('apEpgGracenoteDetailDays');
    const detailLabel = root.querySelector(
      'label[for="apEpgGracenoteDetailDays"]'
    );

    if (!wrapper.querySelector('.ap-epg-duration-field')) {
      wrapper.replaceChildren();
      function addDurationField(fieldLabel, fieldSelect) {
        if (!fieldLabel || !fieldSelect) return;
        const field = document.createElement('div');
        field.className = 'ap-epg-duration-field';
        field.append(fieldLabel, fieldSelect);
        wrapper.appendChild(field);
      }
      addDurationField(label, select);
      addDurationField(detailLabel, detailSelect);
    }

    let row = el('apEpgSelectionOptionsRow');
    if (!row) {
      row = document.createElement('div');
      row.id = 'apEpgSelectionOptionsRow';
      row.className = 'ap-epg-selection-options-row';
      modes.parentNode.insertBefore(row, modes);
    }

    const title = el('apEpgChannelModeLabel');
    if (title) row.appendChild(title);
    row.appendChild(modes);
    row.appendChild(wrapper);

    wrapper.hidden = el('apEpgSource').value !== 'gracenote';
  }

  function syncSource() {
    const source = el('apEpgSource').value || 'tvtv';
    const tvtv = source === 'tvtv';
    const gracenote = source === 'gracenote';
    el('apEpgTvtvFields').hidden = !tvtv;
    el('apEpgGracenoteFields').hidden = !gracenote;
    const daysGroup = el('apEpgGracenoteDaysGroup');
    if (daysGroup) daysGroup.hidden = !gracenote;
    el('apEpgChannelSelection').hidden = false;
    const mappingHint = el('apEpgChannelMappingHint');
    if (mappingHint) mappingHint.hidden = false;
    const independentHint = el('apEpgIndependentGuideHint');
    if (independentHint) independentHint.hidden = false;
    el('apEpgTvtvHint').hidden = !tvtv;
    el('apEpgSchedule').hidden = source === 'local'
      && !el('apEpgLocalMode').value;
    el('apEpgLocalPanel').hidden = tvtv;
    el('apEpgLocalAutomatic').hidden = source !== 'local';
    el('apEpgImportHint').hidden = gracenote;
    el('apEpgGracenoteHint').hidden = !gracenote;
    el('apEpgFileLabel').textContent = t(gracenote ? 'epg.gracenoteFile' : 'epg.file');
    el('apEpgFile').accept = gracenote ? '.xml,.xmltv,application/xml,text/xml' : '.json,.xml,.xmltv,application/json,application/xml,text/xml';
    el('apEpgImport').textContent = t(gracenote ? 'epg.gracenoteImport' : 'epg.import');
    if (!tvtv) {
      lookupSeq++;
      lineups = [];
      resetLineupSelect();
    }
    if (!tvtv) setSourceStatus('');
    el('apEpgSave').textContent = t(tvtv ? 'epg.save' : (gracenote ? 'epg.saveGracenote' : 'epg.saveLocal'));
    el('apEpgRefresh').hidden =
      source === 'local' && !el('apEpgLocalMode').value;
    updateControls();
  }

  function updateControls() {
    const source = el('apEpgSource').value || 'tvtv';
    const locked = readOnly || sourceLoading;
    const ids = ['apEpgEnabled', 'apEpgSource', 'apEpgPostal', 'apEpgReception', 'apEpgAutoTime', 'apEpgFile'];
    for (let i = 0; i < ids.length; i++) {
      const node = el(ids[i]);
      if (node) node.disabled = locked;
    }
    for (const id of ['apEpgGracenoteDays', 'apEpgGracenoteDetailDays', 'apEpgGracenoteCountry', 'apEpgGracenotePostal', 'apEpgGracenoteUsername', 'apEpgGracenotePassword']) {
      const node = el(id);
      if (node) node.disabled = locked || saving || source !== 'gracenote';
    }
    const fileButton = el('apEpgFileButton');
    if (fileButton) {
      fileButton.classList.toggle('disabled', locked);
      fileButton.setAttribute('aria-disabled', locked ? 'true' : 'false');
      fileButton.tabIndex = locked ? -1 : 0;
    }
    el('apEpgLineup').disabled = locked || source !== 'tvtv' || lineups.length === 0;
    el('apEpgSave').disabled = locked || saving;
    const removeLocal = el('apEpgRemoveLocal');
    removeLocal.hidden = source !== 'local';
    removeLocal.disabled = locked || saving ||
      source !== 'local' ||
      !(config && config.localImportConfigured) ||
      !!(config && config.localImport && config.localImport.running);
    el('apEpgRefresh').disabled = locked || saving ||
      (source !== 'gracenote' && source !== 'tvtv' &&
       !(source === 'local' && el('apEpgLocalMode').value)) ||
      !el('apEpgEnabled').checked ||
      !!(config && config.guide && config.guide.running);
    el('apEpgImport').disabled = locked || saving || (source !== 'local' && source !== 'gracenote') || !el('apEpgEnabled').checked;
    updateChannelControls();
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
    if (el('apEpgSource').value !== 'tvtv') {
      lookupSeq++;
      lineups = [];
      resetLineupSelect();
      updateControls();
      return;
    }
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
      parts.push(t('epg.progressDownloaded', { size: formatBytes(Number(guide.downloadedBytes)) }));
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
    const progress = el('apEpgProgress');
    const bar = el('apEpgProgressBar');
    const message = el('apEpgStatusMessage');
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
    const list = el('apEpgStatusList');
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
          active: formatNumber(autoMapping.activeChannels),
          unmapped: formatNumber(autoMapping.unmappedActiveChannels)
        })
        : t('epg.autoMappingUnavailable'));
    }
    if (data.source === 'tvtv' || data.source === 'gracenote') {
      row(list, t('epg.includedChannels'), '0');
      const includedRow = list.lastElementChild;
      if (includedRow && includedRow.tagName === 'DD') {
        includedRow.id = 'apEpgIncludedCount';
      }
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

      row(list, t('epg.localLastAttempt'),
        run.lastAttemptUtc
          ? formatDateTime(run.lastAttemptUtc)
          : t('epg.statusNever'));

      row(list, t('epg.localLastSuccess'),
        run.lastSuccessUtc
          ? formatDateTime(run.lastSuccessUtc)
          : t('epg.statusNever'));

      row(list, t('epg.localNextRun'),
        run.nextRunUtc
          ? formatDateTime(run.nextRunUtc)
          : t('epg.localNoSchedule'));

      row(list, t('epg.localRunState'),
        run.running
          ? t('epg.localRunning')
          : (run.error
              ? t('epg.localFailed')
              : t('epg.localIdle')));

      if (run.error)
        row(list, t('epg.localError'), t('epg.localFailed'));
    }

    if (guide.available && guide.bytes) row(list, t('epg.statusSize'), formatBytes(guide.bytes));

    const download = el('apEpgDownload');
    const canDownload = !!(
      data.xmltvAvailable &&
      (data.source === 'gracenote' || data.enabled)
    );
    download.hidden = !canDownload;
    if (canDownload) {
      download.href = 'artwork-portal/api/epg/xmltv?source=' + encodeURIComponent(data.source || 'tvtv');
      download.download = data.guideFile || 'guide.xml';
    }
    renderProgress(guide, canDownload, data.source);
    updateIncludedStatus();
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
    const seq = sourceLoadSeq;
    const source = config && config.source ? config.source : el('apEpgSource').value;
    try {
      const data = await api('epg/config?source=' + encodeURIComponent(source));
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
      }
    } catch (err) {
      if (err.authRequired) {
        stopPolling();
        showSessionNotice(el('apEpgMessage'));
      } else {
        setMessage(err.message, true);
        schedulePoll();
      }
    }
  }

  function fillForm(data) {
    el('apEpgEnabled').checked = !!data.enabled;
    el('apEpgSource').value = data.source === 'local' || data.source === 'gracenote' ? data.source : 'tvtv';
    el('apEpgPostal').value = data.postalCode || '';
    el('apEpgGracenoteCountry').value = data.country === 'US' ? 'US' : 'CA';
    el('apEpgGracenotePostal').value = data.postalCode || '';
    el('apEpgGracenoteUsername').value = '';
    el('apEpgGracenotePassword').value = '';
    const totalDays = [7, 10, 14].includes(Number(data.days)) ? Number(data.days) : 14;
    el('apEpgGracenoteDays').value = String(totalDays);
    if (el('apEpgGracenoteDetailDays')) {
      el('apEpgGracenoteDetailDays').value = String(
        [1, 7, 14].includes(Number(data.detailDays)) ? Number(data.detailDays) : Math.min(totalDays, 7)
      );
    }
    clampGracenoteDetailDays();
    const savedMode = ['active', 'all', 'selected'].includes(data.channelMode) ? data.channelMode : 'all';
    el('apEpgChannelModeActive').checked = savedMode === 'active';
    el('apEpgChannelModeAll').checked = savedMode === 'all';
    el('apEpgChannelModeSelected').checked = savedMode === 'selected';
    lastChannelMode = savedMode;
    channelSelectionBeforeAll = null;
    el('apEpgReception').value = data.reception || '';
    el('apEpgAutoTime').value = data.autoUpdateTime || '';
    el('apEpgAutoZone').value =
      data.autoUpdateTimeZone || browserTimeZone();
    el('apEpgLocalMode').value = data.localImportMode || '';
    el('apEpgLocalLocation').value = '';
    el('apEpgLocalConfigured').textContent =
      data.localImportConfigured
        ? t('epg.localStored')
        : t('epg.localNotStored');
    positionGracenoteDays();
    syncSource();
  }

  async function load() {
    stopPolling();
    try {
      const me = await api('me');
      readOnly = !!(me && me.readOnly);
      if (!me || !me.authed) {
        showSessionNotice(el('apEpgMessage'));
        return;
      }
      const data = await api('epg/config');
      config = data;
      fillForm(data);
      await loadChannels();
      renderStatus(data);
      await lookupLineups();
      if ((data.guide && data.guide.running) || (data.localImport && data.localImport.running)) schedulePoll();
      setMessage('');
    } catch (err) {
      if (err.authRequired) showSessionNotice(el('apEpgMessage'));
      else setMessage(err.message, true);
    }
  }

  function browserTimeZone() {
    try { return Intl.DateTimeFormat().resolvedOptions().timeZone || ''; } catch (_) { return ''; }
  }

  el('apEpgSource').addEventListener('change', async () => {
    rememberCurrentProvider();
    const source = el('apEpgSource').value || 'tvtv';
    const seq = ++sourceLoadSeq;
    stopPolling();
    sourceLoading = true;
    syncSource();
    updateControls();
    setMessage('');
    try {
      const data = await api('epg/config?source=' + encodeURIComponent(source));
      if (seq !== sourceLoadSeq || source !== el('apEpgSource').value) return;
      config = data;
      fillForm(data);
      restoreProviderState(source);
      await loadChannels();
      renderStatus(data);
      if (source === 'tvtv') await lookupLineups();
      if ((data.guide && data.guide.running) || (data.localImport && data.localImport.running)) schedulePoll();
    } catch (err) {
      if (err.authRequired) showSessionNotice(el('apEpgMessage'));
      else if (seq === sourceLoadSeq) setMessage(err.message, true);
    } finally {
      if (seq === sourceLoadSeq) {
        sourceLoading = false;
        updateControls();
      }
    }
  });
  el('apEpgLocalMode').addEventListener('change', () => { syncSource(); updateControls(); });
  el('apEpgChannelModeAll').addEventListener('change', handleChannelModeChange);
  el('apEpgChannelModeActive').addEventListener('change', handleChannelModeChange);
  el('apEpgChannelModeSelected').addEventListener('change', handleChannelModeChange);
  el('apEpgChannelFilter').addEventListener('input', updateChannelSummary);
  el('apEpgChannelList').addEventListener('change', updateChannelSummary);
  el('apEpgLoadChannels').addEventListener('click', loadChannels);
  el('apEpgSelectAllChannels').addEventListener('click', () => {
    el('apEpgChannelModeSelected').checked = true;
    el('apEpgChannelModeAll').checked = false;
    el('apEpgChannelModeActive').checked = false;
    lastChannelMode = 'selected';
    channelSelectionBeforeAll = null;
    el('apEpgChannelList').querySelectorAll('input[type="checkbox"]').forEach((input) => { input.checked = true; });
    updateChannelControls();
  });
  el('apEpgClearChannels').addEventListener('click', () => {
    el('apEpgChannelModeSelected').checked = true;
    el('apEpgChannelModeAll').checked = false;
    el('apEpgChannelModeActive').checked = false;
    lastChannelMode = 'selected';
    channelSelectionBeforeAll = null;
    el('apEpgChannelList').querySelectorAll('input[type="checkbox"]').forEach((input) => { input.checked = false; });
    updateChannelControls();
  });
  el('apEpgEnabled').addEventListener('change', updateControls);
  if (el('apEpgGracenoteDays')) el('apEpgGracenoteDays').addEventListener('change', clampGracenoteDetailDays);
  if (el('apEpgGracenoteDetailDays')) el('apEpgGracenoteDetailDays').addEventListener('change', clampGracenoteDetailDays);
  el('apEpgPostal').addEventListener('input', () => scheduleLookup(450));
  el('apEpgReception').addEventListener('change', () => { clearTimeout(lookupTimer); lookupLineups(); });

  el('apEpgForm').addEventListener('submit', async (event) => {
    event.preventDefault();
    if (readOnly || saving) return;
    const source = el('apEpgSource').value || 'tvtv';
    const enabled = el('apEpgEnabled').checked;
    const postal = el('apEpgPostal').value.trim();
    const gracenotePostal = el('apEpgGracenotePostal').value.trim();
    const gracenoteUsername = el('apEpgGracenoteUsername').value.trim();
    const gracenotePassword = el('apEpgGracenotePassword').value;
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
    if (source === 'gracenote' && enabled && !gracenotePostal) {
      setMessage(t('epg.needGracenotePostal'), true);
      el('apEpgGracenotePostal').focus();
      return;
    }
    if (source === 'gracenote' && !!gracenoteUsername !== !!gracenotePassword) {
      setMessage(t('epg.needGracenoteCredentials'), true);
      el(gracenoteUsername ? 'apEpgGracenotePassword' : 'apEpgGracenoteUsername').focus();
      return;
    }
    const channelSelection = channelMode() === 'selected' ? selectedChannelIds() : [];
    const body = {
      enabled: enabled,
      source: source,
      postalCode: source === 'gracenote' ? gracenotePostal : (source === 'tvtv' ? postal : ''),
      country: source === 'gracenote' ? el('apEpgGracenoteCountry').value : 'CA',
      reception: reception,
      provider: chosen ? chosen.name : (reception === 'antenna' ? 'Antenne locale (OTA)' : ''),
      lineupId: chosen ? chosen.lineupId : '',
      headendId: chosen ? chosen.headendId : '',
      device: chosen ? chosen.device : '',
      lineupType: chosen ? chosen.type : (reception === 'antenna' ? 'OTA' : ''),
      lineupName: chosen ? chosen.name : (reception === 'antenna' ? 'Antenne locale (OTA)' : ''),
      days: source === 'gracenote' ? Number(el('apEpgGracenoteDays').value) : 14,
      detailDays: source === 'gracenote' && el('apEpgGracenoteDetailDays')
        ? Number(el('apEpgGracenoteDetailDays').value)
        : 0,
      autoUpdateTime: autoUpdateTime,
      autoUpdateTimeZone: autoUpdateTime
        ? (el('apEpgAutoZone').value.trim() || browserTimeZone())
        : '',
      localImportMode: source === 'local'
        ? el('apEpgLocalMode').value
        : '',
      localImportLocation: source === 'local'
        ? el('apEpgLocalLocation').value.trim()
        : '',
      gracenoteUsername: source === 'gracenote' ? gracenoteUsername : '',
      gracenotePassword: source === 'gracenote' ? gracenotePassword : '',
      channelMode: channelMode(),
      selectedChannels: channelSelection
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
      if (err.authRequired) showSessionNotice(el('apEpgMessage'));
      else setMessage(err.message, true);
    } finally {
      saving = false;
      updateControls();
    }
  });

  el('apEpgRemoveLocal').addEventListener('click', async () => {
    if (readOnly || saving || sourceLoading) return;
    if (el('apEpgSource').value !== 'local') return;
    if (!config || !config.localImportConfigured) return;

    if (config.localImport && config.localImport.running) {
      setMessage(t('epg.removeLocalRunning'), true);
      return;
    }

    const dialog = el('apEpgRemoveLocalDialog');
    if (!dialog || typeof dialog.showModal !== 'function') {
      setMessage(t('epg.removeLocalRunning'), true);
      return;
    }

    const confirmed = await new Promise((resolve) => {
      const cancel = el('apEpgRemoveLocalCancel');
      const accept = el('apEpgRemoveLocalConfirm');

      const cleanup = () => {
        cancel.removeEventListener('click', onCancel);
        accept.removeEventListener('click', onAccept);
        dialog.removeEventListener('cancel', onCancel);
      };

      const finish = (value) => {
        cleanup();
        dialog.close();
        resolve(value);
      };

      const onCancel = (event) => {
        event.preventDefault();
        finish(false);
      };

      const onAccept = () => finish(true);

      cancel.addEventListener('click', onCancel);
      accept.addEventListener('click', onAccept);
      dialog.addEventListener('cancel', onCancel);

      dialog.showModal();
    });

    if (!confirmed) return;

    saving = true;
    updateControls();

    try {
      const result = await api('epg/local/remove', {
        method: 'POST'
      });

      config = result;
      fillForm(result);
      renderStatus(result);
      setMessage(t('epg.removeLocalSuccess'));
    } catch (err) {
      if (err.authRequired) showSessionNotice(el('apEpgMessage'));
      else setMessage(err.message, true);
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

  el('apEpgRefresh').addEventListener('click', async () => {
    const source = el('apEpgSource').value || 'tvtv';
    if (readOnly || saving ||
        (source !== 'gracenote' && source !== 'tvtv' &&
         !(source === 'local' && el('apEpgLocalMode').value)) ||
        !el('apEpgEnabled').checked ||
        (config && config.guide && config.guide.running)) return;

    saving = true;
    updateControls();
    setMessage(t('epg.refreshStarting'));

    try {
      const result = await api('epg/refresh?source=' + encodeURIComponent(source), { method: 'POST' });

      if (!result || !result.started)
        throw new Error(t('epg.refreshFailed'));

      setMessage(t('epg.refreshStarted'));
      await load();
      schedulePoll();
    } catch (err) {
      if (err.authRequired) showSessionNotice(el('apEpgMessage'));
      else setMessage(err.message || t('epg.refreshFailed'), true);
    } finally {
      saving = false;
      updateControls();
    }
  });

  el('apEpgImport').addEventListener('click', async () => {
    const file = el('apEpgFile').files[0];
    const gracenote = el('apEpgSource').value === 'gracenote';
    if (!file || readOnly || saving || !el('apEpgEnabled').checked || (!gracenote && el('apEpgSource').value !== 'local')) return;
    const isXmltv = gracenote || /\.(xml|xmltv)$/i.test(file.name);
 const maxBytes = isXmltv ? 64 * 1024 * 1024 : 2 * 1024 * 1024;
 if (file.size > maxBytes) {
   setMessage(t('epg.tooLarge'), true);
   return;
 }
    setMessage(t(gracenote ? 'epg.gracenoteImporting' : 'epg.importing'));
    try {
      const bytes = await file.arrayBuffer();
      await api('epg/import?source=' + encodeURIComponent(el('apEpgSource').value) +
        '&filename=' + encodeURIComponent(file.name), { method: 'POST', rawBody: bytes, headers: { 'Content-Type': isXmltv ? 'application/xml' : 'application/json' } });
      await load();
      setMessage(t(gracenote ? 'epg.gracenoteImported' : 'epg.imported'));
    } catch (err) {
      if (err.authRequired) showSessionNotice(el('apEpgMessage'));
      else setMessage(err.message, true);
    }
  });

  function setupSchedulesDirectToggle() {
    const toggle = el('apEpgShowSd');
    const storageKey = 'nextpvr-artwork-show-schedules-direct';
    let visible = false;
    try {
      visible = window.localStorage.getItem(storageKey) === '1';
    } catch (_) {
      visible = false;
    }
    function apply() {
      document.documentElement.classList.toggle('ap-sd-visible', visible);
      if (toggle) toggle.checked = visible;
    }
    apply();
    if (!toggle) return;
    toggle.addEventListener('change', () => {
      visible = !!toggle.checked;
      try {
        window.localStorage.setItem(storageKey, visible ? '1' : '0');
      } catch (_) { /* stockage indisponible : préférence non persistée */ }
      apply();
    });
  }

  function init() {
    if (window.__apNextpvrEpgWired) return;
    window.__apNextpvrEpgWired = true;
    ensureHideUnselectedButton();
    applyLanguage();
    ensureGracenoteControls();
    bindHideUnselectedButton();
    setupSchedulesDirectToggle();
    load();
  }

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', init);
  } else {
    init();
  }
  window.addEventListener('load', () => {
    applyLanguage();
    if (window.__apNextpvrEpgWired) syncSource();
  });
  window.addEventListener('storage', (event) => {
    if (!event || (event.key && event.key !== 'npvr_portal_lang')) return;
    applyLanguage();
    updateChannelSummary();
    if (config) renderStatus(config);
  });
})();

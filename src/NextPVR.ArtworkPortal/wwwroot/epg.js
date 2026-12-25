'use strict';
// Optional offline guide configuration; all other portal features remain independent.
(function (P) {
  const el = (id) => document.getElementById(id);
  const dialog = el('epgDialog');
  if (!dialog) return;
  const t = (key) => window.I18n.t(key);
  let available = false;
  function message(key, bad = false) {
    const target = el('epgMessage');
    target.textContent = t(key);
    target.style.color = bad ? '#bf4545' : '';
  }
  function refresh() {
    el('epgDownload').hidden = !available;
    el('epgImport').disabled = !el('epgEnabled').checked || P.state.readOnly;
    el('epgSave').disabled = P.state.readOnly;
    for (const id of ['epgEnabled', 'epgPostal', 'epgReception', 'epgProvider']) el(id).disabled = P.state.readOnly;
  }
  async function load() {
    try {
      const data = await P.api('api/epg/config');
      el('epgEnabled').checked = !!data.enabled;
      el('epgPostal').value = data.postalCode || '';
      el('epgReception').value = data.reception || '';
      el('epgProvider').value = data.provider || '';
      available = !!data.xmltvAvailable;
      message('epg.ready');
    } catch (err) { el('epgMessage').textContent = err.message; }
    refresh();
  }
  el('btnEpg').addEventListener('click', () => {
    if (!dialog.open) dialog.showModal();
    load();
  });
  el('closeEpg').addEventListener('click', () => dialog.close());
  el('epgClose').addEventListener('click', () => dialog.close());
  dialog.addEventListener('click', (event) => { if (event.target === dialog) dialog.close(); });
  el('epgEnabled').addEventListener('change', refresh);
  el('epgForm').addEventListener('submit', async (event) => {
    event.preventDefault();
    if (P.state.readOnly) return;
    try {
      const result = await P.api('api/epg/config', { method: 'POST', body: {
        enabled: el('epgEnabled').checked,
        postalCode: el('epgPostal').value,
        reception: el('epgReception').value,
        provider: el('epgProvider').value,
      }});
      el('epgPostal').value = result.postalCode;
      available = !!result.xmltvAvailable;
      message('epg.saved');
    } catch (err) { el('epgMessage').textContent = err.message; }
    refresh();
  });
  el('epgImport').addEventListener('click', async () => {
    const file = el('epgFile').files[0];
    if (!file || P.state.readOnly || !el('epgEnabled').checked) return;
    if (file.size > 2 * 1024 * 1024) { message('epg.tooLarge', true); return; }
    try {
      const response = await fetch('api/epg/import', {
        method: 'POST', credentials: 'same-origin',
        headers: { 'Content-Type': 'application/json', 'X-Portal-Action': '1' },
        body: await file.arrayBuffer(),
      });
      const result = await response.json();
      if (!response.ok) throw new Error(result.error || 'HTTP ' + response.status);
      available = true;
      message('epg.imported');
    } catch (err) { el('epgMessage').textContent = err.message; }
    refresh();
  });
})(window.P);

'use strict';
// Opt-in proposal editor. It never calls NextPVR's native channel update API.
(function (P) {
  const dialog = document.getElementById('epgDialog');
  const openButton = document.getElementById('btnEpg');
  if (!dialog || !openButton) return;

  const section = document.createElement('section');
  section.id = 'epgMappings';
  section.style.cssText = 'margin:1.25rem 0;padding:1rem;border:1px solid #4c5b75;border-radius:8px';
  section.innerHTML = `
    <h3>Association XMLTV / NextPVR — préparation locale</h3>
    <p>Les associations sont sauvegardées séparément. Aucune chaîne, source EPG ou programmation NextPVR n'est modifiée. Appliquer ensuite manuellement dans Settings → Channels (instance de test uniquement).</p>
    <p id="epgMapStatus" role="status" aria-live="polite"></p>
    <div style="display:flex;flex-wrap:wrap;gap:.6rem">
      <label>Chaîne NextPVR<br><select id="epgMapNext"></select></label>
      <label>Chaîne XMLTV<br><select id="epgMapXmltv"></select></label>
      <button type="button" id="epgMapAdd">Associer</button>
      <button type="button" id="epgMapSuggest">Proposer les noms identiques</button>
    </div>
    <div id="epgMapList" style="margin:.75rem 0;max-height:16rem;overflow:auto"></div>
    <button type="button" id="epgMapSave">Enregistrer les associations locales</button>`;
  const slot = document.getElementById('epgMappingsSlot');
  if (!slot) return;
  const panel = document.createElement('details');
  panel.className = 'epg-panel';
  const summary = document.createElement('summary');
  summary.textContent = 'Association des chaînes XMLTV / NextPVR';
  panel.append(summary, section);
  slot.appendChild(panel);
  const el = (id) => document.getElementById(id);
  let data = null;
  let mapping = [];
  const status = (text, error) => { el('epgMapStatus').textContent = text; el('epgMapStatus').style.color = error ? '#f87171' : ''; };
  const readOnly = () => !!P.state.readOnly;

  function option(select, value, text) {
    const opt = document.createElement('option');
    opt.value = String(value); opt.textContent = text; select.appendChild(opt);
  }
  function draw() {
    if (!data) return;
    for (const id of ['epgMapNext', 'epgMapXmltv']) el(id).replaceChildren();
    for (const c of data.nextPvrChannels) option(el('epgMapNext'), c.id, (c.number ? c.number + ' — ' : '') + c.name);
    for (const c of data.xmltvChannels) option(el('epgMapXmltv'), c.id, c.name + ' (' + c.id + ')');
    const list = el('epgMapList'); list.replaceChildren();
    for (const [index, m] of mapping.entries()) {
      const n = data.nextPvrChannels.find(c => c.id === m.nextPvrId);
      const x = data.xmltvChannels.find(c => c.id === m.xmltvId);
      const row = document.createElement('div');
      row.style.cssText = 'display:flex;gap:1rem;align-items:center;margin:.35rem 0';
      const label = document.createElement('span');
      label.textContent = (n ? n.name : String(m.nextPvrId)) + ' → ' + (x ? x.name + ' (' + x.id + ')' : m.xmltvId);
      const remove = document.createElement('button'); remove.type = 'button';
      remove.textContent = 'Retirer'; remove.disabled = readOnly();
      remove.addEventListener('click', () => { mapping.splice(index, 1); draw(); });
      row.append(label, remove); list.appendChild(row);
    }
    for (const id of ['epgMapAdd', 'epgMapSuggest', 'epgMapSave'])
      el(id).disabled = readOnly() || !data.databaseAvailable || !data.xmltvChannels.length;
  }
  async function load() {
    try {
      data = await P.api('api/epg/mappings');
      mapping = data.mappings.slice(); draw();
      status(data.message || `Inventaire : ${data.nextPvrChannels.length} chaînes NextPVR, ${data.xmltvChannels.length} chaînes XMLTV. Aucun changement natif.`);
    } catch (e) { status(e.message, true); }
  }
  openButton.addEventListener('click', load);
  el('epgMapAdd').addEventListener('click', () => {
    if (!data || readOnly()) return;
    const nextPvrId = Number(el('epgMapNext').value);
    const xmltvId = el('epgMapXmltv').value;
    if (!nextPvrId || !xmltvId) return;
    if (mapping.some(m => m.nextPvrId === nextPvrId || m.xmltvId === xmltvId)) {
      status('Un seul appariement par chaîne. Retirer l’ancien avant de remplacer.', true); return;
    }
    mapping.push({ nextPvrId, xmltvId }); draw(); status('Association préparée (non enregistrée).');
  });
  el('epgMapSuggest').addEventListener('click', () => {
    if (!data || readOnly()) return;
    let added = 0;
    for (const s of data.suggestions) {
      if (!mapping.some(m => m.nextPvrId === s.nextPvrId || m.xmltvId === s.xmltvId)) {
        mapping.push({ nextPvrId: s.nextPvrId, xmltvId: s.xmltvId }); added++;
      }
    }
    draw(); status(`${added} proposition(s) ajoutée(s) localement; vérifier avant d’enregistrer.`);
  });
  el('epgMapSave').addEventListener('click', async () => {
    if (readOnly() || !data) return;
    try {
      data = await P.api('api/epg/mappings', { method: 'POST', body: { mappings: mapping } });
      mapping = data.mappings.slice(); draw();
      status('Associations locales enregistrées. Aucun changement dans NextPVR : effectuer la sélection manuellement dans Settings → Channels.');
    } catch (e) { status(e.message, true); }
  });
})(window.P);

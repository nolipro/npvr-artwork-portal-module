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

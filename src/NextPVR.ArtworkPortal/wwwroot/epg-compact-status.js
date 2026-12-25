'use strict';
// Read-only guide status. Detailed test controls remain guarded by their own
// loopback+TVTV_TEST_ONLY checks inside app.js and by the backend.
(function () {
  const button = document.getElementById('btnEpg');
  const node = document.getElementById('epgTvtvGuideStatus');
  if (!button || !node) return;
  const loopback = location.protocol === 'http:' &&
    ['localhost', '127.0.0.1'].includes(location.hostname) && location.port === '18867';
  if (!loopback) return; // Never query or display test diagnostics on production.
  button.addEventListener('click', async () => {
    node.textContent = 'Lecture de l’état du guide…';
    try {
      const response = await fetch('api/epg/tvtv', {
        method: 'GET', credentials: 'same-origin', cache: 'no-store',
        headers: { 'Accept': 'application/json' }
      });
      if (!response.ok) { node.textContent = `État indisponible (HTTP ${response.status}).`; return; }
      const status = await response.json();
      if (!status || status.enabled !== true) {
        node.textContent = 'Connecteur TVTV désactivé sur cette instance.'; return;
      }
      if (!status.present) { node.textContent = 'Aucun guide TVTV importé.'; return; }
      const size = Number.isFinite(status.bytes) && status.bytes >= 0 ?
        ` · ${(status.bytes / 1024).toLocaleString('fr-CA', {maximumFractionDigits: 1})} Kio` : '';
      const stamp = status.updatedUtc && !Number.isNaN(Date.parse(status.updatedUtc)) ?
        ` · ${new Date(status.updatedUtc).toLocaleString('fr-CA')}` : '';
      node.textContent = `Guide XMLTV disponible${size}${stamp}. Association et mise à jour NextPVR manuelles.`;
    } catch (_) { node.textContent = 'État du guide temporairement indisponible.'; }
  });
})();

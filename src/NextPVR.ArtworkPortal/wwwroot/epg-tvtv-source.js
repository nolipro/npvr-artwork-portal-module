'use strict';
// Optional TVTV source URL is a test-only manual operation, not an automatic scraper.
(function (P) {
  const mount = document.getElementById('tvtvSourceSlot');
  const open = document.getElementById('btnEpg');
  if (!mount || !open) return;
  const testHost = location.protocol === 'http:' &&
    ['localhost', '127.0.0.1'].includes(location.hostname) && location.port === '18867';
  if (!testHost) return;

  let initialized = false;
  open.addEventListener('click', async () => {
    if (initialized) return;
    try {
      const response = await fetch('api/epg/tvtv', {
        method: 'GET', credentials: 'same-origin', cache: 'no-store', headers: {Accept: 'application/json'}
      });
      if (!response.ok || !((await response.json()) || {}).enabled) return;
    } catch (_) { return; }
    initialized = true;
    const panel = document.createElement('details');
    panel.className = 'epg-panel';
    const summary = document.createElement('summary');
    summary.textContent = 'Source TVTV autorisée (test local)';
    const content = document.createElement('div');
    content.className = 'epg-panel-body';
    const note = document.createElement('p');
    note.className = 'hint';
    note.textContent = 'URL HTTPS de données XMLTV/JSON TVTV autorisées seulement. Aucun endpoint officiel ni récupération automatique n’est présumé.';
    const label = document.createElement('label');
    label.setAttribute('for', 'tvtvSourceUrl');
    label.textContent = 'Adresse HTTPS du guide autorisé';
    const input = document.createElement('input');
    input.id = 'tvtvSourceUrl'; input.type = 'url';
    input.placeholder = 'https://www.tvtv.ca/…'; input.autocomplete = 'off';
    input.style.cssText = 'display:block;width:100%;margin:.45rem 0 .75rem';
    const button = document.createElement('button');
    button.type = 'button'; button.className = 'btn btn-ghost';
    button.textContent = 'Importer depuis cette URL (test)';
    button.disabled = !!P.state.readOnly;
    const status = document.createElement('p');
    status.setAttribute('role', 'status'); status.setAttribute('aria-live', 'polite');
    const technical = document.createElement('details');
    technical.className = 'epg-technical';
    const title = document.createElement('summary');
    title.textContent = 'Afficher les détails techniques';
    const pre = document.createElement('pre');
    technical.append(title, pre);
    content.append(note, label, input, button, status, technical);
    panel.append(summary, content);
    mount.append(panel);
    button.addEventListener('click', async () => {
      if (P.state.readOnly || button.disabled) return;
      let parsed;
      try { parsed = new URL(input.value); } catch (_) { status.textContent = 'Adresse HTTPS TVTV invalide.'; return; }
      if (parsed.protocol !== 'https:' || !['tvtv.ca', 'www.tvtv.ca'].includes(parsed.hostname) ||
          parsed.username || parsed.password || parsed.port) {
        status.textContent = 'Seule une URL HTTPS autorisée de tvtv.ca est acceptée.'; return;
      }
      button.disabled = true;
      status.textContent = 'Importation autorisée en cours…';
      pre.textContent = '';
      try {
        const response = await fetch('api/epg/tvtv', {
          method: 'POST', credentials: 'same-origin', cache: 'no-store',
          headers: {'Accept': 'application/json', 'Content-Type': 'application/json', 'X-Portal-Action': '1'},
          body: JSON.stringify({sourceUrl: parsed.href})
        });
        const text = await response.text();
        let result;
        try { result = JSON.parse(text); } catch (_) { result = {error: 'Réponse non JSON'}; }
        pre.textContent = JSON.stringify({httpStatus: response.status, response: result}, null, 2);
        if (response.status === 401 && typeof P.state.onUnauthorized === 'function') P.state.onUnauthorized();
        status.textContent = response.ok && result.ok === true
          ? `Importation réussie : ${result.channels ?? 0} chaîne(s), ${result.programmes ?? 0} émission(s). Mise à jour NextPVR manuelle.`
          : `Échec de l’importation (HTTP ${response.status}).`;
      } catch (_) { status.textContent = 'Connexion au serveur local impossible.'; }
      finally { button.disabled = !!P.state.readOnly; }
    });
  });
})(window.P);

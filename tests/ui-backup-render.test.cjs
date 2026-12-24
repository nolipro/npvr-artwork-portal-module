'use strict';
// Lightweight DOM/JS smoke assertions for backup layout with a fake portal.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = path.join(__dirname, '..');
const app = fs.readFileSync(path.join(root, 'src/NextPVR.ArtworkPortal/wwwroot/app.js'), 'utf8');
const css = fs.readFileSync(path.join(root, 'src/NextPVR.ArtworkPortal/wwwroot/style.css'), 'utf8');
const html = fs.readFileSync(path.join(root, 'src/NextPVR.ArtworkPortal/wwwroot/index.html'), 'utf8');
const lang = fs.readFileSync(path.join(root, 'src/NextPVR.ArtworkPortal/wwwroot/i18n.js'), 'utf8');

for (const token of ['class="backup-thumb"', 'class="backup-thumb-img"', 'class="backup-thumb-empty"',
  'data-action="restore-backup"', 'data-action="delete-backup"', 'backup-files', 'backup-main']) {
  assert.ok(app.includes(token), `missing in app: ${token}`);
}
assert.match(app, /api\/backups\/thumbnail\?name=\$\{encodeURIComponent\(b.name\)\}/);
assert.match(app, /loading="lazy"/);
assert.match(app, /escAttr\(t\('backups\.thumbnailAlt'\)\)/);
assert.match(app, /addEventListener\('error',[\s\S]*?backup-thumb-empty/);
assert.match(css, /\.backup-thumb-img\s*\{[^}]*object-fit:\s*contain/);
assert.match(css, /\.backup-item\s*\{[^}]*background:\s*var\(--panel\)/);
assert.match(css, /@media \(max-width: 460px\)/);
assert.ok(html.includes('id="backupsDialog"') && html.includes('id="backupsList"'));
for (const key of ['backups.thumbnailAlt', 'backups.noThumbnail']) {
  assert.equal(lang.split(`'${key}'`).length - 1, 2, `${key} in FR and EN`);
}
console.log('PASS backups UI thumbnail + actions + theme + fallback (static smoke)');

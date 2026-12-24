'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const app = fs.readFileSync(path.join(__dirname, '../src/NextPVR.ArtworkPortal/wwwroot/app.js'), 'utf8');
const start = app.indexOf('  function renderBackups(data) {');
const end = app.indexOf('  async function loadBackups()', start);
assert.ok(start >= 0 && end > start, 'backup render function exists');
const renderSrc = app.slice(start, end);
let html = '';
const elements = { backupsList: { set innerHTML(value) { html = value; } } };
const escape = (value) => String(value ?? '').replace(/[&<>"']/g,
  (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const labels = {
  'backups.thumbnailAlt': 'Saved image', 'backups.noThumbnail': 'No saved image',
  'backups.restore': 'Restore', 'backups.delete': 'Delete', 'backups.noFiles': 'None',
};
const execute = new Function('els', 't', 'esc', 'escAttr', 'backupTime', 'backupActionLabel', 'state',
  renderSrc + '\nreturn renderBackups;');
const state = { readOnly: false };
const render = execute(elements, (k) => labels[k] || k, escape, escape, (v) => v, (v) => v, state);
const base = 'Exemple <test> & amis';
render({ backups: [
  { name: '20261224-120000-test-abc', action: 'upload', time: '2026-12-24', base,
    files: ['Exemple.jpg'], addedFiles: [], thumbnailFile: 'Exemple.jpg' },
  { name: '20261224-120100-test-def', action: 'upload', time: '2026-12-24', base: 'Second',
    files: ['Second-catalog.xml'], addedFiles: [], thumbnailFile: null },
] });
assert.match(html, /api\/backups\/thumbnail\?name=20261224-120000-test-abc/);
assert.match(html, /class="backup-thumb-img"/);
assert.match(html, /class="backup-thumb-empty"/);
assert.match(html, /Exemple &lt;test&gt; &amp; amis/);
assert.equal((html.match(/data-action="restore-backup"/g) || []).length, 2);
assert.equal((html.match(/data-action="delete-backup"/g) || []).length, 2);
assert.match(html, /Second-catalog.xml/);
state.readOnly = true;
render({ backups: [{ name: '20261224-120100-test-def', action: 'upload', time: '2026-12-24', base: 'Second', files: [], addedFiles: [] }] });
assert.equal((html.match(/disabled>/g) || []).length, 2, 'both actions disabled read-only');
console.log('PASS backups list rendering with snapshot, fallback, escaped names, actions and read-only');

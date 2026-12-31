'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');
const base = path.resolve(__dirname, '../src/NextPVR.ArtworkPortal');
const read = (file) => fs.readFileSync(path.join(base, file), 'utf8');

test('XMLTV automation UI fields and legacy manual import coexist', () => {
  const html = read('wwwroot/index.html');
  for (const id of ['epgLocalAutomatic', 'epgLocalMode', 'epgLocalLocation', 'epgLocalConfigured',
    'epgScheduleFields', 'epgAutoTime', 'epgAutoZone', 'epgImport', 'epgFile', 'epgRefresh']) {
    assert.match(html, new RegExp('id="' + id + '"'));
  }
  const js = read('wwwroot/epg.js');
  assert.match(js, /localImportMode:\s*source === 'local'/);
  assert.match(js, /localImportLocation:\s*source === 'local'/);
  assert.match(js, /epg\.localNextRun/);
  assert.match(js, /epg\.localLastAttempt/);
  assert.match(js, /2 \* 1024 \* 1024/);
  assert.match(js, /64 \* 1024 \* 1024/);
});

test('French and English translations exist for all new UI keys', () => {
  const js = read('wwwroot/i18n.js');
  const fr = js.slice(js.indexOf('    fr: {'), js.indexOf('    en: {'));
  const en = js.slice(js.indexOf('    en: {'));
  for (const key of ['localMode', 'localOff', 'localFile', 'localHttps', 'localLocation',
    'localLocationPlaceholder', 'localAllowedHint', 'localTimeZone', 'localStored',
    'localNotStored', 'localLastAttempt', 'localLastSuccess', 'localNextRun',
    'localNoSchedule', 'localRunState', 'localRunning', 'localFailed', 'localIdle']) {
    for (const language of [fr, en]) assert.ok(language.includes("'epg." + key + "':"), key);
  }
});

test('Gracenote, TVTV.ca and manually imported feeds retain separate outputs', () => {
  const settings = read('EpgSettings.cs');
  assert.match(settings, /public string XmltvPath => Path\.Combine\(_directory, "epg\.xml"\)/);
  assert.match(settings, /public string TvtvXmltvPath => Path\.Combine\(_directory, "tvtv\.xml"\)/);
  assert.match(settings, /public string GracenoteXmltvPath => Path\.Combine\(_directory, "gracenote\.xml"\)/);
  const api = read('EpgApi.cs');
  assert.match(api, /XmltvConverter\.Convert\(content\)/);
  assert.match(api, /settings\.WriteGracenoteXmltv\(content\)/);
  assert.match(api, /settings\.WriteXmltv\(xml\)/);
  const auto = read('LocalXmltvSource.cs');
  assert.match(auto, /_settings\.WriteLocalXmltvBytes\(bytes\)/);
  assert.doesNotMatch(auto, /WriteGracenoteXmltv|WriteTvtvXmltv/);
});

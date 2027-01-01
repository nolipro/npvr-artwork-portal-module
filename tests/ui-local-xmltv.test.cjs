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
  assert.match(html, /data-i18n="epg\.sourceLocal">Fichier local \(JSON\)</);
  assert.match(html, /id="epgImport"[^>]*data-i18n="epg\.import">Convertir en XMLTV</);
  const js = read('wwwroot/epg.js');
  assert.match(js, /localImportMode:\s*source === 'local'/);
  assert.match(js, /localImportLocation:\s*source === 'local'/);
  assert.match(js, /epg\.localNextRun/);
  assert.match(js, /epg\.localLastAttempt/);
  assert.match(js, /epg\.importedFile/);
  assert.match(js, /2 \* 1024 \* 1024/);
  assert.match(js, /64 \* 1024 \* 1024/);
  assert.doesNotMatch(js, /if \(source === 'local'\) \{\s*channels = \[\];/);
  assert.match(js, /filename=' \+ encodeURIComponent\(file\.name\)/);
  assert.match(js, /data\.source === 'local' \? data\.localXmltvPath/);
});

test('French and English translations exist for all new UI keys', () => {
  const js = read('wwwroot/i18n.js');
  const fr = js.slice(js.indexOf('    fr: {'), js.indexOf('    en: {'));
  const en = js.slice(js.indexOf('    en: {'));
  for (const key of ['localMode', 'localOff', 'localFile', 'localHttps', 'localLocation',
    'localLocationPlaceholder', 'localAllowedHint', 'localTimeZone', 'localStored',
    'localNotStored', 'localLastAttempt', 'localLastSuccess', 'localNextRun',
    'localNoSchedule', 'localRunState', 'localRunning', 'localFailed', 'localIdle',
    'importedFile']) {
    for (const language of [fr, en]) assert.ok(language.includes("'epg." + key + "':"), key);
  }
  const cs = read('I18n.cs');
  assert.match(cs, /\["epg\.importedFile"\] = "Fichier importé"/);
  assert.match(cs, /\["epg\.importedFile"\] = "Imported file"/);
});

test('Gracenote, TVTV.ca and manually imported feeds retain separate outputs', () => {
  const settings = read('EpgSettings.cs');
  assert.match(settings, /public string XmltvPath => Path\.Combine\(_directory, NormalizeLocalGuideFileName\(_local\.LocalGuideFileName\)\)/);
  assert.match(settings, /public string TvtvXmltvPath => Path\.Combine\(_directory, "tvtv\.xml"\)/);
  assert.match(settings, /public string GracenoteXmltvPath => Path\.Combine\(_directory, "gracenote\.xml"\)/);
  assert.match(settings, /ReservedLocalGuideFileNames/);
  assert.match(settings, /NormalizeLocalGuideFileName/);
  const api = read('EpgApi.cs');
  assert.match(api, /XmltvConverter\.Convert\(content\)/);
  assert.match(api, /settings\.WriteGracenoteXmltv\(content\)/);
  assert.match(api, /settings\.WriteXmltv\(xml, uploadName\)/);
  assert.match(api, /settings\.WriteLocalXmltvBytes\(content, uploadName\)/);
  assert.match(api, /Request\.Query\["filename"\]/);
  assert.match(api, /guideFile = Path\.GetFileName\(settings\.GuidePathFor\(source\)\)/);
  const auto = read('LocalXmltvSource.cs');
  assert.match(auto, /_settings\.WriteLocalXmltvBytes\(bytes\)/);
  assert.doesNotMatch(auto, /WriteGracenoteXmltv|WriteTvtvXmltv/);
});

test('embedded NextPVR panel supports local filename, channels and source registration', () => {
  const embed = read('wwwroot/epg-nextpvr.js');
  assert.doesNotMatch(embed, /source === 'local';\s*$/m);
  assert.doesNotMatch(embed, /message\.textContent = t\('epg\.channelsRemoteOnly'\)/);
  assert.match(embed, /data\.source === 'local' \? data\.localXmltvPath/);
  assert.match(embed, /epg\.importedFile/);
  assert.match(embed, /filename=' \+ encodeURIComponent\(file\.name\)/);
  assert.match(embed, /\(data\.localImport && data\.localImport\.running\)/);
  assert.match(embed, /source !== 'gracenote' && source !== 'tvtv' && source !== 'local'/);
  const ui = read('NextPvrUi.cs');
  assert.match(ui, /"epg\.importedFile"/);
  const epg = read('wwwroot/epg.js');
  assert.match(epg, /data\.source === 'tvtv' \|\| data\.source === 'gracenote' \|\| data\.source === 'local'/);
});

test('guide artwork uses actual orientation and prioritizes guide suggestions', () => {
  const detail = read('wwwroot/detail.js');
  assert.match(detail, /function previewOrientation\(item\)/);
  assert.match(detail, /naturalWidth/);
  assert.match(detail, /naturalHeight/);
  assert.match(detail, /guideSuggestionAllowed\(entry\.item\.url, kind, entry\.orientation\)/);
  assert.match(detail, /guideSuggestionAllowed\(entry\.x\.url, kind, entry\.orientation\)/);
  assert.match(detail, /height > width \? 'poster' : 'landscape'/);
  assert.match(detail, /\.replace\(\/_\[A-Za-z\]\{0,5\}\\d\{5,\}\$\/, ''\)/);
  assert.ok(detail.indexOf('loadGuideGroups(title, kind),') < detail.indexOf('loadNextPvrGroups(title, kind),'));
  const grid = read('GridSuggestionsService.cs');
  assert.match(grid, /BaseIdSuffix = new\(@"_\[A-Za-z\]\{0,5\}\\d\{5,\}\$"/);
});

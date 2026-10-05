const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');

test('WebGL forwards the actual runtime JSON event without losing Unicode', () => {
  const sent = [];
  const library = {};
  const context = {
    LibraryManager: { library },
    mergeInto: Object.assign,
    UTF8ToString: () => JSON.stringify({ type: 'ready', message: '초안 — 日本語' }),
    CustomEvent: class { constructor(type, init) { this.type = type; this.detail = init.detail; } },
    window: { dispatchEvent: e => sent.push(e) },
  };
  vm.runInNewContext(fs.readFileSync(path.join(__dirname, '../Assets/Plugins/WebGL/StudioBridge.jslib'), 'utf8'), context);
  library.LivayStudioEvent(1);
  assert.equal(sent[0].type, 'livay-runtime');
  assert.equal(sent[0].detail.type, 'ready');
  assert.equal(sent[0].detail.message, '초안 — 日本語');
  context.UTF8ToString = () => JSON.stringify({ type: 'error', message: 'bad draft' });
  library.LivayStudioEvent(1);
  assert.equal(sent[1].detail.type, 'error');
});

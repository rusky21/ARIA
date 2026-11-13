import { test } from 'node:test';
import assert from 'node:assert/strict';
import { buildCatalog, normalizeVendor, relativePath, verify } from './equipment-catalog.mjs';

const fixture = () => ({ name: 'Fixture vendor', version: '1.0', machine_model_list: [{ name: 'Fixture model', sub_path: 'machine/Fixture model.json' }],
  machine_list: [{ name: 'Fixture 0.4', sub_path: 'machine/variant.json' }], process_list: [], filament_list: [] });
test('real pinned snapshot reproduces offline with hashes and retained license', () => {
  const result = verify();
  assert.equal(result.models, 453); assert.equal(result.vendors, 71); assert.equal(result.sourceFiles, 73);
  assert.equal(result.catalogSha256, '277fe83d29e53a2855f238e6e834aaa8e1db1ca6f29f33b167d043aeba7d963c');
});
test('metadata cannot claim technology, installed nozzle, identity or print support', () => {
  const raw = fixture(); raw.start_gcode = 'DO_NOT_EXECUTE'; raw.technology = 'FFF'; raw.apiKey = 'DO_NOT_COPY';
  const result = buildCatalog([{ path: 'Fixture.json', bytes: Buffer.from(JSON.stringify(raw)) }]);
  assert.equal(result.models[0].technology, 'unknown'); assert.equal(result.models[0].qualification, 'metadata-only');
  assert.equal(result.models[0].modelPath, 'Fixture/machine/Fixture model.json');
  assert.ok(!JSON.stringify(result).includes('DO_NOT_')); assert.ok(!JSON.stringify(result).includes('canStartPrint'));
});
test('stable model ID survives source version and index order changes', () => {
  const one = fixture(); const two = { ...fixture(), version: '2.0' };
  const capture = value => buildCatalog([{ path: 'Fixture.json', bytes: Buffer.from(JSON.stringify(value)) }]).models[0];
  assert.equal(capture(one).id, capture(two).id); assert.notEqual(capture(one).sourceIndexSha256, capture(two).sourceIndexSha256);
});
test('same display name in different vendor bundles is not silently merged', () => {
  const bytes = Buffer.from(JSON.stringify(fixture()));
  const result = buildCatalog([{ path: 'A.json', bytes }, { path: 'B.json', bytes }]);
  assert.equal(result.models.length, 2); assert.notEqual(result.models[0].id, result.models[1].id);
});
test('catalog distinguishes model count from preset reference counts', () => {
  const raw = fixture(); raw.machine_list.push({ name: 'base preset', sub_path: 'machine/base.json' });
  const result = buildCatalog([{ path: 'Fixture.json', bytes: Buffer.from(JSON.stringify(raw)) }]);
  assert.equal(result.models.length, 1); assert.equal(result.vendors[0].references.machine, 2);
});
test('non-model indexes are recorded as omitted rather than counted as printers', () => {
  const result = buildCatalog([{ path: 'blacklist.json', bytes: Buffer.from('{"other":[]}') }]);
  assert.equal(result.models.length, 0); assert.equal(result.omitted[0].reason, 'no-machine-model-list');
});
test('relative metadata paths deny traversal URL percent escapes and Windows path syntax', () => {
  for (const path of ['../a', '/a', 'a/../b', 'a\\b', 'C:/a', '//host/a', 'https://evil/a', 'a/%2e%2e/b', 'a//b', 'a\n/b'])
    assert.throws(() => relativePath(path));
});
test('malformed and duplicate model metadata are rejected', () => {
  for (const change of [{ name: '' }, { name: 'x'.repeat(101) }, { name: 'v\nprivate' }, { version: null }, { machine_model_list: 'wrong' },
    { machine_model_list: [{ name: 'm', sub_path: '../private.json' }] }, { machine_model_list: [fixture().machine_model_list[0], fixture().machine_model_list[0]] }])
    assert.throws(() => normalizeVendor('Fixture.json', { ...fixture(), ...change }));
  assert.throws(() => normalizeVendor('../Fixture.json', fixture()));
});
test('source file quotas duplicate sources and invalid UTF8 are rejected', () => {
  assert.throws(() => buildCatalog([{ path: 'Big.json', bytes: Buffer.alloc(512 * 1024 + 1) }]));
  assert.throws(() => buildCatalog([{ path: 'Bad.json', bytes: Buffer.from([0xff]) }]));
  const file = { path: 'Fixture.json', bytes: Buffer.from(JSON.stringify(fixture())) };
  assert.throws(() => buildCatalog([file, file]));
  assert.throws(() => buildCatalog(Array.from({ length: 257 }, (_, index) => ({ ...file, path: index + '.json' }))));
});
test('excessive JSON nesting is rejected without following profile inheritance', () => {
  let value = {}; for (let index = 0; index < 20; index++) value = { nested: value };
  assert.throws(() => buildCatalog([{ path: 'Deep.json', bytes: Buffer.from(JSON.stringify(value)) }]));
});

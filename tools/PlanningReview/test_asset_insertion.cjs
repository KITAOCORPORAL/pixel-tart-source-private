// Focused deterministic test of the actual bulk-insert handler; no network or browser.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const script = fs.readFileSync(path.join(__dirname, 'wwwroot/workbench.js'), 'utf8');
const begin = script.indexOf('async function insertSelectedAssets(redraw){');
const end = script.indexOf('\nfunction drawAside(){', begin);
assert(begin >= 0 && end > begin, 'Could not find the production bulk-insert handler');
const handler = script.slice(begin, end);

function fixture(source = handler) {
  let release;
  const gate = new Promise(resolve => { release = resolve; });
  const calls = [], notes = [];
  let redraws = 0;
  const box = {
    editor: { insertAsset(items) { calls.push({ page: 'A', ids: Array.from(items, a => a.id) }); } },
    session: { id: 'member' },
    state: { project: 'project' },
    editing: { page: { id: 'page-a' } },
    selectedAssets: new Set(['image-1', 'image-2']),
    photoUrl: () => gate,
    asset: id => ({ id }),
    $: () => ({ hidden: false }),
    tell: note => notes.push(note),
  };
  vm.createContext(box);
  vm.runInContext(source, box);
  return { box, calls, notes, release, redraw: () => { redraws++; }, get redraws() { return redraws; } };
}

async function run() {
  {
    // Reproduce the previous inlined callback with the same suspended load.
    // The explicit legacy code documents the old behavior; the cases below
    // exercise the handler extracted from the currently checked-out source.
    const legacy = `async function insertSelectedAssets(redraw){
      if(!editor?.insertAsset)return tell('先打开文档页或画布页');
      const ids=[...selectedAssets];await Promise.all(ids.map(photoUrl));
      editor.insertAsset(ids.map(asset));selectedAssets.clear();redraw();
    }`;
    const f = fixture(legacy);
    const pending = f.box.insertSelectedAssets(f.redraw);
    f.box.editor = { insertAsset(items) { f.calls.push({ page: 'B', ids: Array.from(items, a => a.id) }); } };
    f.box.editing = { page: { id: 'page-b' } };
    f.release();
    await pending;
    assert.deepEqual(f.calls, [{ page: 'B', ids: ['image-1', 'image-2'] }], 'Legacy control must reproduce the misplaced insert');
    assert.equal(f.box.selectedAssets.size, 0);
  }
  {
    const f = fixture();
    const pending = f.box.insertSelectedAssets(f.redraw);
    f.box.editor = { insertAsset(items) { f.calls.push({ page: 'B', ids: Array.from(items, a => a.id) }); } };
    f.box.editing = { page: { id: 'page-b' } };
    f.release();
    await pending;
    assert.deepEqual(f.calls, [], 'A late load must never insert into either page');
    assert.deepEqual([...f.box.selectedAssets], ['image-1', 'image-2']);
    assert.match(f.notes[0], /页面已切换.*已选素材保留/);
    assert.equal(f.redraws, 0);
  }
  {
    const f = fixture();
    const pending = f.box.insertSelectedAssets(f.redraw);
    f.box.selectedAssets.add('image-3'); // selection changed while original images loaded
    f.release();
    await pending;
    assert.deepEqual(f.calls, [{ page: 'A', ids: ['image-1', 'image-2'] }]);
    assert.deepEqual([...f.box.selectedAssets], ['image-3']);
    assert.deepEqual(f.notes, []);
    assert.equal(f.redraws, 1);
  }
  {
    const f = fixture();
    const pending = f.box.insertSelectedAssets(f.redraw);
    f.box.session = { id: 'different-member' };
    f.release();
    await pending;
    assert.deepEqual(f.calls, []);
    assert.deepEqual([...f.box.selectedAssets], ['image-1', 'image-2']);
    assert.match(f.notes[0], /已选素材保留/);
  }
  {
    const f = fixture();
    f.box.photoUrl = () => Promise.reject(new Error('offline'));
    await assert.rejects(f.box.insertSelectedAssets(f.redraw), /offline/);
    assert.deepEqual(f.calls, []);
    assert.deepEqual([...f.box.selectedAssets], ['image-1', 'image-2']);
  }
  console.log('PASS legacy cross-page reproduction; fixed handler: original page, switched page, switched session, failed load');
}

run().catch(error => { console.error(error); process.exitCode = 1; });

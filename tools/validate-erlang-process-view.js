'use strict';

const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const file = path.resolve(__dirname, '../src/Integration/Erlang.Net.VSCode/processes.js');
const instance = {};
vm.runInNewContext(fs.readFileSync(file, 'utf8'), { module: instance, require: () => ({}) });
const group = instance.exports.group;
const worker = { pid: '<2>', parent: '<1>', name: 'Server', queue: 3, state: 'receive', warning: 'Queue grew' };
const rows = [{ pid: '<1>', state: 'paused' }, worker, { pid: '<3>', parent: '<2>', state: 'receive' }];
const tree = group(rows, '', 'All', true);
assert.equal(tree.get(null).length, 1);
assert.equal(tree.get('<1>')[0], worker);
assert.equal(tree.get('<2>')[0], rows[2]);
console.log('PASS nested supervisor tree');
for (const [term,filter] of [['server','All'], ['','Attention'], ['','Queued'], ['<2>','receive']]) {
    const matches = group(rows, term, filter, true).get(null);
    assert.equal(matches[0], worker);
}
assert.equal(group(rows, '', 'All', false).get(null).length, 3);
console.log('PASS search, queue, state, attention and flat mode');
const cycle = [{ pid:'a', parent:'b' }, { pid:'b', parent:'a' }, { pid:'c', parent:'missing' }];
assert.equal(group(cycle, '', 'All', true).get(null).length, 3);
const deep = Array.from({ length: 8192 }, (_, i) => ({ pid: String(i), parent: String(i-1) }));
const result = group(deep, '', 'All', true);
assert.equal([...result.values()].reduce((n, children) => n + children.length, 0), deep.length);
assert(result.get(null).length > 8000);
console.log('PASS cycles, missing parents and bounded depth under 8192 nodes');

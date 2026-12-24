'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { blocks, symbolAt } = require('../../src/Integration/Erlang.Net.VSCode/inline');
const root = path.resolve(__dirname, '../../examples/InlineErlang');
const source = fs.readFileSync(path.join(root, 'Program.cs'), 'utf8');
const dir = path.join(root, 'obj/Debug/net10.0/inline');
const maps = fs.readdirSync(dir).map(d => path.join(dir, d, 'Program.g.cs.map.json')).filter(f => fs.existsSync(f));
const offset = source.indexOf('@numbers');
const position = maps.map(f => JSON.parse(fs.readFileSync(f, 'utf8'))).find(m => symbolAt(m, source, offset));
assert.ok(position);
const binding = symbolAt(position, source, offset);
assert.equal(binding.offsets.length, 4);
assert.equal(binding.offsets[0], source.indexOf('numbers'));
assert.equal(symbolAt(position, source + ' ', offset), undefined);
assert.equal(blocks(source).length, 5);
assert.equal(blocks('// erl {x}\n "erl {x}" /* erl {x} */').length, 0);
assert.equal(blocks('erl { receive {x, Y} -> "}" % }\n end }')[0].tokens.filter(t => t.kind === 0).length, 2);
console.log('PASS editor regions, capture references and stale map rejection');

// Model a workspace where search ignores the entire obj directory.
async function verifyExcludedMaps() {
    const { bindingMaps } = require('../../src/Integration/Erlang.Net.VSCode/inline');
    const uri = fsPath => ({ fsPath, path: fsPath });
    const vscode = {
        Uri: { joinPath: (base, ...parts) => uri(path.resolve(base.fsPath, ...parts)) },
        FileType: { Directory: 2 },
        workspace: {
            fs: { readDirectory: async folder => fs.readdirSync(folder.fsPath, { withFileTypes: true })
                .map(entry => [entry.name, entry.isDirectory() ? 2 : 1]) },
            findFiles: async () => []
        },
        RelativePattern: class {}
    };
    const sourceUri = uri(path.join(root, 'Program.cs'));
    for await (const file of bindingMaps(vscode, uri(path.dirname(root)), sourceUri)) {
        if (maps.includes(file.fsPath)) {
            console.log('PASS map discovery with obj excluded from workspace search');
            return;
        }
    }
    assert.fail('Missing map');
}

verifyExcludedMaps().catch(error => { console.error(error); process.exitCode = 1; });

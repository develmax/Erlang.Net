'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { blocks, symbolAt, hasBlock } = require('../../src/Integration/Erlang.Net.VSCode/inline');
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
assert.ok(hasBlock(source));
assert.ok(hasBlock('return erl(context) { ok };'));
for (const sample of ['class erl { }', 'var obj = new erl { };', '// erl { ok }', '/* erl { ok } */',
    'var s = "erl { ok }";', '[Erlang("lists:sum(X)")]']) assert.equal(hasBlock(sample), false, sample);
assert.equal(blocks('// erl {x}\n "erl {x}" /* erl {x} */').length, 0);
assert.equal(blocks('erl { receive {x, Y} -> "}" % }\n end }')[0].tokens.filter(t => t.kind === 0).length, 3);
const injection = require('../../src/Integration/Erlang.Net.VSCode/inline.tmLanguage.json');
for (const scope of ['source.cs', 'source.erlang-mixed']) {
    assert.ok(injection.injectionSelector.split(', ').includes('L:' + scope + ' -comment -string'));
}
const grammar = injection.patterns[0];
for (const line of ['var result = erl { X };', 'return erl(context) { ok };']) {
    const token = blocks(line)[0].tokens[0];
    assert.deepEqual(token, { value: 'erl', kind: 0, start: line.indexOf('erl') });
    assert.equal(new RegExp(grammar.begin).exec(line)[1], 'erl');
    assert.equal(grammar.beginCaptures[1].name, 'keyword.control.erl.erlang');
}
assert.equal(blocks('var erl = "erl(context) { ok }";').length, 0);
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
const calculator = fs.readFileSync(path.join(root, 'Calculator.cs'), 'utf8');
const [attribute] = blocks(calculator);
assert.equal(calculator.slice(attribute.start, attribute.end), 'lists:sum([X * X || X <- Numbers, X rem 2 =:= 0])');
for (const [value, kind] of [['sum', 6], ['Numbers', 2], ['rem', 0], ['2', 5], ['=:=', 7]]) {
    assert.ok(attribute.tokens.some(token => token.value === value && token.kind === kind));
}
assert.equal(blocks('var unrelated = "lists:sum(X)"; // [Erlang("X")]').length, 0);
for (const source of ['[Erlang(@"case X of 1 -> ok end")]', '[Erlang("""case X of 1 -> ok end""")]']) {
    assert.equal(blocks(source)[0].tokens[0].value, 'case');
}
console.log('PASS regular, verbatim and raw Erlang attributes');

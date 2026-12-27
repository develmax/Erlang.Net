'use strict';

const fs = require('node:fs');
const assert = require('node:assert/strict');
const { projection } = require('../../src/Integration/Erlang.Net.VSCode/inline');
const source = fs.readFileSync('examples/InlineErlang/Program.cs', 'utf8');
const record = fs.readFileSync('examples/InlineErlang/Order.cs', 'utf8');
const checks = [
    ['Console.', 'WriteLine'], ['numbers.', 'Count'], ['@num', 'numbers'],
    ['lists:', 'sum'], ['O.', 'IsPaid'], ['@orders', 'orders'], ['@twice', 'status'],
    ['Console.WriteLine', 'WriteLine', 'Console.WriteLine'], ['@numbers', 'numbers', 'List<int> numbers'],
    ['lists:sum', 'sum', 'lists:sum('], ['O.IsPaid', 'IsPaid', 'bool Order.IsPaid']
];
assert.equal(projection('erl { "abc" }', 8), undefined);
const requests = checks.map(([prefix], index) => {
    const text = prefix === 'numbers.' ? source + '\nnumbers.' : source;
    const offset = text.indexOf(prefix) + prefix.length;
    const params = projection(text, offset);
    assert.equal(params.text.length, text.length);
    params.hover = !!checks[index][2];
    params.siblings = [record];
    return { jsonrpc: '2.0', method: 'erlang/mixedCompletion', id: index + 1, params };
});
if (process.argv[2] === 'write') {
    const data = requests.map(request => {
        const json = JSON.stringify(request);
        return 'Content-Length: ' + Buffer.byteLength(json) + '\r\n\r\n' + json;
    }).join('');
    fs.writeFileSync(process.argv[3], data);
} else {
    let bytes = fs.readFileSync(process.argv[3]);
    for (const [index, [prefix, expected]] of checks.entries()) {
        const split = bytes.indexOf('\r\n\r\n');
        assert.ok(split > 0, 'Missing response for ' + prefix);
        const size = Number(bytes.toString('ascii', 0, split).split(':')[1]);
        const message = JSON.parse(bytes.toString('utf8', split + 4, split + 4 + size));
        bytes = bytes.subarray(split + 4 + size);
        assert.equal(message.id, index + 1);
        assert.ok(!message.error, JSON.stringify(message.error));
        const item = message.result.find(h => h.Name === expected);
        assert.ok(item, prefix + ' missing ' + expected);
        if (prefix === '@num') assert.ok(!message.result.some(h => ['squares','orders','total'].includes(h.Name)));
        if (checks[index][2]) assert.ok(item.Detail.includes(checks[index][2]), item.Detail);
        console.log('PASS', prefix, item.Detail.split('\n')[0]);
    }
}

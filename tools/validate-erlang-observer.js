'use strict';

const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const file = path.resolve(__dirname, '../src/Integration/Erlang.Net.VSCode/observer.js');
const instance = {};
const commands = {};
let view, timer, visibility, calls = 0;
const data = { charts: [{ title: 'Processes', values: [1, 2], label: '2' }], alerts: [], mailbox: 'Empty',
    summary: 'ETS', tables: ['<img onerror=bad> & <script>'] };
const session = { type: 'erlang-net', customRequest: async () => { calls++; return data; } };
const vscode = {
    window: { registerWebviewViewProvider(_, provider) { view = provider; } },
    debug: { activeDebugSession: session, onDidChangeActiveDebugSession() {}, onDidTerminateDebugSession() {} },
    commands: { registerCommand(name, fn) { commands[name] = fn; } }
};
vm.runInNewContext(fs.readFileSync(file, 'utf8'), {
    module: instance, require: () => vscode, setTimeout(fn, ms) { timer = { fn, ms }; return 1; }, clearTimeout() { timer = null; }
});
instance.exports({ subscriptions: [] });
const panel = { visible: true, webview: {}, onDidChangeVisibility(fn) { visibility = fn; }, onDidDispose() {} };
(async () => {
    view.resolveWebviewView(panel);
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(calls, 1);
    assert(!timer);
    assert.equal(panel.webview.options.enableScripts, false);
    assert(panel.webview.html.includes('&lt;script&gt;') && !panel.webview.html.includes('<img '));
    assert(panel.webview.html.includes('<polyline'));
    console.log('PASS script-free chart, escaped ETS text and manual sampling by default');
    commands['erlangNet.observer.toggle']();
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(timer.ms, 2000);
    await timer.fn();
    assert.equal(calls, 3);
    panel.visible = false;
    visibility();
    assert(!timer);
    assert.equal(calls, 3);
    console.log('PASS live sampling at two seconds and no polling while hidden');
})().catch(e => { console.error(e); process.exitCode = 1; });

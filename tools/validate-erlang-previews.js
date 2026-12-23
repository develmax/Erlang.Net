'use strict';

// Deterministic adapter scheduling without opening an IDE or running application code.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');
const source = path.resolve(__dirname, '../src/Integration/Erlang.Net.VSCode/values.js');
const settings = { inlineValues: true, dataTips: true, highlightChanges: true, maxValues: 1 };
const noOp = () => {};
let tracker, scheduled, current, count = 0;
const visible = new Map();
const editor = {
    document: { fileName: 'demo.erl', isDirty: false, lineCount: 10, lineAt: () => ({ range: {} }) },
    setDecorations(key, decorations) {
        visible.set(key, decorations.map(d => d.renderOptions.after.contentText).join());
    }
};
const session = {
    id: 1,
    async customRequest(method) {
        count++;
        switch (method) {
            case 'stackTrace': return { totalFrames: 2, stackFrames: [{ id: 2, name: 'demo:loop/2', line: 5, source: { path: 'demo.erl' } }] };
            case 'scopes': return { scopes: [{ presentationHint: 'locals', variablesReference: 4 }] };
            case 'variables': return { variables: [{ name: 'N', value: current }, { name: 'Hidden', value: 'hidden' }] };
            default: throw Error('Unexpected evaluation: ' + method);
        }
    }
};
const vscode = {
    ThemeColor: class { constructor(key) { this.key = key; } },
    window: { visibleTextEditors: [editor], createTextEditorDecorationType: style => style.after.color.key,
        onDidChangeVisibleTextEditors: noOp },
    debug: { activeDebugSession: session, onDidChangeActiveDebugSession: noOp,
        registerDebugAdapterTrackerFactory(type, factory) { tracker = factory.createDebugAdapterTracker(session); } },
    workspace: { getConfiguration: () => ({ get: name => settings[name] }), onDidChangeConfiguration: noOp,
        onDidChangeTextDocument: noOp },
    languages: { match: () => 1, registerHoverProvider: noOp },
    commands: { registerCommand: noOp }
};
const moduleUnderTest = {};
vm.runInNewContext(fs.readFileSync(source, 'utf8'), {
    module: moduleUnderTest, process: { platform: process.platform }, require: () => vscode,
    setTimeout(fn) { scheduled = fn; return 1; }, clearTimeout() { scheduled = undefined; }
});
moduleUnderTest.exports({ subscriptions: [] }, {});
const stop = (threadId = 1) => tracker.onDidSendMessage({ event: 'stopped', body: { threadId } });
const run = () => tracker.onWillReceiveMessage({ command: 'continue' });
const empty = () => [...visible.values()].every(v => !v);
async function show(text, color, thread) {
    current = text;
    stop(thread);
    await scheduled();
    assert.equal(visible.get('erlangNet.' + color), 'N = ' + text);
    assert(![...visible.values()].join().includes('hidden'));
    run();
    assert(empty());
}
(async () => {
    await show('10', 'newValue');
    await show('10', 'currentValue');
    await show('9', 'changedValue');
    await show('7', 'newValue', 2);
    console.log('PASS new, unchanged and changed colors, process isolation and preview cap');
    settings.highlightChanges = false;
    await show('1', 'currentValue');
    stop();
    const inFlight = scheduled();
    run();
    await inFlight;
    assert(empty());
    console.log('PASS disabled comparison and stale response suppressed after resume');
    const before = count;
    for (let i = 0; i < 10000; i++) { stop(); run(); }
    assert.equal(scheduled, undefined);
    settings.inlineValues = false;
    stop();
    assert.equal(scheduled, undefined);
    assert.equal(count, before);
    settings.dataTips = false;
    stop();
    assert.equal(scheduled, undefined);
    assert.equal(count, before);
    console.log('PASS no adapter requests during 10000 immediately resumed stops or while disabled');
})().catch(error => { console.error(error); process.exitCode = 1; });

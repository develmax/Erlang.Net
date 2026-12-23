'use strict';

const vscode = require('vscode');
const normalized = file => process.platform === 'win32' ? file?.replaceAll('/', '\\').toLowerCase() : file;
const settings = () => vscode.workspace.getConfiguration('erlangNet.debug');
const short = s => s.length > 60 ? s.slice(0, 59) + '…' : s;

// Nothing is evaluated. Read one page of existing bindings only after a stable stop.
module.exports = function values(context, selector) {
    const add = (...items) => context.subscriptions.push(...items);
    const states = new Map();
    const colors = ['currentValue', 'newValue', 'changedValue'].map(key =>
        vscode.window.createTextEditorDecorationType({
            after: { color: new vscode.ThemeColor('erlangNet.' + key), margin: '0 0 0 1.5em' }
        }));
    add(...colors);
    const active = () => states.get(vscode.debug.activeDebugSession?.id);
    function render() {
        const data = active()?.current;
        for (const editor of vscode.window.visibleTextEditors) {
            if (!vscode.languages.match(selector, editor.document)) continue;
            const buckets = [[], [], []];
            if (data && settings().get('inlineValues') && normalized(data.path) === normalized(editor.document.fileName) &&
                !editor.document.isDirty && data.line >= 0 && data.line < editor.document.lineCount) {
                const range = editor.document.lineAt(data.line).range;
                for (const v of data.items.slice(0, settings().get('maxValues', 5))) {
                    const color = settings().get('highlightChanges') ? v.color : 0;
                    const label = v.name.slice(0, 40) + ' = ' + short(v.value);
                    if (buckets[color].length) buckets[color][0].renderOptions.after.contentText += '    ' + label;
                    else buckets[color].push({ range, renderOptions: { after: { contentText: label } } });
                }
            }
            try { colors.forEach((style, i) => editor.setDecorations(style, buckets[i])); }
            catch { /* An editor can be closed during a frame change. */ }
        }
    }
    function clear(state) {
        clearTimeout(state.timer);
        state.generation++;
        state.current = undefined;
        render();
    }
    function schedule(state, frameId) {
        clear(state);
        if (!state.thread || !settings().get('inlineValues')) return;
        state.timer = setTimeout(() => refresh(state), 70);
    }
    async function refresh(state) {
        const frameId = state.focus;
        const generation = state.generation;
        const valid = () => generation === state.generation;
        const send = (op, args) => state.session.customRequest(op, args);
        try {
            const stack = await send('stackTrace', { threadId: state.thread, levels: frameId ? 64 : 1 });
            if (!valid()) return;
            const index = frameId ? stack.stackFrames.findIndex(f => f.id === frameId) : 0;
            const frame = stack.stackFrames[index];
            if (!frame?.source?.path) return;
            const scopes = await send('scopes', { frameId: frame.id });
            if (!valid()) return;
            const ref = scopes.scopes.find(s => s.presentationHint === 'locals')?.variablesReference;
            if (!ref) return;
            const data = await send('variables', { variablesReference: ref, count: 64 });
            if (!valid()) return;
            const key = JSON.stringify([state.thread, stack.totalFrames - index, frame.name, frame.source.path]);
            const items = data.variables.map(v => {
                const old = state.previous?.key === key ? state.previous.items.find(p => p.name === v.name)?.value : undefined;
                return { ...v, old, color: old === undefined ? 1 : old === v.value ? 0 : 2 };
            });
            state.current = { key, items, path: frame.source.path, line: frame.line - 1 };
            render();
        } catch { /* A step can invalidate any pending frame request. */ }
    }
    add(vscode.debug.registerDebugAdapterTrackerFactory('erlang-net', {
        createDebugAdapterTracker(session) {
            const state = { session, generation: 0, stopped: new Set() };
            states.set(session.id, state);
            return {
                onDidSendMessage(m) {
                    if (m.event === 'stopped') {
                        state.thread = m.body.threadId;
                        state.stopped.add(state.thread);
                        state.focus = undefined;
                        schedule(state);
                    }
                },
                onWillReceiveMessage(m) {
                    if (['continue', 'stepIn', 'stepOut', 'next', 'terminate', 'disconnect'].includes(m.command)) {
                        const id = m.arguments?.threadId;
                        if (m.arguments?.singleThread || ['stepIn', 'stepOut', 'next'].includes(m.command)) {
                            state.stopped.delete(id);
                            if (id !== state.thread) return;
                        } else state.stopped.clear();
                        state.previous = state.current;
                        state.thread = undefined;
                        clear(state);
                    }
                },
                onExit() { states.delete(session.id); clear(state); }
            };
        }
    }), vscode.debug.onDidChangeActiveDebugSession(render), vscode.window.onDidChangeVisibleTextEditors(render),
    vscode.workspace.onDidChangeConfiguration(e => {
        if (e.affectsConfiguration('erlangNet.debug')) for (const s of states.values()) schedule(s, s.focus);
    }), vscode.workspace.onDidChangeTextDocument(e => {
        for (const s of states.values()) if (e.contentChanges.length && normalized(s.current?.path) === normalized(e.document.fileName)) clear(s);
    }));
    if (vscode.debug.onDidChangeActiveStackItem) add(vscode.debug.onDidChangeActiveStackItem(item => {
        const s = active();
        if (s && item?.session === s.session && s.stopped.has(item.threadId)) {
            s.thread = item.threadId;
            s.focus = item.frameId;
            schedule(s, s.focus);
        }
    }));
    add(vscode.languages.registerHoverProvider(selector, {
        async provideHover(doc, pos, token) {
            const s = active();
            if (!s?.thread || doc.isDirty || !settings().get('dataTips')) return;
            const range = doc.getWordRangeAtPosition(pos, /[A-Z_][\w@]*/);
            if (!range) return;
            if (!s.current) await refresh(s);
            if (token.isCancellationRequested) return;
            const data = s.current;
            if (!settings().get('dataTips') || normalized(data?.path) !== normalized(doc.fileName) || doc.isDirty) return;
            const v = data.items.find(x => x.name === doc.getText(range));
            if (!v) return;
            const tip = new vscode.MarkdownString();
            tip.appendCodeblock(v.name + ' = ' + v.value, 'erlang');
            if (v.color === 2 && settings().get('highlightChanges')) tip.appendText('Previous preview: ' + v.old);
            return new vscode.Hover(tip, range);
        }
    }), vscode.commands.registerCommand('erlangNet.inspect', async () => {
        const s = active();
        if (!s?.thread || !settings().get('dataTips')) return;
        if (!s.current) await refresh(s);
        if (!s.current) return;
        const generation = s.generation;
        const stack = [{ items: s.current.items, name: 'Erlang', ref: 0, offset: 0 }];
        while (generation === s.generation) {
            const page = stack.at(-1);
            const rows = page.items.map(item => ({ label: item.name, description: item.value, detail: item.type, item }));
            if (stack.length > 1) rows.unshift({ label: '← Back', back: true });
            if (page.offset + page.items.length < page.count) rows.push({ label: 'Next page →', next: true });
            const selected = await vscode.window.showQuickPick(rows, { title: page.name });
            if (!selected || generation !== s.generation) return;
            if (selected.back) { stack.pop(); continue; }
            const ref = selected.next ? page.ref : selected.item.variablesReference;
            if (!ref || stack.length >= 64) continue;
            const offset = selected.next ? page.offset + page.items.length : 0;
            try {
                const { variables } = await s.session.customRequest('variables', { variablesReference: ref, start: offset, count: 128 });
                if (generation !== s.generation || !variables.length) return;
                stack.push({ items: variables, ref, offset, count: selected.next ? page.count : selected.item.indexedVariables,
                    name: selected.next ? page.name : selected.item.name });
            } catch { return; }
        }
    }));
};

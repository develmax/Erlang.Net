'use strict';

const vscode = require('vscode');

function group(rows, term, filter, tree) {
    const byPid = new Map(rows.map(r => [r.pid, r]));
    const groups = new Map();
    for (const row of rows) {
        if (!Object.values(row).join(' ').toLowerCase().includes(term)) continue;
        if (filter === 'Queued' ? !row.queue : filter === 'Attention' ? !row.warning :
            filter !== 'All' && row.state !== filter) continue;
        let parent = null;
        if (tree && !term && filter === 'All' && byPid.has(row.parent)) {
            let at = row.parent;
            for (let depth = 0; depth < 64 && at !== row.pid; depth++) {
                at = byPid.get(at)?.parent;
                if (!byPid.has(at)) { parent = row.parent; break; }
            }
        }
        if (!groups.has(parent)) groups.set(parent, []);
        groups.get(parent).push(row);
    }
    return groups;
}

module.exports = function processes(context) {
    const event = new vscode.EventEmitter();
    let sampled = "", rows = [], groups = new Map(), term = '', filter = 'All', tree = true, generation = 0, session;
    const active = () => vscode.debug.activeDebugSession;
    const item = (text, expand = false) => new vscode.TreeItem(text, expand ?
        vscode.TreeItemCollapsibleState.Collapsed : vscode.TreeItemCollapsibleState.None);
    const provider = {
        getTreeItem: node => node,
        async getChildren(node) {
            if (node && node.generation !== generation) return [];
            if (node?.mailbox) {
                const current = generation;
                try {
                    const result = await session.customRequest('erlang/overview', { pid: node.mailbox });
                    if (generation !== current) return [];
                    return result.messages.length ? result.messages.map((s,i) => item((i+1) + '  ' + s)) : [item('Empty')];
                } catch { return [item('Process unavailable')]; }
            }
            const parent = node?.page ? node.parentPid : node?.pid ?? null;
            const children = groups.get(parent) || [];
            const start = node?.page || 0;
            const list = children.slice(start, start + 128).map(row => {
                const entry = item(row.name || row.pid, true);
                entry.pid = row.pid;
                entry.generation = generation;
                entry.description = [row.name && row.pid, row.state, 'queue ' + row.queue, row.warning || row.location].filter(Boolean).join(' · ');
                entry.iconPath = new vscode.ThemeIcon(row.warning ? 'warning' : row.state === 'paused' ? 'debug-pause' :
                    groups.has(row.pid) ? 'type-hierarchy' : 'circle-outline');
                entry.tooltip = [row.pid, row.parent && 'Parent ' + row.parent, row.location, row.warning].filter(Boolean).join('\n');
                return entry;
            });
            if (start + 128 < children.length) list.push(Object.assign(item('More processes…', true),
                { page: start + 128, parentPid: parent, generation }));
            if (node?.pid) list.unshift(Object.assign(item('Mailbox · first 32 messages', true), { mailbox: node.pid, generation }));
            return list;
        },
        onDidChangeTreeData: event.event
    };
    const view = vscode.window.createTreeView('erlangNet.processes', { treeDataProvider: provider });
    function render(message) {
        groups = group(rows, term, filter, tree);
        view.description = [tree && !term && filter === 'All' ? 'Tree' : 'List', filter, term, rows.length].filter(x => x !== '').join(' · ');
        view.message = message || (!groups.size ? 'No matching processes' : undefined);
        if (sampled && rows.length) view.description += ' · ' + sampled;
        event.fire();
    }
    let pendingStop;
    async function refresh() {
        clearTimeout(pendingStop);
        const current = ++generation;
        session = active();
        rows = [];
        if (session?.type !== 'erlang-net') { render('Start an Erlang.Net debug session'); return 0; }
        try {
            const result = await session.customRequest('erlang/overview', {});
            if (current !== generation) return 0;
            sampled = new Date().toLocaleTimeString();
            rows = result.rows || [];
            render(result.busy ? 'Runtime busy · refresh to retry' : result.total > rows.length ? 'First 8192 processes' : undefined);
            return rows.length;
        } catch { if (current === generation) render('Snapshot unavailable · refresh to retry'); return 0; }
    }
    const command = (name, fn) => vscode.commands.registerCommand('erlangNet.processes.' + name, fn);
    context.subscriptions.push(view, event, command('refresh', refresh),
        command('search', async () => {
            const text = await vscode.window.showInputBox({ prompt: 'PID, name, function or state. Clear to reset.', value: term });
            if (text !== undefined) { term = text.trim().toLowerCase(); render(); }
        }),
        command('filter', async () => {
            const selected = await vscode.window.showQuickPick(['All','Queued','Attention','paused','receive','active','suspended','yielding','starting']);
            if (selected) { filter = selected; render(); }
        }),
        command('tree', () => { tree = !tree; render(); }),
        view.onDidChangeVisibility(e => { if (e.visible) refresh(); }),
        vscode.debug.onDidChangeActiveDebugSession(() => { if (view.visible) refresh(); }),
        vscode.debug.onDidTerminateDebugSession(s => {
            if (session === s) { generation++; rows = []; session = undefined; render('Session ended'); }
        }),
        vscode.debug.registerDebugAdapterTrackerFactory('erlang-net', {
            createDebugAdapterTracker(s) {

                return {
                    onWillReceiveMessage(m) {
                        if (s === active() && ['continue','next','stepIn','stepOut','terminate','disconnect'].includes(m.command))
                            clearTimeout(pendingStop);
                    },
                    onDidSendMessage(m) {
                        if (m.event !== 'stopped' || s !== active() || !view.visible) return;
                        clearTimeout(pendingStop);
                        pendingStop = setTimeout(() => { if (s === active() && view.visible) refresh(); }, 150);
                    },
                    onExit() { if (s === session) clearTimeout(pendingStop); }
                };
            }
        }));
    if (view.visible) refresh();
};
module.exports.group = group;

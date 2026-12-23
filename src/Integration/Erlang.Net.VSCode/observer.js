'use strict';

const vscode = require('vscode');
const escapeHtml = text => String(text).replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('>', '&gt;');

function render(data, status) {
    const cards = (data?.charts || []).map(({ title, label, values }) => {
        const max = title === 'Busy schedulers' ? 100 : Math.max(1, ...values);
        const points = values.map((n, i) => (300 - (values.length - 1 - i) * 5) + ',' + (34 - 31 * n / max)).join(' ');
        return '<section><strong>' + escapeHtml(label) + '</strong>' + escapeHtml(title) +
            '<svg viewBox="0 0 302 36" preserveAspectRatio="none" aria-hidden="true"><polyline points="' +
            points + '" fill="none" stroke="currentColor" stroke-width="2" vector-effect="non-scaling-stroke"/>' +
            '<circle cx="300" cy="' + (34 - 31 * values.at(-1) / max) + '" r="2"/></svg></section>';
    });
    const lines = (items, tag) => items.map(s => '<' + tag + '>' + escapeHtml(s) + '</' + tag + '>').join('');
    return '<!doctype html><meta http-equiv="Content-Security-Policy" content="default-src &apos;none&apos;; style-src &apos;unsafe-inline&apos;"><style>' +
        'body{padding:8px 12px;color:var(--vscode-foreground);background:var(--vscode-sideBar-background);overflow-wrap:anywhere}' +
        'header,p{color:var(--vscode-descriptionForeground)} main{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(215px,100%),1fr));gap:10px}' +
        'section{min-width:0;padding:5px 0;border-bottom:1px solid var(--vscode-widget-border)} strong{float:right}' +
        'svg{display:block;width:100%;height:34px;color:var(--vscode-charts-blue);fill:currentColor} section:nth-child(even) svg{color:var(--vscode-charts-green)}' +
        'aside{color:var(--vscode-editorWarning-foreground);margin:8px 0}div{margin:5px 0}</style><header>' + escapeHtml(status) +
        '</header>' + (data ? lines(data.alerts, 'aside') + '<main>' + cards.join('') + '</main><p>' + escapeHtml(data.mailbox) +
        '</p><b>' + escapeHtml(data.summary) + '</b>' + lines(data.tables, 'div') : '');
}

module.exports = function observer(context) {
    let panel, timer, busy = false, live = false, generation = 0;
    const active = () => vscode.debug.activeDebugSession;
    const visible = () => panel?.visible;
    const draw = (data, status) => { if (visible()) panel.webview.html = render(data, status); };
    async function sample() {
        clearTimeout(timer);
        if (busy) return 0;
        const session = active();
        if (session?.type !== 'erlang-net') { draw(null, 'Start an Erlang.Net debug session'); return 0; }
        busy = true;
        const request = generation;
        try {
            const data = await session.customRequest('erlang/observer', {});
            if (request !== generation || session !== active()) return 0;
            if (data.busy) { draw(null, 'Runtime busy · refresh to retry'); return 0; }
            draw(data, (live ? 'Live · 2 s' : 'Snapshot') + ' · ' + new Date().toLocaleTimeString() + ' · ' + data.charts[0].values.length + '/60');
            return data.charts.length;
        } catch {
            if (request === generation) draw(null, 'Observer unavailable · rebuild with the matching SDK');
            return 0;
        } finally {
            busy = false;
            if (request === generation && visible() && live && session === active()) timer = setTimeout(sample, 2000);
            else if (generation !== request && visible()) timer = setTimeout(sample, 100);
        }
    }
    function change() {
        generation++;
        clearTimeout(timer);
        if (visible()) sample();
    }
    context.subscriptions.push(vscode.window.registerWebviewViewProvider('erlangNet.observer', {
        resolveWebviewView(view) {
            panel = view;
            view.webview.options = { enableScripts: false, localResourceRoots: [] };
            view.onDidChangeVisibility(change);
            view.onDidDispose(() => { if (view === panel) { panel = undefined; change(); } });
            change();
        }
    }), vscode.commands.registerCommand('erlangNet.observer.refresh', sample),
    vscode.commands.registerCommand('erlangNet.observer.toggle', () => { live = !live; change(); }),
    vscode.debug.onDidChangeActiveDebugSession(() => { live = false; change(); }),
    vscode.debug.onDidTerminateDebugSession(s => {
        if (s === active() || !active()) { live = false; generation++; clearTimeout(timer); draw(null, 'Session ended'); }
    }), { dispose() { panel = undefined; change(); } });
};
module.exports.render = render;

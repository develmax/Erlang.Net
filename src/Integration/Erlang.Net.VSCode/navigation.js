'use strict';

const vscode = require('vscode');
const { spawn } = require('node:child_process');

module.exports = function connect(context, output, selector) {
    const diagnostics = vscode.languages.createDiagnosticCollection('Erlang.Net');
    const server = spawn('dotnet', [context.asAbsolutePath('server/Erlang.LanguageServer.dll')],
        { cwd: context.extensionPath, windowsHide: true });
    const pending = new Map();
    let sequence = 0, buffer = Buffer.alloc(0), stopped = false;
    function stop(error) {
        if (stopped) return;
        stopped = true;
        if (error) output.appendLine(String(error));
        for (const item of pending.values()) item.reject(error || new Error('Server stopped'));
        pending.clear();
        server.kill();
    }
    context.subscriptions.push(diagnostics, { dispose: () => stop() });
    server.on('error', stop);
    server.stdin.on('error', stop);
    server.on('exit', code => stop(new Error('Language server exited with code ' + code)));
    server.stderr.on('data', chunk => output.append(chunk.toString()));
    function send(method, params, id) {
        if (stopped) return;
        const bytes = Buffer.from(JSON.stringify({ jsonrpc: '2.0', method, params, id }));
        server.stdin.write('Content-Length: ' + bytes.length + '\r\n\r\n');
        server.stdin.write(bytes);
    }
    function request(method, params) {
        return new Promise((resolve, reject) => {
            if (stopped) return reject(new Error('Language server unavailable'));
            pending.set(++sequence, { resolve, reject });
            send(method, params, sequence);
        });
    }
    const range = r => new vscode.Range(r.start.line, r.start.character, r.end.line, r.end.character);
    function receive(message) {
        if (message.method === 'textDocument/publishDiagnostics') {
            const p = message.params;
            diagnostics.set(vscode.Uri.parse(p.uri), p.diagnostics.map(d => {
                const item = new vscode.Diagnostic(range(d.range), d.message, vscode.DiagnosticSeverity.Error);
                item.source = d.source;
                item.code = d.code;
                return item;
            }));
        }
        const item = pending.get(message.id);
        if (!item) return;
        pending.delete(message.id);
        if (message.error) item.reject(new Error(message.error.message));
        else item.resolve(message.result);
    }
    server.stdout.on('data', chunk => {
        buffer = Buffer.concat([buffer, chunk]);
        for (;;) {
            const split = buffer.indexOf('\r\n\r\n');
            if (split < 0) return;
            const size = Number(buffer.toString('ascii', 0, split).split(':')[1]);
            const end = split + 4 + size;
            if (buffer.length < end) return;
            receive(JSON.parse(buffer.toString('utf8', split + 4, end)));
            buffer = buffer.subarray(end);
        }
    });
    const file = doc => ({ uri: doc.uri.toString(), version: doc.version });
    function open(doc) {
        if (vscode.languages.match(selector, doc))
            send('textDocument/didOpen', { textDocument: { ...file(doc), languageId: 'erlang', text: doc.getText() } });
    }
    const ready = request('initialize', {
        processId: process.pid, capabilities: {},
        workspaceFolders: vscode.workspace.workspaceFolders?.map(f => ({ name: f.name, uri: f.uri.toString() }))
    }).then(() => {
        send('initialized', {});
        vscode.workspace.textDocuments.forEach(open);
        context.subscriptions.push(vscode.workspace.onDidOpenTextDocument(open),
            vscode.workspace.onDidChangeTextDocument(({ document: doc, contentChanges }) => {
                if (contentChanges.length && vscode.languages.match(selector, doc))
                    send('textDocument/didChange', { textDocument: file(doc), contentChanges: [{ text: doc.getText() }] });
            }),
            vscode.workspace.onDidCloseTextDocument(doc => {
                if (vscode.languages.match(selector, doc)) send('textDocument/didClose', { textDocument: file(doc) });
            }));
    });
    const query = async (method, doc, position, context) => {
        await ready;
        return request('textDocument/' + method, { textDocument: file(doc), position: position && { line: position.line, character: position.character }, context });
    };
    const locations = items => (items || []).map(i => new vscode.Location(vscode.Uri.parse(i.uri), range(i.range)));
    const provider = {
        provideDefinition: (d, p) => query('definition', d, p).then(locations),
        provideReferences: (d, p, c) => query('references', d, p, c).then(locations),
        async provideDocumentSymbols(d) {
            return (await query('documentSymbol', d)).map(i => new vscode.DocumentSymbol(
                i.name, i.detail, vscode.SymbolKind.Function, range(i.range), range(i.selectionRange)));
        },
        async provideHover(d, p) {
            const item = await query('hover', d, p);
            if (!item) return;
            const text = new vscode.MarkdownString().appendText(item.contents.value);
            return new vscode.Hover(text, range(item.range));
        },
        async provideCompletionItems(d, p) {
            return (await query('completion', d, p)).map(i => {
                const item = new vscode.CompletionItem(i.label, vscode.CompletionItemKind.Function);
                item.insertText = i.insertText;
                item.detail = i.detail;
                return item;
            });
        },
        provideEvaluatableExpression(document, position) {
            const selected = document.getWordRangeAtPosition(position, /[A-Z_][\w@]*/);
            return selected && new vscode.EvaluatableExpression(selected);
        }
    };
    const api = vscode.languages;
    context.subscriptions.push(api.registerDocumentSymbolProvider(selector, provider),
        api.registerDefinitionProvider(selector, provider), api.registerReferenceProvider(selector, provider),
        api.registerHoverProvider(selector, provider), api.registerCompletionItemProvider(selector, provider, ':'),
        api.registerEvaluatableExpressionProvider(selector, provider));
    return ready;
};

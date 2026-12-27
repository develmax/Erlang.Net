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
                const item = new vscode.Diagnostic(range(d.range), d.message, d.severity === 2 ? vscode.DiagnosticSeverity.Warning : vscode.DiagnosticSeverity.Error);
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
    const semantic = new vscode.EventEmitter();
    const highlighted = new WeakMap();
    const colors = require('./schemes')(context, () => vscode.window.visibleTextEditors.forEach(paint));
    function paint(editor) {
        const doc = editor.document;
        const tokens = highlighted.get(doc);
        if (!tokens) return;
        const config = vscode.workspace.getConfiguration('erlangNet.highlighting', doc.uri);
        const buckets = [[], [], []];
        if (tokens.version === doc.version && config.get('enabled', true) && config.get('palette', true)) {
            let remaining = 5000;
            for (const area of editor.visibleRanges) {
                for (let line = area.start.line; line <= area.end.line && remaining > 0; line++) {
                    for (const [column, length, color] of tokens.lines.get(line) || []) {
                        if (--remaining < 0) break;
                        buckets[color].push(new vscode.Range(line, column, line, column + length));
                    }
                }
            }
        }
        colors.styles.forEach((style, i) => editor.setDecorations(style, buckets[i]));
    }
    const paintTimers = new WeakMap();
    context.subscriptions.push(vscode.window.onDidChangeTextEditorVisibleRanges(({ editor }) => {
        if (!highlighted.has(editor.document)) return;
        clearTimeout(paintTimers.get(editor));
        paintTimers.set(editor, setTimeout(() => {
            if (vscode.window.visibleTextEditors.includes(editor)) paint(editor);
        }, 50));
    }), vscode.window.onDidChangeVisibleTextEditors(editors => editors.forEach(paint)),
    vscode.workspace.onDidChangeTextDocument(({ document }) => {
        if (highlighted.get(document)?.version === document.version) return;
        vscode.window.visibleTextEditors.filter(e => e.document === document).forEach(paint);
        highlighted.delete(document);
    }));
    context.subscriptions.push(semantic, vscode.workspace.onDidChangeConfiguration(e => {
        if (e.affectsConfiguration('erlangNet.highlighting')) {
            vscode.window.visibleTextEditors.forEach(paint);
            semantic.fire();
        }
    }));
    const ready = request('initialize', {
        processId: process.pid, capabilities: { textDocument: { publishDiagnostics: {} } },
        workspaceFolders: vscode.workspace.workspaceFolders?.map(f => ({ name: f.name, uri: f.uri.toString() }))
    }).then(response => {
        const legend = response.capabilities.semanticTokensProvider.legend;
        context.subscriptions.push(vscode.languages.registerDocumentSemanticTokensProvider(selector, provider,
            new vscode.SemanticTokensLegend(legend.tokenTypes, legend.tokenModifiers)));
        send('initialized', {});
        vscode.workspace.textDocuments.forEach(open);
        context.subscriptions.push(vscode.workspace.onDidOpenTextDocument(open),
            vscode.workspace.onDidChangeTextDocument(({ document: doc, contentChanges }) => {
                if (contentChanges.length && vscode.languages.match(selector, doc))
                    send('textDocument/didChange', { textDocument: file(doc), contentChanges: contentChanges.map(({ range, text }) => ({
                        range: { start: { line: range.start.line, character: range.start.character },
                            end: { line: range.end.line, character: range.end.character } }, text
                    })) });
                if (contentChanges.length && doc.fileName.endsWith('.hrl')) semantic.fire();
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
    function workspaceEdit(result) {
        if (!result) return undefined;
        const edit = new vscode.WorkspaceEdit();
        for (const [uri, changes] of Object.entries(result.changes)) {
            for (const change of changes) edit.replace(vscode.Uri.parse(uri), range(change.range), change.newText);
        }
        return edit;
    }
    const provider = {
        onDidChangeSemanticTokens: semantic.event,
        async provideWorkspaceSymbols(query) {
            await ready;
            const items = await request('workspace/symbol', { query });
            return items.map(i => new vscode.SymbolInformation(i.name, vscode.SymbolKind.Function,
                i.containerName, new vscode.Location(vscode.Uri.parse(i.location.uri), range(i.location.range))));
        },
        async provideDocumentSemanticTokens(doc) {
            if (!vscode.workspace.getConfiguration('erlangNet.highlighting', doc.uri).get('enabled', true))
                return new vscode.SemanticTokens(new Uint32Array());
            const version = doc.version;
            const result = await query('semanticTokens/full', doc);
            if (version !== doc.version) return;
            const lines = new Map();
            const data = result.data;
            let line = 0, column = 0;
            for (let i = 0; i < data.length; i += 5) {
                line += data[i];
                column = (data[i] ? 0 : column) + data[i + 1];
                const kind = data[i + 3];
                if (kind !== 1 && kind !== 2) continue;
                if (!lines.has(line)) lines.set(line, []);
                lines.get(line).push([column, data[i + 2], kind === 2 ? 2 : data[i + 4] & 1]);
            }
            highlighted.set(doc, { version, lines });
            vscode.window.visibleTextEditors.filter(e => e.document === doc).forEach(paint);
            return new vscode.SemanticTokens(Uint32Array.from(result.data));
        },
        async provideSignatureHelp(doc, pos) {
            const result = await query('signatureHelp', doc, pos);
            if (!result) return;
            const help = new vscode.SignatureHelp();
            help.activeSignature = result.activeSignature;
            help.activeParameter = result.activeParameter;
            help.signatures = result.signatures.map(s => {
                const signature = new vscode.SignatureInformation(s.label, s.documentation);
                signature.parameters = s.parameters.map(p => new vscode.ParameterInformation(p.label));
                return signature;
            });
            return help;
        },
        async prepareRename(doc, pos) {
            const target = await query('prepareRename', doc, pos);
            if (!target) throw new Error('Select an Erlang function or variable.');
            return { range: range(target.range), placeholder: target.placeholder };
        },
        async provideRenameEdits(doc, pos, newName) {
            await ready;
            return workspaceEdit(await request('textDocument/rename', { textDocument: file(doc),
                position: { line: pos.line, character: pos.character }, newName }));
        },
        async provideCodeActions(doc, selection) {
            await ready;
            const point = p => ({ line: p.line, character: p.character });
            const actions = await request('textDocument/codeAction', { textDocument: file(doc),
                range: { start: point(selection.start), end: point(selection.end) }, context: { diagnostics: [] } });
            return actions.map(item => {
                const action = new vscode.CodeAction(item.title, item.kind === "quickfix" ? vscode.CodeActionKind.QuickFix : vscode.CodeActionKind.RefactorRewrite);
                action.edit = workspaceEdit(item.edit);
                return action;
            });
        },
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
                const kinds = vscode.CompletionItemKind;
                const kind = { 5: kinds.Field, 6: kinds.Variable, 9: kinds.Module, 21: kinds.Constant, 22: kinds.Struct };
                const item = new vscode.CompletionItem(i.label, kind[i.kind] ?? kinds.Function);
                item.documentation = i.documentation;
                item.insertText = i.insertText;
                item.detail = i.detail;
                return item;
            });
        },
        provideEvaluatableExpression(document, position) {
            if (!vscode.workspace.getConfiguration('erlangNet.debug').get('dataTips', true)) return;
            const selected = document.getWordRangeAtPosition(position, /[A-Z_][\w@]*/);
            return selected && new vscode.EvaluatableExpression(selected);
        }
    };
    const api = vscode.languages;
    context.subscriptions.push(api.registerWorkspaceSymbolProvider(provider), api.registerDocumentSymbolProvider(selector, provider),
        api.registerDefinitionProvider(selector, provider), api.registerReferenceProvider(selector, provider),
        api.registerHoverProvider(selector, provider), api.registerCompletionItemProvider(selector, provider, ':', '?', '#', '{', '.'),
        api.registerSignatureHelpProvider(selector, provider, '(', ','),
        api.registerRenameProvider(selector, provider), api.registerCodeActionsProvider(selector, provider),
        api.registerEvaluatableExpressionProvider(selector, provider));
    require('./inline').register(vscode, context, async input => {
        await ready;
        return request('erlang/mixedCompletion', input);
    });
    return ready;
};

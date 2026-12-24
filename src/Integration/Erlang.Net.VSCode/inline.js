'use strict';

const keywords = ['receive', 'after', 'case', 'of', 'when', 'begin', 'end', 'fun', 'if', 'andalso', 'orelse', 'div', 'rem'];
const host = /\/\/[^\n]*|\/\*[\s\S]*?\*\/|'(?:\\.|[^'\\])*'|(\[\s*(?:global::)?(?:Erlang\.)?Erlang(?:Attribute)?\s*\(\s*)?("""[\s\S]*?"""|@"(?:""|[^"])*"|"(?:\\.|[^"\\\r\n])*")|(?:\b(?:class|new|struct|record|namespace|is)\s+|\.)erl\b|\berl\s*(?:\(\s*\w+\s*\)\s*)?\{/g;
const guest = /%[^\n]*|"(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])*'|\$\\?.|[{}]|@?\w+|[=+*/<>!:\-|]+/g;

function blocks(text) {
    const result = [];
    host.lastIndex = 0;
    for (let m; (m = host.exec(text));) {
        if (!m[1] && !m[0].startsWith('erl')) continue;
        let depth = 1;
        const quote = m[1] && m[2].startsWith('"""') ? 3 : 1;
        const start = m[1] ? m.index + m[1].length + quote + Number(m[2][0] === '@') : host.lastIndex;
        const block = { raw: !m[1], start, end: m[1] ? host.lastIndex - quote : text.length, tokens: [] };
        if (!m[1]) block.tokens.push({ value: 'erl', kind: 0, start: m.index });
        guest.lastIndex = block.start;
        for (let token; (token = guest.exec(text));) {
            const value = token[0];
            if (token.index >= block.end || token.index + value.length > block.end) break;
            if (value === '{') depth++;
            if (!m[1] && value === '}' && --depth === 0) {
                block.end = token.index;
                break;
            }
            const kind = keywords.includes(value) ? 0 : value.startsWith('@') ? 1 :
                /^[A-Z_]/.test(value) ? 2 : value.startsWith('%') ? 3 : /^['"]/.test(value) ? 4 :
                /^\d/.test(value) ? 5 : /^[a-z]/.test(value) ? 6 : 7;
            if (kind >= 0) block.tokens.push({ value, kind, start: token.index });
        }
        result.push(block);
        if (!m[1]) host.lastIndex = block.end + 1;
    }
    return result;
}

function hasBlock(text) {
    return text.length <= 1024 * 1024 && text.includes('erl') && blocks(text).some(b => b.raw);
}

function register(vscode, context) {
    const languages = vscode.languages;
    const selector = ['csharp', 'erlang-mixed'].map(language => ({ language, scheme: 'file' }));
    const selectMixed = doc => {
        if (doc.languageId === 'csharp' && doc.uri.scheme === 'file' && hasBlock(doc.getText()))
            return languages.setTextDocumentLanguage(doc, 'erlang-mixed');
    };
    context.subscriptions.push(vscode.workspace.onDidOpenTextDocument(selectMixed));
    for (const doc of vscode.workspace.textDocuments) selectMixed(doc);
    const legend = new vscode.SemanticTokensLegend(['keyword', 'parameter', 'variable', 'comment', 'string', 'number', 'function', 'operator']);
    const range = (doc, token) => new vscode.Range(doc.positionAt(token.start), doc.positionAt(token.start + token.value.length));
    const find = (doc, pos) => blocks(doc.getText()).find(b => b.start <= doc.offsetAt(pos) && doc.offsetAt(pos) <= b.end);
    context.subscriptions.push(
        languages.registerDocumentRangeSemanticTokensProvider(selector, {
            provideDocumentRangeSemanticTokens(doc, visible) {
                const result = new vscode.SemanticTokensBuilder(legend);
                for (const block of blocks(doc.getText())) {
                    for (const token of block.tokens) {
                        const span = range(doc, token);
                        if (span.isSingleLine && span.intersection(visible)) result.push(span.start.line, span.start.character, token.value.length, token.kind, 0);
                    }
                }
                return result.build();
            }
        }, legend),
        languages.registerCompletionItemProvider(selector, {
            provideCompletionItems(doc, pos) {
                const block = find(doc, pos);
                if (!block) return;
                const before = doc.getText().slice(0, block.start);
                const names = [...before.matchAll(/\b(?:var|[A-Za-z_]\w*(?:<[^;\n]+>|\[\])?)\s+([a-zA-Z_]\w*)\s*(?=[=,;)])/g)].map(m => m[1]);
                if (doc.lineAt(pos).text.slice(0, pos.character).endsWith('@'))
                    return [...new Set(names)].map(name => new vscode.CompletionItem(name, vscode.CompletionItemKind.Variable));
                return keywords.map(name => new vscode.CompletionItem(name, vscode.CompletionItemKind.Keyword));
            }
        }, '@'),
        languages.registerDefinitionProvider(selector, {
            async provideDefinition(doc, pos) {
                const local = await lookup(doc, pos);
                if (local) return new vscode.Location(doc.uri, doc.positionAt(local.offsets[0]));
            }
        }),
        languages.registerReferenceProvider(selector, {
            async provideReferences(doc, pos, options) {
                const local = await lookup(doc, pos);
                return local?.offsets.slice(options.includeDeclaration ? 0 : 1)
                    .map(start => new vscode.Location(doc.uri, range(doc, { start, value: local.name })));
            }
        }),
        languages.registerRenameProvider(selector, {
            async prepareRename(doc, pos) {
                const local = await lookup(doc, pos);
                if (!local) return;
                return range(doc, { start: local.start, value: local.name });
            },
            async provideRenameEdits(doc, pos, name) {
                const local = await lookup(doc, pos);
                if (!local) return;
                if (!/^[a-zA-Z_][a-zA-Z_0-9]*$/.test(name) || new RegExp('\\b' + name + '\\b').test(doc.getText()))
                    throw new Error('Use a fresh C# identifier.');
                const edit = new vscode.WorkspaceEdit();
                for (const start of local.offsets)
                    edit.replace(doc.uri, range(doc, { start, value: local.name }), name);
                return edit;
            }
        })
    );

    async function lookup(doc, pos) {
        if (!find(doc, pos) || doc.isDirty || !vscode.workspace.isTrusted) return;
        const folder = vscode.workspace.getWorkspaceFolder(doc.uri);
        if (!folder) return;
        const version = doc.version;
        // obj may be excluded by the workspace search provider.
        for await (const file of bindingMaps(vscode, folder.uri, doc.uri)) {
            try {
                const bytes = await vscode.workspace.fs.readFile(file);
                const map = JSON.parse(Buffer.from(bytes).toString('utf8'));
                if (doc.version !== version || doc.isDirty || doc.isClosed) return;
                const source = doc.uri.fsPath;
                if (process.platform === 'win32' ? map.source.toLowerCase() !== source.toLowerCase() : map.source !== source) continue;
                const result = symbolAt(map, doc.getText(), doc.offsetAt(pos));
                if (result) return result;
            } catch { /* The build may be replacing the map. */ }
        }
    }
}

async function* bindingMaps(vscode, root, source) {
    const path = require('node:path');
    const join = vscode.Uri.joinPath;
    const filename = path.basename(source.fsPath, '.cs') + '.g.cs.map.json';
    async function directories(parent) {
        try {
            const entries = await vscode.workspace.fs.readDirectory(parent);
            return entries.filter(([, type]) => type === vscode.FileType.Directory)
                .map(([name]) => join(parent, name));
        } catch { return []; }
    }
    let current = join(source, '..');
    while (true) {
        for (const config of await directories(join(current, 'obj'))) {
            for (const framework of await directories(config)) {
                for (const dir of await directories(join(framework, 'inline'))) {
                    yield join(dir, filename);
                }
            }
        }
        const parent = join(current, '..');
        if (!path.relative(root.fsPath, current.fsPath) || parent.path === current.path) break;
        current = parent;
    }
    // Linked files can belong to a project outside their source directory.
    const pattern = new vscode.RelativePattern(root, '**/obj/*/*/inline/*/*.g.cs.map.json');
    yield* await vscode.workspace.findFiles(pattern, null, 256);
}

function symbolAt(map, text, position) {
    const digest = require('node:crypto').createHash('sha256').update(text).digest('hex').toUpperCase();
    if (digest !== map.digest) return;
    for (const { name, offsets } of map.locals) {
        if (!/^[a-zA-Z_][a-zA-Z_0-9]*$/.test(name) ||
            !offsets.every(i => Number.isInteger(i) && i >= 0 && text.slice(i, i + name.length) === name)) continue;
        const start = offsets.find(i => i <= position + 1 && position <= i + name.length && text[i - 1] === '@');
        if (start !== undefined) return { start, offsets, name };
    }
}

module.exports = { blocks, hasBlock, register, symbolAt, bindingMaps };

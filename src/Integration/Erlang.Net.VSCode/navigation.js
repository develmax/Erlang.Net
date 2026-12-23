'use strict';

const vscode = require('vscode');
const path = require('node:path');

// Preserve offsets while skipping comments and literals. Resolve calls by module, name and arity.
function tokens(document) {
    const text = document.getText();
    const regex = /%[^\n]*|"(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])*'|\$\\?.|[a-zA-Z_][\w@]*|<<|>>|->|[^\s]/g;
    const result = [];
    for (const match of text.matchAll(regex)) {
        if (!match[0].startsWith('%')) result.push({ word: match[0], offset: match.index });
    }
    return result;
}

function arity(list, i) {
    let level = 0;
    let count = list[i + 1]?.word === ')' ? 0 : 1;
    for (let j = i; j < list.length; j++) {
        const word = list[j].word;
        if (['(', '[', '{', '<<', 'begin', 'case', 'if', 'try', 'receive'].includes(word) ||
            (word === 'fun' && list[j + 1]?.word === '(')) level++;
        if ([')', ']', '}', '>>', 'end'].includes(word) && --level === 0) return count;
        if (word === ',' && level === 1) count++;
    }
    return -1;
}

function functions(document) {
    const list = tokens(document);
    const local = path.basename(document.fileName, '.erl');
    const result = [];
    for (let i = 0; i < list.length; i++) {
        const { word, offset } = list[i];
        if (!/^[a-z']/.test(word) || list[i + 1]?.word !== '(' || list[i - 1]?.word === '-') continue;
        const module = list[i - 1]?.word === ':' ? list[i - 2]?.word : local;
        const definition = i === 0 || ['.', ';'].includes(list[i - 1]?.word);
        const range = new vscode.Range(document.positionAt(offset), document.positionAt(offset + word.length));
        result.push({ module, name: word, arity: arity(list, i + 1), definition, range });
    }
    return result;
}

async function locations(document, position, definitionsOnly, includeDeclaration, token) {
    const selected = functions(document).find(f => f.range.contains(position));
    if (!selected || !/^[a-z][\w@]*$/.test(selected.module)) return [];
    const pattern = definitionsOnly ? '**/' + selected.module + '.erl' : '**/*.erl';
    const files = await vscode.workspace.findFiles(pattern, '**/{bin,obj,.git,node_modules,_build}/**', undefined, token);
    const results = [];
    for (const uri of files) {
        if (token.isCancellationRequested) break;
        const doc = await vscode.workspace.openTextDocument(uri);
        for (const item of functions(doc)) {
            if (item.module !== selected.module || item.name !== selected.name || item.arity !== selected.arity) continue;
            if (item.definition ? includeDeclaration : !definitionsOnly)
                results.push(new vscode.Location(uri, item.range));
        }
    }
    return results;
}

exports.provideDefinition = (doc, pos, token) => locations(doc, pos, true, true, token);
exports.provideReferences = (doc, pos, ctx, token) => locations(doc, pos, false, ctx.includeDeclaration, token);
exports.provideDocumentSymbols = doc => functions(doc).filter(f => f.definition).map(f =>
    new vscode.DocumentSymbol(f.name + '/' + f.arity, f.module, vscode.SymbolKind.Function, f.range, f.range));
exports.provideEvaluatableExpression = (document, position) => {
    const range = document.getWordRangeAtPosition(position, /[A-Z_][\w@]*/);
    return range && new vscode.EvaluatableExpression(range);
};

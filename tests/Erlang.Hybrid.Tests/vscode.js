'use strict';
const vscode = require('vscode');
const fs = require('node:fs');
const assert = require('node:assert/strict');

exports.run = async () => {
    const log = message => fs.appendFileSync(process.env.ERLANG_IDE_REPORT, message + '\n');
    try {
        await vscode.extensions.getExtension('erlang-net.erlang-net').activate();
        const uri = vscode.Uri.joinPath(vscode.workspace.workspaceFolders[0].uri, 'Program.cs');
        let doc = await vscode.workspace.openTextDocument(uri);
        for (let i = 0; i < 50 && doc.languageId !== 'erlang-mixed'; i++) {
            await new Promise(resolve => setTimeout(resolve, 100));
            doc = await vscode.workspace.openTextDocument(uri);
        }
        assert.equal(doc.languageId, 'erlang-mixed');
        await vscode.window.showTextDocument(doc);
        log('PASS loaded mixed C# in VS Code ' + vscode.version);
        const text = doc.getText();
        const start = text.indexOf('@numbers');
        const exec = vscode.commands.executeCommand;
        const items = await exec('vscode.executeCompletionItemProvider', uri, doc.positionAt(start + 1), '@');
        assert.ok(items.items.some(i => i.label === 'numbers'));
        log('PASS capture completion');
        for (const [prefix, expected] of [['Console.', 'WriteLine'], ['lists:', 'sum'], ['O.', 'IsPaid']]) {
            const at = doc.positionAt(text.indexOf(prefix) + prefix.length);
            const list = await exec('vscode.executeCompletionItemProvider', uri, at);
            assert.ok(list.items.some(item => item.label === expected), prefix + expected);
            log('PASS ' + prefix + expected);
        }
        for (const [target, expected] of [['WriteLine', 'WriteLine'], ['@numbers', 'List<int> numbers'],
            ['lists:sum', 'lists:sum('], ['O.IsPaid', 'bool Order.IsPaid']]) {
            const point = doc.positionAt(text.indexOf(target) + target.length - 1);
            const hover = await exec('vscode.executeHoverProvider', uri, point);
            assert.ok(hover.some(item => JSON.stringify(item.contents).includes(expected)), target);
            log('PASS hover ' + target);
        }
        const pos = doc.positionAt(start + 2);
        log('Workspace trusted=' + vscode.workspace.isTrusted + ', dirty=' + doc.isDirty + ', source=' + doc.uri.fsPath);
        const defs = await exec('vscode.executeDefinitionProvider', uri, pos);
        log('Definitions: ' + JSON.stringify(defs));
        assert.ok(defs.some(d => doc.offsetAt((d.range ?? d.targetSelectionRange).start) === text.indexOf('numbers')));
        const refs = await exec('vscode.executeReferenceProvider', uri, pos);
        assert.equal(refs.length, 4);
        log('PASS definition and four references');
        const edit = await exec('vscode.executeDocumentRenameProvider', uri, pos, 'newNumbers');
        assert.equal(edit.get(uri).length, 4);
        log('PASS scoped rename preview');
        const calculator = await vscode.workspace.openTextDocument(vscode.Uri.joinPath(vscode.workspace.workspaceFolders[0].uri, 'Calculator.cs'));
        assert.equal(calculator.languageId, 'csharp');
        await vscode.window.showTextDocument(calculator);
        const span = new vscode.Range(calculator.positionAt(0), calculator.positionAt(calculator.getText().length));
        const tokens = await exec('vscode.provideDocumentRangeSemanticTokens', calculator.uri, span);
        assert.ok(tokens?.data.length >= 25, 'Expected Erlang attribute tokens');
        log('PASS C# attribute range tokens');
    } catch (error) {
        log(error.stack);
        throw error;
    }
};

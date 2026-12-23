'use strict';

const vscode = require('vscode');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

exports.run = async function () {
    const root = vscode.workspace.workspaceFolders[0];
    const log = line => fs.appendFileSync(process.env.ERLANG_IDE_REPORT, line + '\n');
    try {
        await vscode.extensions.getExtension('erlang-net.erlang-net').activate();
        const file = vscode.Uri.joinPath(root.uri, 'src/demo.erl');
        const document = await vscode.workspace.openTextDocument(file);
        await vscode.window.showTextDocument(document);
        const select = new vscode.Position(6, 19);
        const defs = await vscode.commands.executeCommand('vscode.executeDefinitionProvider', file, select);
        assert(defs.some(d => path.basename(d.uri.fsPath) === 'price.erl' && d.range.start.line === 3));
        log('PASS VS Code definition from demo to price:add/1');
        const symbols = await vscode.commands.executeCommand('vscode.executeDocumentSymbolProvider', file);
        assert(symbols.some(s => s.name === 'main/1'));
        const refs = await vscode.commands.executeCommand('vscode.executeReferenceProvider', file, select);
        assert(refs.length >= 2);
        const workspace = await vscode.commands.executeCommand('vscode.executeWorkspaceSymbolProvider', 'price:add');
        assert(workspace.some(item => item.name === 'add/1' && item.containerName === 'price'));
        log('PASS VS Code document and workspace symbols and references');
        const hover = await vscode.commands.executeCommand('vscode.executeHoverProvider', file, select);
        assert(hover.some(h => h.contents.some(c => c.value?.replaceAll('\\', '').includes('price:add/1'))), JSON.stringify(hover));
        const list = await vscode.commands.executeCommand('vscode.executeCompletionItemProvider', file, new vscode.Position(6, 18));
        assert(list.items.some(i => i.label === 'add/1'));
        log('PASS VS Code server hover and remote completion');
        // Verify unsaved edits and clearing diagnostics without changing the sample on disk.
        const original = document.getText();
        const replace = async text => {
            const edit = new vscode.WorkspaceEdit();
            edit.replace(file, new vscode.Range(document.positionAt(0), document.positionAt(document.getText().length)), text);
            assert(await vscode.workspace.applyEdit(edit));
            await vscode.commands.executeCommand('vscode.executeDocumentSymbolProvider', file);
        };
        const errors = () => vscode.languages.getDiagnostics(file).filter(d => d.source === 'Erlang.Net');
        const expectErrors = async count => {
            for (let i = 0; i < 100 && errors().length !== count; i++)
                await new Promise(resolve => setTimeout(resolve, 50));
            assert.equal(errors().length, count);
        };
        const tokens = await vscode.commands.executeCommand('vscode.provideDocumentSemanticTokens', file);
        assert(tokens?.data.length > 10);
        const kinds = new Set();
        for (let i = 0; i < tokens.data.length; i += 5) kinds.add(tokens.data[i+3] + '/' + tokens.data[i+4]);
        assert(['1/0', '1/1', '2/0'].every(k => kinds.has(k)), JSON.stringify([...kinds]));
        assert.equal(vscode.workspace.getConfiguration('erlangNet.debug').get('inlineValues'), false);
        const highlighting = vscode.workspace.getConfiguration('erlangNet.highlighting');
        try {
            await highlighting.update('enabled', false, vscode.ConfigurationTarget.Workspace);
            const empty = await vscode.commands.executeCommand('vscode.provideDocumentSemanticTokens', file);
            assert(!empty?.data.length);
        } finally { await highlighting.update('enabled', undefined, vscode.ConfigurationTarget.Workspace); }
        log('PASS VS Code semantic highlighting disabled and restored');
        const coloring = vscode.workspace.getConfiguration('erlangNet.highlighting');
        try {
            await coloring.update('schemes', { Personal: { dark: ['#DEDEDE','#EEEEDD','#DDDDEE'], light: ['#111111','#222222','#333333'] } }, vscode.ConfigurationTarget.Workspace);
            for (const scheme of ['Orchard','Dusk','Personal']) {
                await coloring.update('scheme', scheme, vscode.ConfigurationTarget.Workspace);
                const snapshot = await vscode.commands.executeCommand('vscode.provideDocumentSemanticTokens', file);
                assert(snapshot.data.length === tokens.data.length);
            }
        } finally {
            await coloring.update('scheme', undefined, vscode.ConfigurationTarget.Workspace);
            await coloring.update('schemes', undefined, vscode.ConfigurationTarget.Workspace);
        }
        log('PASS VS Code built-in and custom color scheme selection');
        log('PASS VS Code local, external and variable tokens, hover-only default');
        const rename = await vscode.commands.executeCommand('vscode.executeDocumentRenameProvider', file, select, 'calculate');
        assert(rename.entries().length === 2);
        assert(rename.entries().reduce((sum, [, items]) => sum + items.length, 0) === 3);
        log('PASS VS Code cross-file rename including export');
        await replace('-module(demo).\nrun(X) -> lists:map(fun(A) -> A end, X).\n');
        const line = document.lineAt(1).text;
        const options = await vscode.commands.executeCommand('vscode.executeCompletionItemProvider', file,
            new vscode.Position(1, line.indexOf('map')));
        const map = options.items.find(i => i.label === 'map/2');
        assert(map && map.detail.includes('Fun, List1'));
        const help = await vscode.commands.executeCommand('vscode.executeSignatureHelpProvider', file,
            new vscode.Position(1, line.lastIndexOf('X')));
        assert(help?.activeParameter === 1 && help.signatures.some(s => s.label.includes('map(Fun, List1)')));
        log('PASS VS Code OTP completion and signature help');
        const actions = await vscode.commands.executeCommand('vscode.executeCodeActionProvider', file,
            new vscode.Range(1, 0, 1, 3), 'refactor.rewrite');
        assert(actions.some(a => a.title === 'Export run/1'));
        log('PASS VS Code export refactoring');
        await replace('-module(demo).\n-behaviour(gen_server).\n');
        await expectErrors(3);
        assert(errors().every(d => d.severity === vscode.DiagnosticSeverity.Warning && d.code === 'missing-callback'));
        const fixes = await vscode.commands.executeCommand('vscode.executeCodeActionProvider', file,
            new vscode.Range(1, 1, 1, 10), 'quickfix', 10);
        const implement = fixes.find(a => a.title === 'Implement gen_server callbacks');
        assert(implement?.edit && await vscode.workspace.applyEdit(implement.edit));
        await expectErrors(0);
        assert(document.getText().includes('handle_call(_Arg1, _Arg2, _Arg3)'));
        log('PASS VS Code callback warnings, apply missing implementations and reanalyze');
        await replace('-module(demo).\n-export([run/1]).\n-define(M(X),{ok,X}).\n-type t(A) :: {ok,A}.\n-spec run(atom()) -> t(integer()).\nrun(X) -> ?M(X).\n');
        await expectErrors(1);
        assert.equal(errors()[0].code, 'return-type');
        const inferred = await vscode.commands.executeCommand('vscode.executeHoverProvider', file, new vscode.Position(5, 4));
        assert(inferred.some(h => h.contents.some(c => c.value?.replaceAll('\\', '').replace(/&nbsp;|\s/g, ' ').includes('X :: atom()'))), JSON.stringify(inferred.map(h => h.contents.map(c => c.value))));
        log('PASS VS Code macro result type and inferred variable hover');
        await replace('-module(demo).\n-export([run/0]).\nrun() -> ok.\n');
        await expectErrors(0);
        await replace('-module(demo).\n-export([run/0]).\nrun() -> price:add(bad).\n');
        await expectErrors(1);
        assert.equal(errors()[0].code, 'impossible-call');
        log('PASS VS Code inferred remote tuple argument without a spec');
        await replace('-module(demo).\n-export([run/1]).\nrun(X) -> case X of {ok,Y} -> Y; {error,Y} -> Y end.\n');
        await expectErrors(0);
        const branch = await vscode.commands.executeCommand('vscode.executeDocumentRenameProvider', file,
            new vscode.Position(2, document.lineAt(2).text.indexOf('Y')), 'Result');
        assert.equal(branch.entries()[0][1].length, 2);
        assert(await vscode.workspace.applyEdit(branch));
        assert(document.getText().includes('{ok,Result} -> Result; {error,Y} -> Y'));
        log('PASS VS Code branch-safe rename edits applied');
        await replace(original + '\nbad() -> "unterminated');
        await expectErrors(1);
        await replace(original);
        await expectErrors(0);
        await document.save();
        log('PASS VS Code unsaved diagnostics and recovery');
        const bp = new vscode.SourceBreakpoint(new vscode.Location(file, new vscode.Position(6, 0)));
        vscode.debug.addBreakpoints([bp]);
        for (const backend of ['Clr', 'Beam']) {
            let resolve, reject, passed = false, exited = false, disconnected = false;
            const complete = new Promise((ok, fail) => { resolve = ok; reject = fail; });
            const timer = setTimeout(() => reject(new Error('Timeout ' + backend)), 90000);
            const tracker = vscode.debug.registerDebugAdapterTrackerFactory('erlang-net', {
                createDebugAdapterTracker(session) {
                    return {
                        onWillReceiveMessage(message) { log('IN ' + message.command); },
                        async onDidSendMessage(message) {
                            log('OUT ' + (message.event || message.command) + (message.success === false ? ' ' + message.message : ''));
                            if (message.event === 'exited') exited = message.body.exitCode === 0;
                            if (message.type === 'response' && message.command === 'disconnect') disconnected = message.success;
                            if (message.event !== 'stopped') return;
                            try {
                                const threadId = message.body.threadId;
                                const stack = await session.customRequest('stackTrace', { threadId });
                                const frame = stack.stackFrames[0];
                                assert.equal(frame.line, 7);
                                assert.equal(frame.name, 'demo:main/1 [' + backend + ']');
                                const scopes = await session.customRequest('scopes', { frameId: frame.id });
                                const vars = await session.customRequest('variables', {
                                    variablesReference: scopes.scopes[0].variablesReference
                                });
                                assert(vars.variables.some(v => v.name === 'Base' && v.value === '40'));
                                log('PASS VS Code ' + backend + ' breakpoint, stack and Base=40');
                                assert(await vscode.commands.executeCommand('erlangNet.processes.refresh') > 0);
                                log('PASS VS Code ' + backend + ' process view snapshot');
                                assert.equal(await vscode.commands.executeCommand('erlangNet.observer.refresh'), 9);
                                log('PASS VS Code ' + backend + ' observer sample');
                                const where = document.positionAt(document.getText().indexOf('Base') + 1);
                                let shown = false;
                                for (let i = 0; i < 30 && !shown; i++) {
                                    await new Promise(done => setTimeout(done, 100));
                                    const tips = await vscode.commands.executeCommand('vscode.executeHoverProvider', file, where);
                                    shown = tips.some(t => t.contents.some(md => md.value?.includes('Base = 40')));
                                }
                                assert(shown, 'Missing paused Base DataTip');
                                log('PASS VS Code ' + backend + ' paused DataTip Base = 40');
                                const settings = vscode.workspace.getConfiguration('erlangNet.debug');
                                try {
                                    await settings.update('dataTips', false, vscode.ConfigurationTarget.Workspace);
                                    const tips = await vscode.commands.executeCommand('vscode.executeHoverProvider', file, where);
                                    assert(!tips.some(t => t.contents.some(md => md.value?.includes('Base = 40'))));
                                } finally { await settings.update('dataTips', undefined, vscode.ConfigurationTarget.Workspace); }
                                log('PASS VS Code ' + backend + ' DataTips disabled and restored');
                                passed = true;
                                await session.customRequest('continue', { threadId });
                            } catch (e) { reject(e); }
                        },
                        onError(error) {
                            // VS Code 1.133 reports stdout close as "read error" even after a successful disconnect.
                            if (!exited || !disconnected || error.message !== 'read error') reject(error);
                        }
                    };
                }
            });
            const ended = vscode.debug.onDidTerminateDebugSession(s => {
                if (s.type === 'erlang-net') resolve();
            });
            try {
                assert(await vscode.debug.startDebugging(root, {
                    name: 'IDE ' + backend, type: 'erlang-net', request: 'launch', backend
                }));
                await complete;
                assert(passed && exited && disconnected);
            } finally {
                clearTimeout(timer);
                ended.dispose();
                tracker.dispose();
            }
        }
        vscode.debug.removeBreakpoints([bp]);
        log('PASS VS Code sessions terminated');
        if (process.env.ERLANG_PLT_PROJECT) {
            const client = vscode.Uri.file(path.join(process.env.ERLANG_PLT_PROJECT, 'src', 'client.erl'));
            await vscode.window.showTextDocument(await vscode.workspace.openTextDocument(client));
            const findings = () => vscode.languages.getDiagnostics(client).map(d => d.code).sort();
            for (let i = 0; i < 100 && findings().length !== 2; i++)
                await new Promise(resolve => setTimeout(resolve, 50));
            assert.deepEqual(findings(), ['argument-type', 'impossible-call']);
            log('PASS VS Code source-free NuGet argument and inferred call diagnostics');
        }
        if (process.env.ERLANG_POLY_PROJECT) {
            const client = vscode.Uri.file(path.join(process.env.ERLANG_POLY_PROJECT, 'src', 'poly_client.erl'));
            await vscode.window.showTextDocument(await vscode.workspace.openTextDocument(client));
            const codes = () => vscode.languages.getDiagnostics(client).sort((a,b) => a.range.start.line - b.range.start.line).map(d => d.code);
            for (let i = 0; i < 150 && codes().length !== 11; i++)
                await new Promise(resolve => setTimeout(resolve, 50));
            assert.deepEqual(codes(), [...Array(7).fill('impossible-call'), 'argument-type', 'argument-type', 'callback-argument', 'callback-result']);
            log('PASS VS Code eleven polymorphic diagnostics from two source-free packages');
        }
    } catch (e) {
        log(e.stack);
        throw e;
    }
};

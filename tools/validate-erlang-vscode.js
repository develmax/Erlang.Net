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
        log('PASS VS Code document symbols and references');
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
    } catch (e) {
        log(e.stack);
        throw e;
    }
};

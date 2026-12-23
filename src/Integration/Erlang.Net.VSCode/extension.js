'use strict';

const vscode = require('vscode');
const path = require('node:path');
const { execFile } = require('node:child_process');
const { promisify } = require('node:util');
const execute = promisify(execFile);
const type = 'erlang-net';
const exclude = '**/{bin,obj,.git,node_modules,_build}/**';

async function project(folder, configured) {
    const base = folder?.uri.fsPath || vscode.workspace.workspaceFolders?.[0]?.uri.fsPath;
    if (configured) {
        return path.resolve(base || '.', configured.replace('${workspaceFolder}', base || '.'));
    }
    const pattern = folder ? new vscode.RelativePattern(folder, '**/*.erlproj') : '**/*.erlproj';
    const files = await vscode.workspace.findFiles(pattern, exclude);
    if (!files.length) throw new Error('Open a folder containing an Erlang.Net.Sdk .erlproj application.');
    if (files.length === 1) return files[0].fsPath;
    return vscode.window.showQuickPick(files.map(file => file.fsPath), { placeHolder: 'Select an Erlang application' });
}

function activate(context) {
    const output = vscode.window.createOutputChannel('Erlang.Net');
    const add = (...items) => context.subscriptions.push(...items);
    add(output, vscode.debug.registerDebugConfigurationProvider(type, {
        async resolveDebugConfiguration(folder, config) {
            if (!vscode.workspace.isTrusted) throw new Error('Debugging requires a trusted workspace.');
            const target = await project(folder, config.project);
            if (!target) return undefined;
            return { name: 'Debug Erlang', type, request: 'launch', backend: 'Clr', ...config, project: target };
        }
    }), vscode.debug.registerDebugAdapterDescriptorFactory(type, {
        async createDebugAdapterDescriptor(session) {
            const cfg = session.configuration;
            const cwd = path.dirname(cfg.project);
            const args = ['build', cfg.project, '-t:Build', '-c', 'Debug', '-v:q',
                '-p:ErlangDebug=true', '-getProperty:TargetPath,OutputType,ErlangBackend'];
            output.appendLine('Building ' + cfg.project);
            try {
                const result = await execute('dotnet', args, { cwd, windowsHide: true, maxBuffer: 8388608 });
                output.appendLine(result.stderr);
                const properties = JSON.parse(result.stdout).Properties;
                if (properties.OutputType !== 'Exe') throw new Error('Choose an executable .erlproj.');
                if (![cfg.backend, 'Both'].includes(properties.ErlangBackend))
                    throw new Error('Select ' + properties.ErlangBackend + ' or build the application with ErlangBackend=Both.');
                return new vscode.DebugAdapterExecutable('dotnet', [properties.TargetPath], { cwd });
            } catch (error) {
                output.appendLine([error.stdout, error.stderr, error.message].filter(Boolean).join('\n'));
                output.show(true);
                throw error;
            }
        }
    }));
    for (const backend of ['Clr', 'Beam']) {
        add(vscode.commands.registerCommand('erlangNet.debug' + backend, () => {
            const folder = vscode.window.activeTextEditor
                ? vscode.workspace.getWorkspaceFolder(vscode.window.activeTextEditor.document.uri) : undefined;
            return vscode.debug.startDebugging(folder, { name: 'Erlang ' + backend, type, request: 'launch', backend });
        }));
    }
    const selector = { scheme: 'file', pattern: '**/*.{erl,hrl}' };
    const navigation = require('./navigation');
    add(vscode.languages.registerDocumentSymbolProvider(selector, navigation),
        vscode.languages.registerDefinitionProvider(selector, navigation),
        vscode.languages.registerReferenceProvider(selector, navigation),
        vscode.languages.registerEvaluatableExpressionProvider(selector, navigation));
}

module.exports = { activate };

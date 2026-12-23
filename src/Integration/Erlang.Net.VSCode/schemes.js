'use strict';

const vscode = require('vscode');
const defaults = {
    Harbor: { dark: ['#E7BB83','#91C9BA','#D4C2E9'], light: ['#884C13','#176957','#614285'] },
    Orchard: { dark: ['#E4C88F','#B1D69A','#E7ADBC'], light: ['#855411','#386423','#923F59'] },
    Dusk: { dark: ['#F0AA94','#98CBE0','#C5C6A0'], light: ['#953F2B','#1B627D','#595D28'] }
};
const roles = ['localFunction','libraryFunction','variable'];
const valid = value => /^#[a-fA-F0-9]{6}$/.test(value);

module.exports = function schemes(context, repaint) {
    const config = () => vscode.workspace.getConfiguration('erlangNet.highlighting');
    const all = () => ({ ...config().get('schemes', {}), ...defaults });
    const name = () => config().get('scheme', 'Harbor');
    const choose = key => config().update('scheme', key, vscode.ConfigurationTarget.Global);
    const holder = { styles: [] };
    function update() {
        holder.styles.forEach(style => style.dispose());
        const kind = vscode.window.activeColorTheme.kind;
        const mode = kind === vscode.ColorThemeKind.Dark ? 'dark' : 'light';
        const scheme = name() === 'Harbor' ? null : all()[name()]?.[mode];
        holder.styles = roles.map((role,i) => vscode.window.createTextEditorDecorationType({
            color: kind === vscode.ColorThemeKind.HighContrast || kind === vscode.ColorThemeKind.HighContrastLight
                ? new vscode.ThemeColor('editor.foreground')
                : valid(scheme?.[i]) ? scheme[i] : new vscode.ThemeColor('erlangNet.' + role)
        }));
    }
    update();
    context.subscriptions.push({ dispose: () => holder.styles.forEach(style => style.dispose()) },
        vscode.window.onDidChangeActiveColorTheme(() => { update(); repaint(); }),
        vscode.workspace.onDidChangeConfiguration(e => {
            if (e.affectsConfiguration('erlangNet.highlighting')) { update(); repaint(); }
        }),
        vscode.commands.registerCommand('erlangNet.chooseScheme', async () => {
            const selected = await vscode.window.showQuickPick(Object.keys(all()), { title: 'Erlang color scheme' });
            if (selected) await choose(selected);
        }),
        vscode.commands.registerCommand('erlangNet.createScheme', async () => {
            const key = await vscode.window.showInputBox({ prompt: 'Save a new Erlang color scheme',
                validateInput: s => !s.trim() || s.length > 48 || s.trim() in all() ? 'Enter a unique name (1–48 characters)' : undefined });
            if (!key) return;
            const scheme = { dark: [], light: [] };
            for (const mode of ['dark','light']) {
                for (const [i,role] of roles.entries()) {
                    const value = await vscode.window.showInputBox({ title: key + ' · ' + mode + ' · ' + role,
                        value: all()[name()]?.[mode]?.[i] || defaults.Harbor[mode][i],
                        validateInput: s => valid(s) ? undefined : 'Use #RRGGBB' });
                    if (!value) return;
                    scheme[mode].push(value);
                }
            }
            const user = config().inspect('schemes')?.globalValue || {};
            await config().update('schemes', { ...user, [key.trim()]: scheme }, vscode.ConfigurationTarget.Global);
            await choose(key.trim());
        }));
    return holder;
};

namespace Erlang.LanguageServer;

internal sealed partial class Document
{
    private void CheckBehaviours(Workspace workspace)
    {
        foreach (var (name, location) in behaviours)
        {
            int at = SourceOffset(location);
            var candidates = workspace.Modules(name).ToArray();
            var provider = candidates.Length == 1 ? candidates[0] : null;
            var packaged = candidates.Length == 0
                ? workspace.ReferencesFor(this).Modules.FirstOrDefault(m => m.Name == name && m.Callbacks.Length > 0)
                : null;
            Function[]? required = provider != null && provider.contracts.Count > 0
                ? provider.contracts.Keys.Except(provider.optional).ToArray()
                : packaged?.Callbacks.Select(c => new Function(name, c.Name, c.Arity)).ToArray()
                    ?? (candidates.Length == 0 ? Catalog.Required(name) : null);
            if (required == null)
            {
                Report(
                    at,
                    "unknown-behaviour",
                    $"Cannot resolve a unique callback contract for {name}.",
                    2
                );
                continue;
            }

            var exports = new List<Function>();
            var create = new List<Function>();
            foreach (var callback in required)
            {
                var key = callback with { Module = Module };
                protectedNames.Add(key);
                if (provider != null) CheckContract(key, provider, provider.contracts[callback]);
                if (packaged != null)
                    CheckContract(key, name, packaged.Callbacks.Single(c => c.Name == key.Name && c.Arity == key.Arity).Contracts);
                bool defined = definitions.Contains(key);
                if (defined && Exports.Contains(key)) continue;
                if (!defined) create.Add(key);
                if (!Exports.Contains(key)) exports.Add(key);
                string problem = defined ? "is not exported" : "is missing";
                Report(
                    at,
                    "missing-callback",
                    $"{name} callback {key.Label} {problem}.",
                    2
                );
            }
            if (provider != null)
                foreach (var item in provider.optional) protectedNames.Add(item with { Module = Module });
            if (create.Count + exports.Count == 0) continue;
            if (required.Any(x => !System.Text.RegularExpressions.Regex.IsMatch(x.Name, "^[a-z][a-zA-Z0-9_@]*$") ||
                x.Arity is < 0 or > 255)) continue;
            var edits = new List<object>();
            string nl = Text.Contains("\r\n") ? "\r\n" : "\n";
            int end = Tokens.FirstOrDefault(t => t.Start >= at && t.Kind == "dot")?.End ?? 0;
            if (end == 0) continue;
            string export = exports.Count == 0 ? "" : $"{nl}-export([{string.Join(", ", exports.Select(x => x.Label))}]).";
            string bodies = string.Concat(create.Select(fn =>
            {
                var args = string.Join(", ", Enumerable.Range(1, fn.Arity).Select(n => $"_Arg{n}"));

                return $"{nl}{fn.Name}({args}) ->{nl}    erlang:error(not_implemented).{nl}";
            }));
            if (end == Text.Length) edits.Add(Replace(end, end, export + bodies));
            else
            {
                if (export.Length != 0) edits.Add(Replace(end, end, export));
                if (bodies.Length != 0) edits.Add(Replace(Text.Length, Text.Length, bodies));
            }
            Suggest(at, (create.Count == 0 ? "Export " : "Implement ") + name + " callbacks", edits.ToArray());
        }
    }
}

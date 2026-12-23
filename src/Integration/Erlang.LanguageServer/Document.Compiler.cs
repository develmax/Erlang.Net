using Erlang.Compiler.Passes;
using static Erlang.Compiler.Passes.PassPrimitives;

namespace Erlang.LanguageServer;

internal sealed partial class Document
{
    private sealed record Suggestion(
        int Start,
        int End,
        string Title,
        object[] Changes
    );
    private readonly List<Suggestion> suggestions = [];
    private readonly List<(string Name, object Position)> behaviours = [];
    private readonly HashSet<(int, string, string)> reported = [];
    private readonly Dictionary<Function, (string File, object Location)> included = [];
    private readonly HashSet<int> expandedLines = [];
    private readonly HashSet<Function> protectedNames = [];
    private bool analyzed;

    internal override IEnumerable<object> Items(object input) => Each(input);

    internal override int? Definition(Function key) => Symbols.FirstOrDefault(x => x.Key == key && x.Definition)?.Start;

    internal override void Prepare(IAnalysisWorkspace workspace)
    {
        if (parsed || incomplete || Tokens.Count == 0) return;
        Expand((Workspace)workspace);
        if (parsed) IndexForms();
    }

    internal override int SourceOffset(object location)
    {
        if (location is Link)
            location = Each(location).OfType<object[]>().FirstOrDefault(x => x[0] is "location")?[1] ?? 1L;
        if (location is object[] { Length: 2 } pair)
        {
            int line = Math.Clamp(Number(pair[0]) - 1, 0, lines.Count - 1);
            int at = lines[line];
            for (int i = 1; i < Number(pair[1]) && at < Text.Length && Text[at] != '\n'; i++)
                at += char.IsSurrogatePair(Text, at) ? 2 : 1;

            return at;
        }

        return location is long n ? lines[Math.Clamp((int)n - 1, 0, lines.Count - 1)] : 0;
    }

    private int EndAt(int at)
    {
        int i = TokenAt(at);

        return i < 0 ? Math.Min(at + 1, Text.Length) : Tokens[i].End;
    }

    internal override void Report(
        int start,
        string code,
        string message,
        int severity = 1
    )
    {
        if (reported.Add((start, code, message)))
            Diagnostics.Add(new { range = Range(start, EndAt(start)), severity, code, source = "Erlang.Net", message });
    }

    private object Replace(int start, int end, string newText) => new { range = Range(start, end), newText };

    private void Suggest(int start, string title, params object[] edits)
        => suggestions.Add(new(
            start,
            EndAt(start),
            title,
            edits
        ));

    private object? lint;
    private readonly HashSet<string> unsafeVariables = [];

    // Recheck the exact proposed edits with the same source snapshot. Existing
    // lint findings may remain, but a rename must not add compiler errors.
    private void ValidateRename(Workspace workspace, IEnumerable<(int Start, int End)> sites, string replacement)
    {
        if (incomplete || Tokens.Count == 0 || MissingHeader)
            throw new ArgumentException("Resolve preprocessing errors before renaming.");
        string proposed = Text;
        foreach (var (start, end) in sites.Distinct().OrderByDescending(x => x.Start))
            proposed = proposed[..start] + replacement + proposed[end..];
        var result = BeamPassCompiler.AnalyzeSource(FilePath, proposed, workspace.Include);
        if (Each(result.Forms).OfType<object[]>().Any(x => x[0] is "error"))
            throw new ArgumentException("Rename would change preprocessing or break syntax.");
        if (result.Lint is not object[] status || status is not ["error", var errorsAfter, _]) return;
        var before = lint;
        if (before == null)
            before = BeamPassCompiler.AnalyzeSource(FilePath, Text, workspace.Include).Lint;

        static IEnumerable<string> Reasons(object errors)
            => Each(errors).OfType<object[]>().SelectMany(group => Each(group[1]).OfType<object[]>())
                .Select(diagnostic => Show(diagnostic[2]));
        var prior = before is object[] old && old is ["error", var errorsBefore, _]
            ? Reasons(errorsBefore).ToList() : [];
        foreach (var error in Reasons(errorsAfter))
            if (!prior.Remove(error))
                throw new ArgumentException($"Rename introduces a compiler error: {error}");
    }

    private readonly List<(string File, object[] Detail)> errors = [];

    private void Expand(Workspace workspace)
    {
        try
        {
            var result = BeamPassCompiler.AnalyzeSource(
                FilePath,
                Text,
                (from, name, library) =>
            {
                var input = workspace.Include(from, name, library);
                if (input == null && from != FilePath) input = workspace.Include(FilePath, name, library);
                if (input is { } value) Headers.Add(value.Path);

                return input;
            }
            );
            lint = result.Lint;
            string file = Path.GetFileName(FilePath);
            foreach (var form in Each(result.Forms).OfType<object[]>())
            {
                if (form is ["attribute", _, "file", object[] info])
                {
                    file = Chars(info[0]);
                    continue;
                }
                if (form is ["error", object[] error])
                {
                    errors.Add((file, error));
                    incomplete = true;
                    continue;
                }
                bool main = file == Path.GetFileName(FilePath);
                if (main && form.Length > 1 && form[0] is "function" or "attribute")
                    expandedLines.Add(SourceOffset(form[1]));
                switch (form)
                {
                    case ["function", _, string name, var arity, _]:
                        var key = new Function(Module, name, Number(arity));
                        definitions.Add(key);
                        if (main) functions.Add(form);
                        else
                        {
                            protectedNames.Add(key);
                            if (Headers.Contains(file)) included[key] = (file, form[1]);
                        }
                        break;
                    case ["attribute", _, "module", string module]:
                        Module = module;
                        break;
                    case ["attribute", _, "import", object[] import] when import is [string owner, var imported]:
                        foreach (var fn in Each(imported).OfType<object[]>())
                            Imports[((string)fn[0], Number(fn[1]))] = owner;
                        break;
                    case ["attribute", _, "record", object[] layout]:
                        DefineRecord(layout);
                        break;
                    case ["attribute", _, "export", var exports]:
                        foreach (var fn in Each(exports).OfType<object[]>())
                            Exports.Add(new(Module, (string)fn[0], Number(fn[1])));
                        break;
                    case ["attribute", var pos, "behaviour" or "behavior", string behaviour]:
                        behaviours.Add((behaviour, pos));
                        Dependencies.Add(behaviour);
                        break;
                    case ["attribute", _, "callback" or "spec", object[] signature] when signature is [object[] id, var clauses] && id.Length == 2:
                        var target = new Function(Module, (string)id[0], Number(id[1]));
                        if (form[2] is "callback") contracts[target] = clauses;
                        else specs[target] = clauses;
                        break;
                    case ["attribute", _, "optional_callbacks", var omitted]:
                        foreach (var fn in Each(omitted).OfType<object[]>())
                            optional.Add(new(Module, (string)fn[0], Number(fn[1])));
                        break;
                    case ["attribute", _, "export_type", var types]:
                        foreach (var item in Each(types).OfType<object[]>()) exportedTypes.Add(((string)item[0], Number(item[1])));
                        break;
                    case ["attribute", _, "type" or "opaque", object[] alias]:
                        RegisterType(alias, form[2] is "opaque");
                        break;
                }
            }
            parsed = true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            incomplete = true;
            Report(
                0,
                "analysis",
                $"Compiler analysis incomplete: {ex.Message}",
                2
            );
        }
    }

    private void IndexForms()
    {
        foreach (var form in functions)
        {
            var key = new Function(Module, (string)form[2], Number(form[3]));
            if (!Symbols.Any(x => x.Definition && x.Key == key))
            {
                int at = SourceOffset(form[1]);
                Symbols.Add(new(
                    key,
                    true,
                    at,
                    EndAt(at)
                ));
                protectedNames.Add(key);
            }
            Observe(form[4]);
        }
    }

    private void Observe(object node)
    {
        if (node is Link)
        {
            foreach (var child in Each(node)) Observe(child);

            return;
        }
        if (node is not object[] term) return;
        if (term is ["function", object[] moduleNode, object[] functionNode, object[] arityNode] &&
            moduleNode is ["atom", _, string ownerName] && functionNode is ["atom", var site, string methodName] &&
            arityNode is ["integer", _, var size])
            expandedCalls.Add((new(ownerName, methodName, Number(size)), SourceOffset(site)));
        if (term is ["call", var callPosition, object[] apply, var arguments] &&
            (apply is ["atom", _, "apply"] || apply is ["remote", _, object[] erlang, object[] fn] &&
                erlang is ["atom", _, "erlang"] && fn is ["atom", _, "apply"]) &&
            Each(arguments).ToArray() is [object[] mod, object[] member, _] &&
            mod is ["atom", _, string moduleAtom] && member is ["atom", _, string functionAtom])
            expandedCalls.Add((new(moduleAtom, functionAtom, 0), SourceOffset(callPosition)));
        if (term is ["call", _, object[] target, var args])
        {
            string module = Module;
            int arity = Each(args).Count();
            if (target is ["remote", _, object[] owner, object[] called] && owner is ["atom", _, string name])
            {
                module = name;
                target = called;
            }
            if (target is ["atom", var position, string function])
            {
                var key = new Function(module, function, arity);
                int offset = SourceOffset(position);
                expandedCalls.Add((key, offset));
                if (!Symbols.Any(x => x.Start == offset && x.Key == key))
                    protectedNames.Add(key);
            }
        }
        foreach (var child in term) Observe(child);
    }

    public bool BlocksRename(Function key) => protectedNames.Contains(key) ||
        behaviours.Count != 0 && key.Module == Module && !analyzed;

    private bool Active(List<Erlang.Compiler.Token> form, bool fallback)
    {
        if (!parsed || incomplete || form.Count < 2) return fallback;
        int first = form[0].Start;

        return expandedLines.Contains(first) || form[0].Text == "-" && expandedLines.Contains(form[1].Start);
    }

    public void Analyze(Workspace workspace)
    {
        if (analyzed || !parsed || Tokens.Count == 0) return;
        analyzed = true;
        try
        {
            CollectDiagnostics(workspace);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            incomplete = true;
            Report(
                0,
                "analysis",
                $"Incomplete semantic information: {ex.Message}",
                2
            );
        }
    }

    private void CollectDiagnostics(Workspace workspace)
    {
        foreach (var (file, detail) in errors) Diagnostic(file, detail, 1);
        if (lint is object[] status)
        {
            if (status is ["error", var failures, _]) Messages(failures, 1);
            Messages(status[^1], 2);
        }
        if (incomplete) return;
        CheckBehaviours(workspace);
        CheckTypes(workspace);
    }

    private void Messages(object grouped, int severity)
    {
        foreach (var group in Each(grouped).OfType<object[]>())
            foreach (var detail in Each(group[1]).OfType<object[]>())
                Diagnostic(Chars(group[0]), detail, severity);
    }

    private void Diagnostic(string file, object[] detail, int severity)
    {
        if (detail.Length != 3) return;
        var reason = detail[2] as object[] ?? [detail[2]];
        string code = reason[0].ToString()!;
        if (code == "undefined_behaviour") return;
        if (reason is ["unsafe_var" or "unbound_var", string variable, ..]) unsafeVariables.Add(variable);
        if (reason is ["unused_function", object[] test] && test[0] is string function &&
            (function.EndsWith("_test") || function.EndsWith("_test_")) &&
            Headers.Any(h => Path.GetFileName(h) == "eunit.hrl")) return;
        int at = SourceOffset(detail[0]);
        bool main = file == Path.GetFileName(FilePath);
        string message = reason switch
        {
            ["include", _, var request] => $"Cannot resolve include {Chars(request)}.",
            ["unused_var", string v] => $"Variable {v} is unused.",
            ["unbound_var", string v, ..] => $"Unbound variable {v}.",
            ["unused_function", object[] fn] => $"Function {fn[0]}/{fn[1]} is unused.",
            ["undefined_function", object[] fn, ..] => $"Undefined function {fn[0]}/{fn[1]}.",
            ["undefined_type", object[] fn] => $"Undefined type {fn[0]}/{fn[1]}.",
            ["undefined", string macro, ..] => $"Undefined macro ?{macro}.",
            _ => $"{detail[1]}: {Show(detail[2], 6, 12)}"
        };
        if (!main)
        {
            string basename = Path.GetFileName(file);
            int index = Tokens.FindIndex(t => t.Kind == "string" && t.Text.EndsWith(basename, StringComparison.Ordinal));
            at = index < 0 ? 0 : Tokens[index].Start;
            message = $"{basename} {Show(detail[0])}: {message}";
        }
        else if (reason is ["undefined_function", object[] id, ..] &&
            MissingExports().FirstOrDefault(x => x.Key.Name == (string)id[0] && x.Key.Arity == Number(id[1])) is { } missing)
        {
            code = "missing-export";
            at = missing.Start;
        }
        else if (reason is ["unused_var", string name] && TokenAt(at) is int i && i >= 0 &&
            Tokens[i].Text == name && !Tokens.Any(t => t.Text == "_" + name))
            Suggest(at, $"Mark {name} as unused", Replace(at, EndAt(at), "_" + name));
        Report(
            at,
            code,
            message,
            severity
        );
    }
}

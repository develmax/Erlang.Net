using Erlang.Compiler;
using static Erlang.Compiler.Passes.PassPrimitives;

namespace Erlang.LanguageServer;

internal sealed partial class Document
{
    // Walk compiler forms in evaluation order. Each map contains the bindings
    // visible at a point. Cloning a scope retains the identity of captured names.
    private sealed class Binding
    {
        public List<Binding> Sources { get; } = [];
        public List<Token> Uses { get; } = [];
        public bool Ambiguous { get; set; }
    }

    private List<Token> Bindings(List<Token> clause, Token selected, bool rename)
    {
        var positions = new Dictionary<int, Binding>();
        bool uncertain = false;

        // Equal names in separate alternatives are independent unless the
        // exported binding is actually read after the join.
        void Materialize(Binding group)
        {
            foreach (var input in group.Sources)
            {
                Materialize(input);
                group.Ambiguous |= input.Ambiguous;
                foreach (var t in input.Uses)
                {
                    positions[t.Start] = group;
                    group.Uses.Add(t);
                }
            }
            group.Sources.Clear();
        }

        void Variable(object pos, string name, Dictionary<string, Binding> scope)
        {
            if (name == "_") return;
            if (!scope.TryGetValue(name, out var group)) scope[name] = group = new Binding();
            Materialize(group);
            int offset = SourceOffset(pos);
            int index = TokenAt(offset);
            if (index < 0 || Tokens[index].Kind != "variable" || Tokens[index].Text != name)
            {
                group.Ambiguous = true;

                return;
            }
            if (positions.TryGetValue(offset, out var old))
            {
                if (old != group) old.Ambiguous = group.Ambiguous = true;

                return;
            }
            positions[offset] = group;
            group.Uses.Add(Tokens[index]);
        }

        void Join(Dictionary<string, Binding> scope, List<Dictionary<string, Binding>> branches)
        {
            if (branches.Count == 0) return;
            foreach (var (name, first) in branches[0])
            {
                if (scope.ContainsKey(name) || branches.Any(b => !b.ContainsKey(name))) continue;
                var merged = new Binding();
                merged.Sources.AddRange(branches.Select(b => b[name]).Distinct());
                scope[name] = merged;
            }
        }

        void FreshPattern(object pattern, Dictionary<string, Binding> scope)
        {
            var names = new Dictionary<string, Binding>();
            Walk(pattern, names);
            foreach (var entry in names) scope[entry.Key] = entry.Value;
        }

        void Walk(object node, Dictionary<string, Binding> scope)
        {
            if (node is Link)
            {
                foreach (var child in Each(node)) Walk(child, scope);

                return;
            }
            if (node is not object[] term) return;
            switch (term)
            {
                case ["var", var pos, string name]:
                    Variable(pos, name, scope);
                    break;
                case ["match", _, var left, var right]:
                    Walk(right, scope);
                    Walk(left, scope);
                    break;
                case ["case", _, var value, var alternatives]:
                    Walk(value, scope);
                    Branches(alternatives, scope);
                    break;
                case ["if" or "receive", _, var choices]:
                    Branches(choices, scope);
                    break;
                case ["receive", _, var clauses, var timeout, var after]:
                    Walk(timeout, scope);
                    Branches(clauses, scope, after);
                    break;
                case ["try", _, var body, var success, var failures, var cleanup]:
                    var local = new Dictionary<string, Binding>(scope);
                    Walk(body, local);
                    Branches(success, local);
                    Branches(failures, new(scope));
                    Walk(cleanup, new(scope));
                    break;
                case ["fun", _, object[] descriptor] when descriptor is ["clauses", var funClauses]:
                    foreach (var fn in Each(funClauses).OfType<object[]>())
                    {
                        var nested = new Dictionary<string, Binding>(scope);
                        FreshPattern(fn[2], nested);
                        Walk(fn[3], nested);
                        Walk(fn[4], nested);
                    }
                    break;
                case ["lc" or "bc" or "mc", _, var output, var qualifiers]:
                    var inner = new Dictionary<string, Binding>(scope);
                    foreach (var q in Each(qualifiers))
                    {
                        if (q is object[] generator && generator is ["generate" or "generate_strict" or "b_generate" or
                            "b_generate_strict" or "m_generate" or "m_generate_strict", _, var pattern, var input])
                        {
                            Walk(input, inner);
                            FreshPattern(pattern, inner);
                        }
                        else Walk(q, inner);
                    }
                    Walk(output, inner);
                    break;
                case ["named_fun" or "maybe" or "zip" or "pin" or "bin_element" or "map_field_exact", ..]:
                    uncertain = true;
                    foreach (var item in term.Skip(2)) Walk(item, scope);
                    break;
                default:
                    foreach (var item in term.Skip(2)) Walk(item, scope);
                    break;
            }
        }

        void Branches(object clauses, Dictionary<string, Binding> scope, object? after = null)
        {
            var branches = new List<Dictionary<string, Binding>>();
            foreach (var item in Each(clauses))
            {
                var branch = new Dictionary<string, Binding>(scope);
                Walk(item, branch);
                branches.Add(branch);
            }
            if (after != null)
            {
                var branch = new Dictionary<string, Binding>(scope);
                Walk(after, branch);
                branches.Add(branch);
            }
            Join(scope, branches);
        }

        foreach (var fn in functions)
            foreach (var part in Each(fn[4]).OfType<object[]>())
                if (SourceOffset(part[1]) == clause[0].Start) Walk(part, []);

        var binding = positions.GetValueOrDefault(selected.Start);
        if (rename && (!parsed || incomplete || uncertain || binding == null || binding.Ambiguous ||
            clause.Any(t => t.Text == "?") || clause.Any(t => t.Kind == "variable" && t.Text == selected.Text && !positions.ContainsKey(t.Start))))
            throw new ArgumentException("Cannot safely resolve every binding in this clause.");

        return binding?.Uses ?? [];
    }
}

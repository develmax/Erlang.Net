using System.Numerics;
using Erlang;
using Erlang.Compiler;
using Id = (string Module, string Name, int Arity);

/// <summary>Find static callees from compile.erl and the dynamic targets used by the source transforms.</summary>
internal sealed class PassClosure
{
    private static readonly HashSet<string> ModulePasses = new HashSet<string>(StringComparer.Ordinal)
    {
        "erl_expand_records",
        "v3_core",
        "sys_core_inline",
        "sys_core_fold",
        "sys_core_alias",
        "sys_core_bsm",
        "beam_core_to_ssa",
        "beam_ssa_bool",
        "beam_ssa_share",
        "beam_ssa_recv",
        "beam_ssa_bsm",
        "beam_ssa_opt",
        "beam_ssa_throw",
        "beam_ssa_pre_codegen",
        "beam_ssa_codegen",
        "beam_a",
        "beam_block",
        "beam_jump",
        "beam_clean",
        "beam_trim",
        "beam_flatten",
        "beam_z"
    };
    private readonly Dictionary<string, ModuleDefinition> modules;
    private readonly Dictionary<Id, FunctionDefinition> definitions;
    private readonly Queue<Id> work = new();
    private readonly HashSet<Id> reachable = new();

    internal PassClosure(IReadOnlyList<ModuleDefinition> inputs)
    {
        modules = inputs.ToDictionary(m => m.Name, StringComparer.Ordinal);
        definitions = inputs.SelectMany(m => m.DeclaredFunctions.Select(f => (Id: (m.Name, f.Name, f.Arity), Function: f))).ToDictionary(item => item.Id, item => item.Function);
    }

    internal string Resolve(
        ModuleDefinition caller,
        string? owner,
        string name,
        int arity
    )
    {
        if (owner is not null)
        {
            return owner;
        }

        if (definitions.ContainsKey((caller.Name, name, arity)))
        {
            return caller.Name;
        }

        return caller.CallBindings.Imports.FirstOrDefault(i => i.Name == name && i.Arity == arity).Module ?? "erlang";
    }

    private void Root(string module, string name, int arity)
    {
        if (!definitions.ContainsKey((module, name, arity)))
        {
            throw new InvalidDataException(PassGenerationDiagnostics.Missing(module, name, arity));
        }

        Schedule((module, name, arity));
    }

    private void Schedule(Id key)
    {
        if (definitions.ContainsKey(key) && reachable.Add(key))
        {
            work.Enqueue(key);
        }
    }

    // A variable tail leaves the arity open. An improper literal cannot
    // be used as an argument vector for any export.
    private static BigInteger? ArgumentCount(Expr arguments)
    {
        int count = 0;
        while (arguments is Expr.List list)
        {
            count += list.Items.Count;
            if (list.Tail is null)
            {
                return count;
            }

            arguments = list.Tail;
        }

        if (arguments is not Expr.Literal literal)
        {
            return null;
        }

        Term tail = literal.Value;
        while (tail is Cons link)
        {
            count++;
            tail = link.Tail;
        }

        return tail is Nil ? count : -1;
    }

    // An apply/3 with a literal module can reach any exported function
    // compatible with the information available at this call site.
    private void ScheduleExports(
        string owner,
        Expr method,
        string operation,
        Expr arguments
    )
    {
        if (!modules.TryGetValue(owner, out var target))
        {
            return;
        }

        BigInteger? arity = (operation, arguments) switch
        {
            ("make_fun", Expr.Literal { Value: Integer number }) => number.Value,
            ("apply", _) => ArgumentCount(arguments),
            _ => null
        };

        foreach (var export in target.DeclaredExports)
        {
            if (method is Expr.Literal { Value: Atom function } && function.Name != export.Name)
            {
                continue;
            }

            if (arity.HasValue && arity.Value != export.Arity)
            {
                continue;
            }

            Schedule((owner, export.Name, export.Arity));
        }
    }

    internal HashSet<Id> Collect()
    {
        foreach (string module in ModulePasses)
        {
            Root(module, "module", 2);
        }

        foreach (string directive in new[]
        {
            "preprocess_asm_forms",
            "compile_options",
            "expand_opts",
            "clean_parse_transforms",
            "transforms",
            "any_obsolete_option"
        })
        {
            Root("compile", directive, 1);
        }

        Root("sys_coverage", "module", 2);
        Root("sys_coverage", "beam_debug_info", 1);
        Root("compile", "get_core_transforms", 1);
        Root("erl_lint", "module", 3);
        Root("beam_doc", "main", 4);
        Root("filename", "dirname", 1);
        Root("filename", "basename", 1);
        Root("epp", "parse_file", 2);
        Root("erl_scan", "tokens", 4);
        Root("erl_features", "init_parse_state", 2);
        Root("compile", "with_columns", 1);
        Root("compile", "strip_columns", 1);
        Root("compile", "pre_defs", 1);
        Root("compile", "inc_paths", 1);
        Root("beam_validator", "validate", 2);
        Root("beam_asm", "module", 4);
        foreach (ModuleDefinition module in modules.Values)
        {
            foreach (var export in module.DeclaredExports)
            {
                if (export is ("parse_transform" or "core_transform", 2) or ("parse_transform_info", 0))
                {
                    Root(module.Name, export.Name, export.Arity);
                }
            }
        }

        return Trace();
    }

    internal HashSet<Id> Trace(params Id[] entries)
    {
        foreach (var entry in entries)
        {
            Root(entry.Module, entry.Name, entry.Arity);
        }

        while (work.TryDequeue(out var key))
        {
            var module = modules[key.Module];
            var expressions = LocalFunctionEntries.ClauseExpressions(definitions[key].Clauses);
            foreach (var node in expressions.SelectMany(LocalFunctionEntries.Walk))
            {
                switch (node)
                {
                    case Expr.Call call:
                        int count = call.Arguments.Count;
                        string owner = Resolve(
                            module,
                            call.Module,
                            call.Function,
                            count
                        );
                        Schedule((owner, call.Function, count));
                        if (owner == "erlang" && call.Function is "make_fun" or "apply"
                            && call.Arguments is [Expr.Literal { Value: Atom target }, var method, var arguments])
                        {
                            ScheduleExports(
                                target.Name,
                                method,
                                call.Function,
                                arguments
                            );
                        }

                        break;
                    case Expr.FunctionReference reference:
                        Schedule((Resolve(
                            module,
                            null,
                            reference.Name,
                            reference.Arity
                        ), reference.Name, reference.Arity));
                        break;
                }
            }
        }

        return reachable;
    }
}

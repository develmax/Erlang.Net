namespace Erlang.Compiler;

internal static class SourceReturnSafety
{
    internal static bool Allows(ModuleDefinition module, string function, int arity)
    {
        if (module.DeclaredNifs?.Contains((function, arity)) == true)
        {
            return false;
        }

        return !module.Functions.SelectMany(value => LocalFunctionEntries.ClauseExpressions(value.Clauses)).SelectMany(Walk)
            .Any(MayLoadNif);
    }

    private static bool MayLoadNif(Expr expression)
    {
        Expr.Call? call = expression switch
        {
            Expr.Call { Module: null or ErlangModuleNames.Module, Function: ErlangBasicBifNames.Apply } apply =>
                StaticApplySyntax.Lower(apply, ErlangModuleNames.Module),
            Expr.Apply apply => StaticApplySyntax.LowerLoadNif(apply),
            Expr.Call direct => direct,
            _ => null
        };

        return call is
        {
            Module: null or ErlangModuleNames.Module,
            Function: SourceLoadNifNames.Function,
            Arguments.Count: SourceLoadNifNames.Arity
        };
    }

    internal static bool HasNativeOverrides(ModuleDefinition module, ProcessContext context)
    {
        var image = context.ExecutingSourceImage(module) ?? context.Runtime.Modules.SourceImage(module.Name, module);

        return image is not null && NifImageBindingStore.TryGetValue(image, out _);
    }

    private static IEnumerable<Expr> Walk(Expr expression)
    {
        yield return expression;
        foreach (var child in LocalFunctionEntries.Children(expression))
        {
            foreach (var nested in Walk(child))
            {
                yield return nested;
            }
        }
    }
}

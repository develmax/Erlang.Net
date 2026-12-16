using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static Atom[]? ReadExactAtomSet(Expr expression, string name)
        {
            var set = new SortedSet<Atom>(AtomDispatchOrder);

            return Add(expression) && set.Count > 1 ? set.ToArray() : null;

            bool Add(Expr guard) =>
                guard is Expr.Binary { Operator: ErlangOperators.OrElse } pair ? Add(pair.Left) && Add(pair.Right)
                    : guard is Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual, Left: Expr.Variable tested, Right: Expr.Literal { Value: Atom atom }
                    } && tested.Name == name && set.Add(atom);
        }

        private bool TryEmitCompoundModuleReceivers(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                var entry,
                {
                    Patterns: [Erlang.Pattern.Variable m, AliasPattern mapped, Erlang.Pattern.Variable extra, ..],
                    Guard: { } mapGuard, Body: var mapBody
                } mapRow,
                {
                    Patterns: [Erlang.Pattern.Variable t, AliasPattern pair, AliasPattern argument, ..], Guard: { } tupleGuard,
                    Body: Expr.If
                    {
                        Clauses: [
                        {
                            Patterns.Count: 0, Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual, Left: Expr.Variable test, Right: Expr.Literal value
                            }, Body: var direct
                        },
                        { Patterns.Count: 0, Guard: { } other, Body: var rejected },
                        { Patterns.Count: 0, Guard: { } fallback, Body: var forwarded }]
                    } decision
                } tupleRow,
                { Guard: { } tailGuard, Body: Expr.Call tail } final]
                || ReadModuleHead(entry) is not { } head || !HasUnconditionalParameters(final)
                || ReadEntryTypeGuard(final, tailGuard) is not (IsPort, 0) || !HasOrdinaryClosedTryTarget(tail)
                || !TryReadPatternAlias(mapped, out var mapBinding, out var mapShape)
                || mapShape is not MapPattern map || ReadAtomMapFields(map) is not [{ Key: var key, Variable: var family }]
                || SplitModuleConditions(mapGuard).ToArray() is not [var left, var alternatives, var right]
                || !IsDirectStateBif(left, AutoImportNames.IsPort, m.Name)
                || ReadExactAtomSet(alternatives, family.Name) is not { } tags
                || ReadEntryTypeGuard(mapRow, right) is not { } constraint
                || !TryReadPatternAlias(pair, out var tupleBinding, out var tupleShape)
                || tupleShape is not Erlang.Pattern.Tuple tuple || !tuple.Items.All(IsEffectWildcard)
                || !TryReadPatternAlias(argument, out var a, out var second) || second is not Erlang.Pattern.Variable b
                || !IsDirectStateBif(tupleGuard, AutoImportNames.IsPort, t.Name)
                || mapRow.Patterns.Skip(3).Any(p => p is not Erlang.Pattern.Variable)
                || tupleRow.Patterns.Skip(3).Any(p => p is not Erlang.Pattern.Variable)
                || test.Name != b.Name && test.Name != a.Name || !TryFoldSourceConstant(rejected, out var constant))
            {
                return false;
            }

            Erlang.Pattern.Variable[] mappedInputs = [m, mapBinding, extra, .. mapRow.Patterns.Skip(3).Cast<Erlang.Pattern.Variable>()];
            Erlang.Pattern.Variable[] tupleInputs = [t, tupleBinding, a, .. tupleRow.Patterns.Skip(3).Cast<Erlang.Pattern.Variable>()];
            var parameters = final.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(parameters) || ReadEntryCall(tail, parameters.Select(p => p.Name).ToArray()) is not { } local
                || ReadSelectedModule(mapBody, mappedInputs, family) is not { } lookup
                || ReadModuleRelay(lookup, mappedInputs) is not { } selected
                || ReadSelectedModule(direct, tupleInputs, b) is not { } whenEqual
                || ReadModuleRelay(whenEqual, tupleInputs) is not { } accepted
                || ReadSelectedModule(forwarded, tupleInputs, b) is not { } whenForwarded)
            {
                return false;
            }

            // Both sides of the argument alias describe the same register.
            // Resolve tests and callback arguments against either name.
            var renamed = tupleInputs.ToArray();
            renamed[2] = b;
            var relay = ReadModuleRelay(whenForwarded, tupleInputs) ?? ReadModuleRelay(whenForwarded, renamed);
            var aliasA = tupleRow with { Patterns = tupleInputs };
            var aliasB = tupleRow with { Patterns = renamed };
            if (relay is null || (ReadEntryTypeGuard(aliasA, other) ?? ReadEntryTypeGuard(aliasB, other)) is not { } reject
                || (ReadEntryTypeGuard(aliasA, fallback) ?? ReadEntryTypeGuard(aliasB, fallback)) is not { } forward)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            EmitModuleHead(head, failure);
            // Tuple and map are disjoint. A failed port test cannot be
            // repaired by either remaining arm or the final guarded tail.
            int mapCase = Label();
            int next = Label();
            int invalid = Label();
            owner.Op(IsTuple, LabelTag, mapCase);
            owner.Operand(XRegisterTag, 1);
            owner.Op(TestArity, LabelTag, next);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, tuple.Items.Count);
            EmitModuleTests([(IsPort, 0)], failure);
            int check = Label();
            owner.Op(ExactEqualTest, LabelTag, check);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(value.Value);
            EmitModuleRelay(accepted);
            Mark(check);
            int remaining = Label();
            EmitModuleTests([reject], remaining);
            owner.EmitLiteralReturn(constant);
            Mark(remaining);
            EmitModuleTests([forward], invalid);
            EmitModuleRelay(relay);

            Mark(mapCase);
            EmitMapTypeTest(1, next);
            EmitKnownMapFields(
                XRegisterTag,
                1,
                next,
                (key, XRegisterTag, function.Arity)
            );
            EmitModuleTests([(IsPort, 0)], failure);
            int allowed = Label();
            EmitAtomMatrixSelection(function.Arity, next, tags.Select(atom => (atom, allowed)));
            Mark(allowed);
            EmitModuleTests([constraint], next);
            EmitModuleRelay(selected);

            Mark(next);
            EmitModuleTests([(IsPort, 0)], failure);
            EmitRegisterTailCall(local);
            Mark(invalid);
            if (decision.SourceLine != 0)
            {
                owner.EmitLine(new(decision.PreprocessorFile ?? location.File, decision.SourceLine));
            }

            owner.instructions.WriteByte(IfEnd);

            return true;
        }
    }
}

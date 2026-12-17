using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record NestedTagProbe(
            Expr.Case Choice,
            Expr.Call Call,
            Term Key,
            Term Position,
            Atom Outer,
            Atom Inner,
            Erlang.Pattern Value,
            Expr Found,
            Term Absent,
            Expr Fallback
        );

        private NestedTagProbe? ReadNestedTagProbe(Expr expression, Erlang.Pattern.Variable source)
        {
            if (expression is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Literal key, Expr.Literal position, Expr.Variable input] } call,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom outer },
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom inner }, var value] }]
                        }],
                        Body: var found
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom or Integer or Nil } missing], Body: var fallback }]
                } choice
                || source.Name != input.Name || !TryResolveOrdinaryCallTarget(call, out _))
                return null;

            return new(
                choice,
                call,
                key.Value,
                position.Value,
                outer,
                inner,
                value,
                found,
                missing.Value,
                fallback
            );
        }

        private BeamSourceLocation EmitNestedTagProbe(
            NestedTagProbe probe,
            BeamSourceLocation at,
            int alternate,
            int failure
        )
        {
            owner.EmitConstant(probe.Key, 0);
            at = EmitBranchCall(probe.Call, at);
            EmitProjectionTest(IsTuple, 0, alternate);
            EmitDetailRecordTest(
                0,
                2,
                probe.Outer,
                failure,
                TupleTypeBits
            );
            owner.EmitTuplePart(0, 1, 1);
            EmitDetailRecordTest(
                1,
                2,
                probe.Inner,
                failure
            );

            return at;
        }

        private void EmitMissingProbe(int alternate, NestedTagProbe probe, int failure)
        {
            Mark(alternate);
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(probe.Absent);
        }

        private bool TryEmitProjectedOptionEffects(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple tuple], Body: Expr.Sequence
                        {
                            Items: [
                    Expr.Call { Arguments: [Expr.Literal setting, Expr.Variable initial] } first,
                    Expr.Call { Arguments: [Expr.Literal option, Expr.Case { Value: Expr.Call { Arguments: [_, _, Expr.Variable select] } } choice] } store,
                    Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: Expr.Call { Arguments: [var a, var b] } make },
                    Expr.Call { Arguments: [Expr.Variable created, Expr.Variable collection] } fill,
                    Expr.Call { Arguments: [Expr.Literal resultKey, Expr.Variable retained] } publish, .., var last]
                        } block
                    }]
                || !IndependentVariables(tuple.Items, saved) || IsWildcard(saved) || saved.Name != created.Name || saved.Name != retained.Name
                || !new[] { first, store, make, fill, publish }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || !TryFoldSourceConstant(a, out var x) || !TryFoldSourceConstant(b, out var y) || !TryFoldSourceConstant(last, out var end))
                return false;

            var fields = tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray();
            int begin = Array.FindIndex(fields, field => field.Name == initial.Name && !IsWildcard(field));
            int options = Array.FindIndex(fields, field => field.Name == select.Name && !IsWildcard(field));
            int source = Array.FindIndex(fields, field => field.Name == collection.Name && !IsWildcard(field));
            if (begin < 0 || options < 0 || source < 0 || ReadNestedTagProbe(choice, fields[options]) is not { } probe
                || probe.Value is not Erlang.Pattern.Variable bound || IsWildcard(bound) || fields.Any(field => field.Name == bound.Name)
                || probe.Found is not Expr.Variable selected || selected.Name != bound.Name || !TryFoldSourceConstant(probe.Fallback, out var defaultValue))
                return false;

            var finish = new List<(Expr.Call Call, Term Left, Term Right)>();
            foreach (var step in block.Items.Skip(5).SkipLast(1))
            {
                if (step is not Expr.Call { Arguments: [var arg, var value] } action || !TryResolveOrdinaryCallTarget(action, out _)
                    || !TryFoldSourceConstant(arg, out var left) || !TryFoldSourceConstant(value, out var right))
                    return false;

                finish.Add((action, left, right));
            }

            int fallback = Label();
            int ready = Label();
            int bad = Label();
            EmitTupleArityGuard(0, fields.Length, failure);
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            owner.EmitTuplePart(0, begin, 1);
            owner.EmitConstant(setting.Value, 0);
            var at = EmitBranchCall(first, location);
            EmitSavedRecordField(0, options, 2);
            owner.EmitConstant(probe.Position, 1);
            at = EmitNestedTagProbe(
                probe,
                at,
                fallback,
                bad
            );
            owner.EmitTuplePart(1, 1, 1);
            owner.Op(Jump, LabelTag, ready);
            EmitMissingProbe(fallback, probe, bad);
            owner.EmitConstant(defaultValue, 1);
            Mark(ready);
            owner.EmitConstant(option.Value, 0);
            at = EmitBranchCall(store, at);
            at = EmitLiteralInvocation(make, [x, y], at);
            EmitSavedRecordField(0, source, 1);
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(fill, at);
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(1, 0);
            owner.EmitConstant(resultKey.Value, 0);
            at = EmitBranchCall(publish, at);
            foreach (var step in finish)
                at = EmitLiteralInvocation(step.Call, [step.Left, step.Right], at);

            owner.EmitConstant(end, 0);
            owner.EmitFrameReturn(0);
            EmitBooleanCaseFailure(bad, CaseSourceLocation(choice));

            return true;
        }
    }
}

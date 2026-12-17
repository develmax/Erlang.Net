using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record FilteredRecord(
            int Width,
            Atom Tag,
            Expr.Call Producer,
            Expr.RecordAccess Access,
            Expr.Binary Filter,
            Term Reject,
            Atom Empty,
            int Field
        );

        private FilteredRecord? ReadFilteredRecord(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [AliasPattern alias, Erlang.Pattern.Variable argument],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable record, Value: Expr.Call producer },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable output,
                            Value: Expr.Case
                            {
                                Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.SubtractList,
                                    Left: Expr.RecordAccess { Value: Expr.Variable source } access
                                } filter,
                                Clauses: [
                                { Guard: null, Patterns: [var empty], Body: Expr.Literal { Value: Atom absent } },
                                { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable identity }]
                            }
                        },
                        Expr.RecordUpdate
                        {
                            Value: Expr.Variable target, Fields: [{ Index: var field, Value: Expr.Variable value }]
                        } updated]
                    }
                }
                || !TryReadPatternAlias(alias, out var input, out var shape) || shape is not Erlang.Pattern.Tuple tuple
                || !HasTupleTag(tuple, out var tag) || !tuple.Items.Skip(1).All(IsEffectWildcard)
                || !DistinctBindings(
                    input,
                    argument,
                    record,
                    output,
                    other
                )
                || !MatchesVariables(producer.Arguments, argument, input) || !TryResolveOrdinaryCallTarget(producer, out var module)
                || !IsEmptyListPattern(empty) || other.Name != identity.Name || output.Name != value.Name
                || record.Name != source.Name || record.Name != target.Name
                || access.Name != updated.Name || access.Arity != updated.Arity
                || access.Index <= 0 || access.Index >= access.Arity || field <= 0 || field >= updated.Arity
                || !TryFoldSourceConstant(filter.Right, out var excluded) || excluded is not Cons)
            {
                return null;
            }

            var tail = excluded;
            while (tail is Cons cons)
            {
                tail = cons.Tail;
            }

            return tail is Nil ? new(
                tuple.Items.Count,
                tag,
                producer with { Module = module },
                access,
                filter,
                excluded,
                absent,
                field
            ) : null;
        }

        private bool TryEmitFilteredRecordRows(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses.Count < 2)
            {
                return false;
            }

            var rows = new SortedDictionary<int, FilteredRecord>();
            foreach (var clause in function.Clauses)
            {
                if (ReadFilteredRecord(clause) is not { } plan || !rows.TryAdd(plan.Width, plan))
                {
                    return false;
                }
            }

            int failure = owner.nextLabel - 2;
            var paths = rows.Values.Reverse().Select(row => (Row: row, Start: Label(), Join: Label())).ToArray();
            int[] invalid = paths.Select(_ => Label()).ToArray();
            owner.EmitTupleArityDispatch(failure, paths.Reverse().Select(path => (path.Row.Width, path.Start)).ToArray());
            for (int i = 0; i < paths.Length; i++)
            {
                var (row, start, join) = paths[i];
                Mark(start);
                owner.EmitTuplePart(0, 0, 2);
                owner.EmitAtomTest(2, row.Tag.Name, failure);
                EmitFrameAllocation(2, 1);
                EmitFrameInitialization(0, 1);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                var at = EmitBranchCall(row.Producer, location);
                SaveOutgoingX(0, 0);
                // This check dominates the update of the same saved value.
                // After subtraction the non-nil branch is a cons cell.
                owner.EmitRecordTest(
                    invalid[i],
                    XRegisterTag,
                    0,
                    Term.A(row.Access.Name),
                    row.Access.Arity
                );
                owner.EmitTuplePart(0, row.Access.Index, 0);
                owner.EmitConstant(row.Reject, 1);
                owner.EmitArithmeticLine(row.Filter.SourceLine, ref at);
                owner.Op(ExternalCall, BeamWire.UnsignedTag, 2);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, row.Filter.Operator, 2));
                owner.Op(IsNil, LabelTag, join);
                owner.EmitTypedRegister(0, ProperListTypeBits);
                owner.EmitConstant(row.Empty, 0);
                Mark(join);
                EmitOwnedRecordHeap(row.Access.Arity + 1, 1);
                EmitStackRecordUpdate(
                    row.Access.Arity,
                    0,
                    true,
                    (row.Field, XRegisterTag, 0, AtomTypeBits | ConsTypeBits)
                );
                owner.EmitFrameReturn(1);
            }

            for (int i = 0; i < paths.Length; i++)
            {
                var access = paths[i].Row.Access;
                EmitCheckedResultRecordFailure(invalid[i], new(access.PreprocessorFile ?? location.File, access.SourceLine));
            }

            return true;
        }
    }
}

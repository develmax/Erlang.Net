using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Check the list head before allocating any frame. Save the
        // unconsumed spine and the second field directly into their final
        // slots. Every failing entry test still sees the original arguments.
        private bool TryEmitProjectedPairCursor(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity is not (1 or 2)
                || function.Clauses is not [var row, ..] || row.Guard is not null
                || row.Patterns is not [
                    Erlang.Pattern.List
                {
                    Items: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable key]
                    }], Tail: Erlang.Pattern.Variable rest
                }, ..]
                || !DistinctBindings(input, key, rest))
            {
                return false;
            }

            var bindings = new HashSet<string>(StringComparer.Ordinal) { input.Name, key.Name, rest.Name };

            bool Fresh(Erlang.Pattern pattern) => IsWildcard(pattern)
                || pattern is Erlang.Pattern.Variable variable && bindings.Add(variable.Name);

            bool Recur(Expr.Call edge) => edge.Function == function.Name && HasOrdinaryClosedTryTarget(edge)
                && edge.Arguments.Count == function.Arity;

            void Enter(int empty)
            {
                int head = function.Arity;
                owner.EmitNonemptyList(0, empty);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    head,
                    XRegisterTag,
                    head + 1
                );
                owner.EmitTupleCheck(head, 2, failure);
                EmitFrameAllocation(head + 2, head + 1);
                SaveOutgoingX(head + 1, 1);
                if (head == 2)
                {
                    SaveOutgoingX(1, 2);
                }

                owner.EmitTuplePart(head, 0, 0);
                EmitSavedTupleField(
                    XRegisterTag,
                    head,
                    1,
                    0
                );
            }

            if (function.Arity == 1 && function.Clauses.Count == 1
                && row.Body is Expr.Case { Value: Expr.Call test } boolean
                && MatchesVariables(test.Arguments, input) && BindColumnCall(ref test)
                && ReadBooleanBranches(boolean, out var yes, out var no)
                && yes is Expr.Variable selected && selected.Name == key.Name
                && no is Expr.Call next && Recur(next) && MatchesVariables(next.Arguments, rest))
            {
                int found = Label();
                int advance = Label();
                int invalid = Label();
                Enter(failure);
                var at = EmitBranchCall(test, location);
                EmitBooleanSelector(found, advance, invalid);
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(2);
                Mark(advance);
                ReloadOutgoingY(1, 0);
                EmitProtectedProjectionTail(next, 2, at);
                Mark(invalid);
                owner.EmitArithmeticLine(boolean.SourceLine, ref at);
                owner.Op(CaseEnd, XRegisterTag, 0);

                return true;
            }

            if (function.Arity != 2 || row.Patterns[1] is not Erlang.Pattern.Variable acc || IsWildcard(acc) || !Fresh(acc)
                || function.Clauses is not [_,
                {
                    Guard: null, Patterns: [var nil, Erlang.Pattern.Variable final], Body: Expr.Call finish
                }]
                || !IsEmptyListPattern(nil) || IsWildcard(final) || !MatchesVariables(finish.Arguments, final)
                || !BindColumnCall(ref finish)
                || row.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable tmp, Value: Expr.Call read },
                        Expr.Case
                    {
                        Value: Expr.Call convert, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                            Erlang.Pattern.Literal { Value: Atom tag },
                                            Erlang.Pattern.List
                                {
                                    Items: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Variable comparison, ..]
                                    } record], Tail: null
                                }, ..]
                            } outer],
                            Body: Expr.Call
                            {
                                Arguments: [
                                            Expr.Variable tail,
                                            Expr.List { Items: [Expr.Variable field], Tail: Expr.Variable previous }]
                            } recur
                        },
                        { Guard: null, Patterns: [var ignored], Body: var other }]
                    }]
                }
                || IsWildcard(tmp) || !Fresh(tmp) || !MatchesVariables(read.Arguments, input)
                || !MatchesVariables(convert.Arguments, tmp) || !BindColumnCall(ref read) || !BindColumnCall(ref convert)
                || !Recur(recur) || tail.Name != rest.Name || previous.Name != acc.Name || comparison.Name != key.Name
                || field.Name == VariableScopeNames.Wildcard || !Fresh(ignored) || !TryFoldSourceConstant(other, out var error))
            {
                return false;
            }

            // The catch-all is a different lexical arm. Only the repeated
            // key in the successful row is allowed to constrain a field.
            if (ignored is Erlang.Pattern.Variable ignoredName)
            {
                bindings.Remove(ignoredName.Name);
            }

            if (!record.Items.Skip(1).All(Fresh) || !outer.Items.Skip(2).All(Fresh))
            {
                return false;
            }

            int column = Array.FindIndex(record.Items.ToArray(), 1,
                item => item is Erlang.Pattern.Variable name && name.Name == field.Name);
            if (column < 1)
            {
                return false;
            }

            int miss = Label();
            int end = Label();
            Enter(end);
            var line = EmitBranchCall(read, location);
            line = EmitBranchCall(convert, line);
            EmitDetailRecordTest(
                0,
                outer.Items.Count,
                tag,
                miss
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitNonemptyList(0, miss);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitTupleCheck(1, record.Items.Count, miss);
            owner.EmitNilTest(XRegisterTag, 0, miss);
            owner.EmitTuplePart(1, 0, 0);
            owner.Op(ExactEqualTest, LabelTag, miss);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            EmitOwnedRecordHeap(ConsHeapWords, 2);
            owner.EmitTuplePart(1, column, 0);
            EmitFormatCons(
                XRegisterTag,
                0,
                YRegisterTag,
                2,
                1
            );
            ReloadOutgoingY(1, 0);
            EmitProtectedProjectionTail(recur, 3, line);
            Mark(miss);
            owner.EmitConstant(error, 0);
            owner.EmitFrameReturn(3);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.MoveToX0(XRegisterTag, 1);
            EmitPreparedTail(finish, location);

            return true;
        }
    }
}

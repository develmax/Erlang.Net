using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitColumnSeed(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple tuple], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.Call
                    {
                        DynamicRemote: false,
                        Arguments: [Expr.Variable rest, Expr.List { Tail: null, Items: [Expr.Variable value] }, ..]
                    } start
                },
                { Guard: null, Patterns: [var empty], Body: var nil }
                ] || !IsEmptyListPattern(empty) || !IsNilExpression(nil)
                || tuple.Items.Count < 3 || tuple.Items.Count + 1 >= FirstReservedXRegister
                || tail.Name != rest.Name || tuple.Items.Any(item => item is not Erlang.Pattern.Variable)
                || !TryResolveOrdinaryCallTarget(start, out var module))
            {
                return false;
            }

            var fields = tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([tail, .. fields]) || fields[^1].Name != value.Name
                || !MatchesVariables(start.Arguments.Skip(2).ToArray(), fields[..^1]))
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int done = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            EmitTupleArityGuard(1, fields.Length, failure);
            EmitOwnedRecordHeap(ConsHeapWords, 3);
            // The list test and arity guard dominate all projections. Build
            // the singleton in the retired input, then reuse the tuple's X1
            // for its last projected scalar and resolve the resulting cycle.
            owner.EmitTuplePart(1, fields.Length - 1, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            var moves = new List<(int Destination, int Source)> { (0, 2), (1, 0) };
            for (int i = 0; i < fields.Length - 1; i++)
            {
                int source = i == fields.Length - 2 ? 1 : i + 3;
                owner.EmitTuplePart(1, i, source);
                moves.Add((i + 2, source));
            }

            owner.EmitOrderedTailMoves(moves, []);
            EmitRegisterTailTarget(start with { Module = module }, start.Arguments.Count);
            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitGroupedColumns(FunctionDefinition function)
        {
            int width = function.Arity;
            if (!CanEmitClosedTryTuple(function) || width < 4 || width * 2 >= FirstReservedXRegister
                || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple tuple], Tail: Erlang.Pattern.Variable tail }, Erlang.Pattern.Variable accumulated, ..],
                    Body: Expr.If
                    {
                        Clauses: [
                        { Guard: { } condition, Body: Expr.Call more },
                        {
                            Guard: { } otherwise,
                            Body: Expr.List { Items: [Expr.Tuple finished], Tail: Expr.Call restart }
                        }]
                    }
                } row,
                {
                    Guard: null, Patterns: [var empty, ..],
                    Body: Expr.List { Items: [Expr.Tuple final], Tail: null }
                } last
                ]
                || tuple.Items.Count != width - 1 || tuple.Items.Any(field => field is not Erlang.Pattern.Variable)
                || row.Patterns.Skip(1).Concat(last.Patterns.Skip(1)).Any(field => field is not Erlang.Pattern.Variable)
                || !IsEmptyListPattern(empty) || !MatchesTruth(otherwise)
                || !entries.TryGetValue((function.Name, width), out int entry))
            {
                return false;
            }

            var fields = tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray();
            var old = row.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
            var end = last.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([tail, .. fields, .. old]) || !DistinctBindings(end)
                || !MatchesVariables(finished.Items, [.. old.Skip(1), old[0]])
                || !MatchesVariables(final.Items, [.. end.Skip(1), end[0]])
                || !Continuation(more, true) || !Continuation(restart, false))
            {
                return false;
            }

            int live = width + fields.Length;
            int cursor = width + 1;
            var columns = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < fields.Length; i++)
            {
                columns.Add(old[i].Name, i + 1);
                columns.Add(fields[i].Name, i == 0 ? 0 : i == fields.Length - 1 ? width : cursor + i);
            }

            var tests = new List<Action<int>>();
            foreach (var guard in PredicateConjuncts(condition))
            {
                if (guard is not Expr.Binary { Operator: ErlangOperators.ExactEqual } equal
                    || !ReadOperand(equal.Left, out int lhs) || !ReadOperand(equal.Right, out int rhs)
                    || lhs == live && rhs == live)
                {
                    return false;
                }

                tests.Add(label =>
                {
                    owner.Op(ExactEqualTest, LabelTag, label);
                    Operand(lhs);
                    Operand(rhs);
                });
            }

            int failure = owner.nextLabel - 2;
            int changed = Label();
            int done = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                width,
                XRegisterTag,
                cursor
            );
            EmitTupleArityGuard(width, fields.Length, failure);
            for (int i = 0; i < fields.Length; i++)
            {
                owner.EmitTuplePart(width, i, columns[fields[i].Name]);
            }

            foreach (var test in tests)
            {
                test(changed);
            }

            EmitOwnedRecordHeap(ConsHeapWords, live);
            Step(true);
            EmitTailLocal(entry, width, null);

            // No frame for the continuing group. Save the old accumulator
            // only on the edge that must prepend it after a recursive call.
            Mark(changed);
            int frame = width - 1;
            EmitFrameAllocation(live, frame, ConsHeapWords);
            for (int i = width - 1; i > 0; i--)
            {
                SaveOutgoingX(i, frame - i);
            }

            Step(false);
            owner.EmitCallLine(restart, location);
            owner.EmitFieldCall(width, entry);
            ConsResult(true);
            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            ConsResult(false);

            return true;

            bool Continuation(Expr.Call call, bool keep)
            {
                if (call.Module is not null || call.DynamicRemote || call.Function != function.Name
                    || call.Arguments is not [Expr.Variable next, Expr.List { Items: [Expr.Variable element] } list, ..]
                    || next.Name != tail.Name || element.Name != fields[^1].Name
                    || !MatchesVariables(call.Arguments.Skip(2).ToArray(), fields[..^1]))
                {
                    return false;
                }

                return keep ? list.Tail is Expr.Variable saved && saved.Name == accumulated.Name : list.Tail is null;
            }

            bool ReadOperand(Expr term, out int source)
            {
                if (term is Expr.Variable variable)
                {
                    return columns.TryGetValue(variable.Name, out source);
                }

                source = live;
                if (term is not Expr.Binary
                    {
                        Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                        Left: Expr.Variable value, Right: Expr.Literal { Value: Integer constant }
                    } operation || !columns.TryGetValue(value.Name, out int register))
                {
                    return false;
                }

                tests.Add(label =>
                {
                    owner.Op(GcBifTwo, LabelTag, label);
                    owner.Operand(BeamWire.UnsignedTag, live);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, operation.Operator, 2));
                    owner.Operand(XRegisterTag, register);
                    owner.LiteralOperand(constant);
                    owner.Operand(XRegisterTag, live);
                });

                return true;
            }

            void Operand(int register)
            {
                if (register == live)
                {
                    owner.EmitTypedRegister(register, NumberTypeBits);
                }
                else
                {
                    owner.Operand(XRegisterTag, register);
                }
            }

            void Step(bool keep)
            {
                EmitBranchCons(() => owner.Operand(XRegisterTag, width), keep ? 1 : null, 1);
                var moves = new List<(int Destination, int Source)> { (0, cursor) };
                for (int i = 0; i < fields.Length - 1; i++)
                {
                    moves.Add((i + 2, columns[fields[i].Name]));
                }

                owner.EmitOrderedTailMoves(moves, []);
            }

            void ConsResult(bool saved)
            {
                int scratch = saved ? 1 : 0;
                EmitOwnedRecordHeap(width + ConsHeapWords, saved ? 1 : width);
                owner.EmitTupleHeader(XRegisterTag, frame, scratch);
                for (int i = 0; i < frame; i++)
                {
                    int input = i + 1 == frame ? 1 : i + 2;
                    owner.Operand(saved ? YRegisterTag : XRegisterTag, saved ? frame - input : input);
                }

                EmitBranchCons(() => owner.Operand(XRegisterTag, scratch), saved ? 0 : null, 0);
                if (saved)
                {
                    owner.EmitFrameReturn(frame);
                }
                else
                {
                    owner.instructions.WriteByte(Return);
                }
            }
        }
    }
}

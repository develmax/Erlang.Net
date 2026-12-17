using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RecordApplyTarget(Expr.RecordAccess Access, Atom Method, Expr[] Arguments);

        private RecordApplyTarget? ReadRecordApplyTarget(Expr.Call apply, string input)
        {
            if (!IsApplyBif(apply) || apply.Arguments is not [
                Expr.RecordAccess { Value: Expr.Variable handle } access,
                Expr.Literal { Value: Atom method }, Expr.List list
            ] || handle.Name != input || access.Index <= 0 || access.Index >= access.Arity)
            {
                return null;
            }

            var items = new List<Expr>();
            Expr? cursor = list;
            while (cursor is Expr.List segment)
            {
                items.AddRange(segment.Items);
                cursor = segment.Tail;
            }

            if (cursor is not null && !IsNilExpression(cursor) || items.Count == 0
                || items[0] is not Expr.Variable receiver || receiver.Name != input)
            {
                return null;
            }

            return new(access, method, items.Skip(1).ToArray());
        }

        private bool TryEmitMeasuredProjections(FunctionDefinition function, int failure)
        {
            return CanEmitClosedTryTuple(function) && (TryEmitMeasuredRecordApply(function) || TryEmitBoundedSizeFold(function, failure));
        }

        private bool TryEmitMeasuredRecordApply(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable record],
                    Body: Expr.Case
                    {
                        Value: Expr.Call measure, Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Variable size],
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.Greater, Left: Expr.Variable tested, Right: Expr.Literal { Value: Integer limit }
                            },
                            Body: Expr.Call apply
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer number }], Body: Expr.Literal done }
                        ]
                    } choice
                }
            ] || !DistinctBindings(input, record, size) || tested.Name != size.Name || !MatchesVariables(measure.Arguments, input)
                || !TryResolveOrdinaryCallTarget(measure, out var module) || limit.Value < long.MinValue || limit.Value > long.MaxValue
                || ReadRecordApplyTarget(apply, record.Name) is not { Arguments: [Expr.Call produce] } target
                || !MatchesVariables(produce.Arguments, input, size) || !TryResolveOrdinaryCallTarget(produce, out var producer))
            {
                return false;
            }

            int small = Label();
            int bad = Label();
            int invalid = Label();
            EmitBranchFrame(2, 0);
            var at = EmitBranchCall(measure with { Module = module }, location);
            owner.Op(IsLess, LabelTag, small);
            owner.LiteralOperand(limit);
            owner.Operand(XRegisterTag, 0);
            owner.EmitRecordTest(
                bad,
                YRegisterTag,
                0,
                Term.A(target.Access.Name),
                target.Access.Arity
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            at = EmitBranchCall(produce with { Module = producer }, at);
            EmitSavedRecordField(0, target.Access.Index, 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(target.Method, 3);
            ReloadOutgoingY(0, 0);
            owner.EmitCallLine(apply, at);
            owner.Op(TailDynamicApply, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 1);

            Mark(small);
            owner.Op(ExactEqualTest, LabelTag, invalid);
            owner.EmitTypedRegister(0, NumberTypeBits, upper: (long)limit.Value);
            owner.LiteralOperand(number);
            owner.EmitConstant(done.Value, 0);
            owner.EmitFrameReturn(2);
            Mark(bad);
            if (target.Access.SourceLine > 0 && target.Access.SourceLine != at.Line)
            {
                owner.EmitLine(new BeamSourceLocation(target.Access.PreprocessorFile ?? location.File, target.Access.SourceLine));
            }
            owner.Op(BadRecord, YRegisterTag, 0);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;
        }

        private bool TryEmitBoundedSizeFold(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable, Erlang.Pattern.Variable limit, Erlang.Pattern.Variable count],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable left, Right: Expr.Variable right
                    },
                    Body: Expr.Literal stop
                } guard,
                { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b], Body: Expr.Literal empty },
                {
                    Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable boundary, Erlang.Pattern.Variable total
                    ],
                    Guard: { } check,
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments: [
                            Expr.Variable rest, Expr.Variable same,
                            Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable previous, Right: Expr.Call size }
                        ]
                    } recur
                }
            ]
                || !HasUnconditionalParameters(guard) || !DistinctBindings(limit, count)
                || left.Name != count.Name || right.Name != limit.Name || !IsEmptyListPattern(nil)
                || !IsWildcard(a) && a.Name == b.Name || !DistinctBindings(
                    head,
                    tail,
                    boundary,
                    total
                )
                || !IsDirectStateBif(check, AutoImportNames.IsBinary, head.Name)
                || !IsDirectStateBif(size, AutoImportNames.ByteSize, head.Name)
                || tail.Name != rest.Name || same.Name != boundary.Name || previous.Name != total.Name || recur.Function != function.Name
                || !HasAccumulatedNumber(function, 1))
            {
                return false;
            }

            // Every external seed must be a non-negative integer. The back edge adds a byte count.
            bool seed = false;
            if (!HasOnlyLocalCalls(
                function,
                3,
                (caller, call) =>
                {
                    if (ReferenceEquals(call, recur))
                    {
                        return true;
                    }
                    if (call.Arguments[2] is not Expr.Literal { Value: Integer start } || start.Value.Sign < 0)
                    {
                        return false;
                    }
                    seed = true;

                    return true;
                }
            ) || !seed)
            {
                return false;
            }

            int advance = Label();
            int done = Label();
            owner.Op(IsGreaterOrEqual, LabelTag, advance);
            owner.EmitTypedRegister(2, IntegerTypeBits, lower: 0);
            owner.EmitTypedRegister(1, NumberTypeBits);
            owner.EmitLiteralReturn(stop.Value);
            Mark(advance);
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                4
            );
            owner.Op(IsBinary, LabelTag, failure);
            owner.Operand(XRegisterTag, 3);
            EmitStateByteSize(
                size,
                3,
                5,
                0
            );
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 5);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Plus, 2));
            owner.EmitTypedRegister(2, IntegerTypeBits, lower: 0);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                0,
                MaximumBitSize
            );
            owner.Operand(XRegisterTag, 2);
            owner.MoveToX0(XRegisterTag, 4);
            EmitRegisterTailTarget(recur, 3, location);
            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.EmitLiteralReturn(empty.Value);

            return true;
        }
    }
}

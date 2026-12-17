using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // After a tagged lookup retain the entire carrier across a second
        // call. Sink the projection to its use after checking the record.
        private bool TryEmitDeferredLookupFields(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable first, ..] args,
                    Body: Expr.Case
                    {
                        Value: Expr.Call read, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                            Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable value]
                            }], Body: var success
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: var alternate }
                    ]
                    } decision
                }]
                || !IndependentVariables(args, value) || IsWildcard(value) || args.Any(IsWildcard)
                || !MatchesVariables(read.Arguments, args.Cast<Erlang.Pattern.Variable>().ToArray())
                || !BindColumnCall(ref read) || !TryFoldSourceConstant(alternate, out var result))
            {
                return false;
            }

            Action<int> project;
            Expr.RecordAccess? checkedAccess = null;
            int slots;
            if (success is Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: Expr.Call query },
                    Expr.Call { Arguments: [Expr.Variable carried, Expr.RecordAccess { Value: Expr.Variable record } access] } finish
                ]
                } && !IsWildcard(binding) && binding.Name != value.Name && binding.Name == record.Name
                && !args.OfType<Erlang.Pattern.Variable>().Any(input => input.Name == binding.Name)
                && carried.Name == value.Name && MatchesVariables(query.Arguments, first)
                && BindColumnCall(ref query) && TryResolveOrdinaryCallTarget(finish, out var finishModule))
            {
                slots = 2;
                checkedAccess = access;
                project = invalid =>
                {
                    Load(1);
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        1
                    );
                    EmitRangeTrim(1, 1);
                    var at = EmitBranchCall(query, CallLocation(read, location));
                    owner.EmitRecordTest(
                        invalid,
                        XRegisterTag,
                        0,
                        Term.A(access.Name),
                        access.Arity
                    );
                    owner.EmitTuplePart(0, access.Index, 1);
                    owner.Op(GetTupleElement, YRegisterTag, 0);
                    owner.Operand(BeamWire.UnsignedTag, 1);
                    owner.Operand(XRegisterTag, 0);
                    EmitPreparedFrameTail(new EntryCall(
                        finish,
                        finishModule,
                        [],
                        []
                    ), at, 1);
                };
            }
            else if (success is Expr.Call { Arguments: [Expr.Tuple { Items: [Expr.Variable left, Expr.Variable right] }] } call
                && left.Name == first.Name && right.Name == value.Name && TryResolveOrdinaryCallTarget(call, out var module))
            {
                slots = 1;
                project = _ =>
                {
                    EmitOwnedRecordHeap(3, 1);
                    owner.EmitTuplePart(0, 1, 0);
                    owner.EmitTupleHeader(XRegisterTag, 2, 0);
                    owner.Operand(YRegisterTag, 0);
                    owner.Operand(XRegisterTag, 0);
                    EmitPreparedFrameTail(new EntryCall(
                        call,
                        module,
                        [],
                        []
                    ), CallLocation(read, location), 1);
                };
            }
            else
            {
                return false;
            }

            int scalar = Label();
            int invalid = checkedAccess is null ? 0 : Label();
            int reject = Label();
            EmitFrameAllocation(function.Arity, slots);
            if (checkedAccess is not null)
            {
                EmitFrameInitialization(0, 1);
            }

            SaveOutgoingX(0, slots - 1);
            EmitBranchCall(read, location);
            if (checkedAccess is not null)
            {
                SaveOutgoingX(0, 0);
            }

            EmitProjectionTest(IsTuple, 0, scalar);
            EmitProvenTupleTag(
                0,
                key,
                2,
                reject
            );
            project(invalid);
            Mark(scalar);
            EmitColumnComparison(0, missing, reject);
            if (!missing.Equals(result))
            {
                owner.EmitConstant(result, 0);
            }

            owner.EmitFrameReturn(slots);
            if (checkedAccess is not null)
            {
                EmitColumnRecordFailure(
                    invalid,
                    checkedAccess,
                    XRegisterTag,
                    0
                );
            }

            EmitBinaryCaseFailure(decision, reject, 0);

            return true;
        }

        // The read consumes the constructed pair. Keep its first input only
        // when the threshold arm uses it again; the result stays in X0.
        private bool TryEmitKeyedCallResult(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable first, ..] args,
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Arguments: [
                        Expr.Tuple { Items: [Expr.Literal kind, Expr.Variable input] }, ..]
                        } read,
                        Clauses: [var hit, var miss]
                    }
                }]
                || IsWildcard(first) || first.Name != input.Name || !IndependentVariables(args)
                || !MatchesVariables(read.Arguments.Skip(1).ToArray(), args.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray())
                || !TryResolveOrdinaryCallTarget(read, out var module))
            {
                return false;
            }

            if (hit is
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple row], Tail: null }],
                    Body: Expr.Tuple { Items: [Expr.Literal result, Expr.Variable used] }
                }
                && miss is { Guard: null, Patterns: [var discard] } && IsWildcard(discard)
                && TryFoldSourceConstant(miss.Body, out var fallback)
                && IndependentVariables(row.Items, args.Cast<Erlang.Pattern.Variable>().ToArray()))
            {
                int field = row.Items.ToList().FindIndex(p => p is Erlang.Pattern.Variable v && !IsWildcard(v) && v.Name == used.Name);
                if (field < 0)
                {
                    return false;
                }

                int absent = Label();
                Start(0);
                EmitProjectionTest(IsNonemptyList, 0, absent);
                owner.Op(GetList, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                EmitTupleArityGuard(1, row.Items.Count, absent);
                EmitProjectionTest(IsNil, 0, absent);
                EmitOwnedRecordHeap(3, 2);
                owner.EmitTuplePart(1, field, 0);
                owner.EmitTupleHeader(XRegisterTag, 2, 0);
                owner.LiteralOperand(result.Value);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn();
                Mark(absent);
                owner.EmitConstant(fallback, 0);
                owner.EmitFrameReturn();

                return true;
            }

            if (hit is not
                {
                    Patterns: [Erlang.Pattern.Variable matched],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.Less, Left: Expr.Variable candidate,
                        Right: Expr.Literal { Value: Integer bound }
                    }
                }
                || matched.Name != candidate.Name || !IndependentVariables(args, matched) || IsWildcard(matched)
                || !TryFoldSourceConstant(hit.Body, out var accepted)
                || miss is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable actual],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Tuple
                        {
                            Items: [
                        Expr.Literal tag, Expr.Variable saved, Expr.Binary
                            {
                                Operator: ErlangOperators.Remainder,
                                Left: Expr.Variable source, Right: Expr.Literal { Value: Integer divisor }
                            } operation
                    ]
                        }]
                    } write
                }
                || !IndependentVariables(args, actual) || IsWildcard(actual)
                || saved.Name != first.Name || source.Name != actual.Name || divisor.Value <= 0
                || !TryResolveOrdinaryCallTarget(write, out var target))
            {
                return false;
            }

            int reduce = Label();
            Start(1);
            owner.Op(IsLess, LabelTag, reduce);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(bound);
            owner.EmitConstant(accepted, 0);
            owner.EmitFrameReturn(1);
            Mark(reduce);
            var at = CallLocation(read, location);
            owner.EmitArithmeticLine(operation.SourceLine, ref at);
            EmitCheckedArithmetic(operation.Operator, 1);
            owner.EmitTypedRegister(0, AnyTypeBits, lower: TermOrderLowerBound(bound));
            owner.LiteralOperand(divisor);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3, 0);
            owner.LiteralOperand(tag.Value);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitPreparedFrameTail(new EntryCall(
                write,
                target,
                [],
                []
            ), at, 1);

            return true;

            void Start(int slots)
            {
                EmitFrameAllocation(args.Count, slots, 3);
                if (slots != 0)
                {
                    SaveOutgoingX(0, 0);
                }

                owner.EmitTupleHeader(XRegisterTag, 2, 0);
                owner.LiteralOperand(kind.Value);
                owner.Operand(XRegisterTag, 0);
                owner.EmitCallLine(read, location);
                Call(module, read.Function, read.Arguments.Count);
            }
        }
    }
}

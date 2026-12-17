using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSingletonOrWrappedList(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable single], Tail: null }],
                    Body: Expr.Variable element
                },
                {
                    Guard: null, Patterns: [AliasPattern alias], Body: Expr.RecordConstruction { Wildcard: null } record
                },
                { Guard: null, Patterns: [var nil], Body: var empty },
                { Guard: null, Patterns: [Erlang.Pattern.Variable fallback], Body: Expr.Variable unchanged }
            ] || IsWildcard(single) || single.Name != element.Name || IsWildcard(fallback) || fallback.Name != unchanged.Name
                || !IsEmptyListPattern(nil) || !AttributeLiteral.TryNormalizeConstant(empty, out var defaultValue)
                || !TryReadPatternAlias(alias, out var source, out var shape)
                || shape is not Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: { } tail }
                || !IsEffectWildcard(tail) || !DistinctBindings(head, source)
                || RecordExpressions.Create(record).Items is not [Expr.Literal tag, var expr, Expr.Variable list]
                || list.Name != source.Name || ReadProjectionChain(expr, head.Name) is not { } calls)
            {
                return false;
            }

            int many = Label();
            int maybeEmpty = Label();
            int other = Label();
            owner.EmitNonemptyList(0, maybeEmpty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNilTest(XRegisterTag, 2, many);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(many);
            EmitFrameAllocation(2, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            owner.MoveToX0(XRegisterTag, 1);
            EmitProjectionChain(calls);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(maybeEmpty);
            owner.EmitNilTest(XRegisterTag, 0, other);
            owner.EmitConstant(defaultValue, 0);
            owner.instructions.WriteByte(Return);
            Mark(other);
            owner.instructions.WriteByte(Return);

            return true;
        }

        // Only normal exits contribute a type. A short-circuit expression checks
        // its left side but returns its unchecked right side on the other edge.
        private bool HasPredicateResult(Expr.Call root)
        {
            var visited = new HashSet<(string, int)>();
            var pending = new Stack<Expr>();
            pending.Push(root);
            bool witness = false;
            while (pending.TryPop(out var expression))
            {
                switch (expression)
                {
                    case Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True or ErlangBooleanAtoms.False } }:
                    case Expr.Binary { Operator: ErlangOperators.ExactEqual }:
                        witness = true;
                        break;
                    case Expr.Block block:
                        pending.Push(block.Body);
                        break;
                    case Expr.Sequence { Items: [.., var result] }:
                        pending.Push(result);
                        break;
                    case Expr.Binary { Operator: ErlangOperators.OrElse or ErlangOperators.AndAlso } boolean:
                        pending.Push(boolean.Right);
                        break;
                    case Expr.Case decision:
                        foreach (var clause in decision.Clauses)
                        {
                            pending.Push(clause.Body);
                        }
                        break;
                    case Expr.Call { DynamicRemote: false } call:
                        {
                            var key = (call.Function, call.Arguments.Count);
                            if (call.Module is not null || !localFunctions.TryGetValue(key, out var target))
                            {
                                if (!owner.HasBooleanCallResult(call, isLocal: false))
                                {
                                    return false;
                                }
                                witness = true;
                                break;
                            }
                            if (owner.IsDeclaredNative(key) || target.Clauses.Count == 0)
                            {
                                return false;
                            }
                            if (visited.Add(key))
                            {
                                foreach (var clause in target.Clauses)
                                {
                                    pending.Push(clause.Body);
                                }
                            }
                            break;
                        }
                    default:
                        return false;
                }
            }

            return witness;
        }

        private bool TryEmitPredicateRecordList(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple head], Tail: Erlang.Pattern.Variable rest
                    }], Body: var body
                },
                {
                    Guard: null, Patterns: [var ignored, var empty],
                    Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } } fallback
                }
            ] || !IsEffectWildcard(ignored) || !IsEmptyListPattern(empty)
                || !DistinctBindings(key, rest) || !HasTupleTag(head, out var tag))
            {
                return false;
            }

            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int index = 1; index < head.Items.Count; index++)
            {
                if (!IsEffectWildcard(head.Items[index]) && (head.Items[index] is not Erlang.Pattern.Variable field
                    || field.Name == key.Name || field.Name == rest.Name || !fields.TryAdd(field.Name, index)))
                {
                    return false;
                }
            }

            var steps = new List<(EntryCall Plan, int Field)>();
            while (body is Expr.Binary { Operator: ErlangOperators.OrElse } test)
            {
                if (test.Left is not Expr.Call { Arguments: [Expr.Variable input, Expr.Variable argument] } call
                    || input.Name != key.Name || !fields.TryGetValue(argument.Name, out int index)
                    || !TryResolveOrdinaryCallTarget(call, out var module) || !HasPredicateResult(call))
                {
                    return false;
                }

                steps.Add((new EntryCall(
                    call,
                    module,
                    [],
                    []
                ), index));
                body = test.Right;
            }

            if (steps.Count is not (1 or 2) || steps.Count == 2 && steps[0].Field >= steps[1].Field
                || body is not Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable id, Expr.Variable next] } recurse
                || recurse.Function != function.Name || next.Name != rest.Name || id.Name != key.Name)
            {
                return false;
            }

            int failed = owner.nextLabel - 2;
            int success = steps.Count == 2 ? Label() : 0;
            int more = Label();
            int end = Label();
            int frame = steps.Count + 1;
            owner.EmitNonemptyList(1, end);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            owner.EmitRecordTest(
                failed,
                XRegisterTag,
                2,
                tag,
                head.Items.Count
            );
            EmitFrameAllocation(4, frame);
            owner.MoveRegister(
                XRegisterTag,
                3,
                YRegisterTag,
                frame - 2
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                frame - 1
            );
            owner.EmitTuplePart(2, steps[0].Field, 1);
            if (steps.Count == 2)
            {
                EmitRangeProjection(2, steps[1].Field, 0);
            }

            var previous = location;
            for (int index = 0; index < steps.Count; index++)
            {
                var call = steps[index].Plan;
                EmitEntryCall(call, previous);
                previous = CallLocation(call.Call, previous);
                if (index + 1 < steps.Count)
                {
                    owner.Op(ExactNotEqualTest, LabelTag, success);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    EmitFrameInitialization(0, 1);
                    owner.MoveToX0(YRegisterTag, frame - 1);
                }
            }
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, more);
            if (success > 0)
            {
                Mark(success);
            }

            owner.EmitFrameReturn(frame);
            Mark(more);
            owner.MoveRegister(
                YRegisterTag,
                frame - 2,
                XRegisterTag,
                1
            );
            owner.MoveToX0(YRegisterTag, frame - 1);
            EmitPreparedFrameTail(new EntryCall(
                recurse,
                null,
                [],
                []
            ), previous, frame);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, 1, failed);
            owner.EmitConstant(fallback.Value, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}

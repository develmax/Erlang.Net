using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record WrappedConversion(Expr.Call? Apply, Expr.Call Convert, Term Prefix);

        private WrappedConversion? ReadWrappedConversion(
            Expr body,
            Erlang.Pattern.Variable item,
            Erlang.Pattern.Variable context,
            Erlang.Pattern.Variable[]? dynamicInputs,
            Erlang.Pattern.Variable original
        )
        {
            Expr.Call? apply = null;
            if (dynamicInputs is [var module, var function, var extra])
            {
                if (body is not Expr.Sequence
                    {
                        Items: [Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result,
                            Value: Expr.Call { Arguments: [Expr.Variable m, Expr.Variable f, Expr.List { Tail: null } args] } call
                        }, var next]
                    }
                    || !IsExpandedApply(call) || m.Name != module.Name || f.Name != function.Name || !MatchesVariables(args.Items, item, extra)
                    || !DistinctBindings([.. dynamicInputs, context, original, result]) || result.Name == item.Name)
                {
                    return null;
                }
                item = result;
                body = next;
                apply = call;
            }

            return body is Expr.Tuple { Items: [Expr.Literal key, Expr.Call transform] }
                && MatchesVariables(transform.Arguments, item, context) && TryResolveOrdinaryCallTarget(transform, out _)
                ? new(apply, transform, key.Value) : null;
        }

        private sealed record PrefixedConversion(Term Prefix, WrappedConversion Hit, WrappedConversion Miss);

        private PrefixedConversion? ReadPrefixedConversion(
            Expr body,
            Erlang.Pattern.Variable source,
            Erlang.Pattern.Variable context,
            Erlang.Pattern.Variable[]? dynamicInputs = null
        )
        {
            if (body is not Expr.Case
                {
                    Value: Expr.Variable checkedItem, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Literal prefix, Erlang.Pattern.Variable item], Tail: null }],
                        Body: var found
                    }, { Guard: null, Patterns: [var any], Body: var fallback }]
                }
                || !IsWildcard(any) || checkedItem.Name != source.Name || !DistinctBindings([source, context, item, .. (dynamicInputs ?? [])])
                || ReadWrappedConversion(
                    found,
                    item,
                    context,
                    dynamicInputs,
                    source
                ) is not { } hit
                || ReadWrappedConversion(
                    fallback,
                    source,
                    context,
                    dynamicInputs,
                    source
                ) is not { } miss)
            {
                return null;
            }

            return new(prefix.Value, hit, miss);
        }

        private void EmitPrefixedConversion(PrefixedConversion plan, int input, int firstFree)
        {
            int fallback = Label();
            owner.EmitNonemptyList(input, fallback);
            int next = firstFree + 1;
            owner.EmitListParts(
                input,
                XRegisterTag,
                firstFree,
                XRegisterTag,
                next
            );
            owner.Op(ExactEqualTest, LabelTag, fallback);
            owner.Operand(XRegisterTag, firstFree);
            owner.LiteralOperand(plan.Prefix);
            owner.EmitNonemptyList(next, fallback);
            owner.EmitListParts(
                next,
                XRegisterTag,
                firstFree,
                XRegisterTag,
                next
            );
            owner.EmitNilTest(XRegisterTag, next, fallback);
            Convert(plan.Hit, firstFree);
            Mark(fallback);
            Convert(plan.Miss, input);

            void Convert(WrappedConversion row, int item)
            {
                var at = location;
                int live = Math.Max(firstFree, item + 1);
                if (row.Apply is { } apply)
                {
                    EmitFrameAllocation(live, 1);
                    SaveOutgoingX(1, 0);
                    if (item != 2)
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            4,
                            XRegisterTag,
                            2
                        );
                    }
                    owner.MoveRegister(
                        XRegisterTag,
                        3,
                        XRegisterTag,
                        1
                    );
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        3
                    );
                    owner.MoveToX0(XRegisterTag, item);
                    if (item == 2)
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            4,
                            XRegisterTag,
                            2
                        );
                    }
                    owner.EmitCallLine(apply, at);
                    at = CallLocation(apply, at);
                    owner.Op(DynamicApply, BeamWire.UnsignedTag, 2);
                    ReloadOutgoingY(0, 1);
                    EmitRangeTrim(1, 0);
                }
                else
                {
                    EmitFrameAllocation(live, 0);
                    if (item != 0)
                    {
                        owner.MoveToX0(XRegisterTag, item);
                    }
                }
                EmitBranchCall(row.Convert, at);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(row.Prefix);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(0);
            }
        }

        private bool TryEmitPrefixedConversions(FunctionDefinition function)
        {
            var keys = new List<Atom>();
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: { } guard, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom first },
                        Erlang.Pattern.Variable context, Erlang.Pattern.Variable data]
                    }, var a, var b], Body: var shortBody
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom second },
                        Erlang.Pattern.Variable stored, Erlang.Pattern.Variable module, Erlang.Pattern.Variable name, Erlang.Pattern.List
                        {
                            Items: [Erlang.Pattern.Variable source, Erlang.Pattern.Variable extra], Tail: null
                        }]
                    }, var c, var d], Body: var longBody
                },
                { Guard: null, Patterns: var fallback, Body: Expr.Literal otherwise }]
                || !IsWildcard(a) || !IsWildcard(b) || !IsWildcard(c) || !IsWildcard(d) || !fallback.All(IsWildcard)
                || !ReadAtomGuardKeys(guard, context.Name, keys) || keys.Count < 2 || keys.Distinct().Count() != keys.Count
                || ReadPrefixedConversion(shortBody, data, context) is not { } ordinary
                || ReadPrefixedConversion(
                    longBody,
                    source,
                    stored,
                    [module, name, extra]
                ) is not { } dynamicRow)
            {
                return false;
            }

            keys.Sort(CompareAtoms);
            int wide = Label();
            int narrow = wide + 2;
            int missed = narrow + 3;
            owner.EmitTupleArityDispatch(missed, [(3, narrow), (5, wide)]);
            Mark(wide);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, second.Name, missed);
            owner.EmitTuplePart(0, 4, 1);
            for (int i = 2; i <= 3; ++i)
            {
                owner.EmitNonemptyList(1, missed);
                owner.EmitListParts(
                    1,
                    XRegisterTag,
                    i,
                    XRegisterTag,
                    1
                );
            }
            owner.EmitNilTest(XRegisterTag, 1, missed);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 4);
            owner.EmitTuplePart(0, 3, 0);
            EmitPrefixedConversion(dynamicRow, 2, 5);
            Mark(Label());
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, first.Name, missed);
            owner.EmitTuplePart(0, 1, 1);
            int accepted = Label();
            owner.EmitMembershipSelect(1, missed, keys.Select(key => ((Term)key, accepted)));
            Mark(accepted);
            owner.EmitTuplePart(0, 2, 0);
            EmitPrefixedConversion(ordinary, 0, 2);
            Mark(Label());
            owner.EmitLiteralReturn(otherwise.Value);

            return true;
        }
    }
}

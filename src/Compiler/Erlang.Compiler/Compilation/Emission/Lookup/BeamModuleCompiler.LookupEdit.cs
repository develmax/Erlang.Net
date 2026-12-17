using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitLookupEdit(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not { SelfName: null, GuardFailure: null }
                || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern alias, Erlang.Pattern.Variable second, Erlang.Pattern.Variable third],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Module: null, DynamicRemote: false } lookup,
                        Clauses: [{ Patterns: [var pattern] } found,
                        { Guard: null, Patterns: [Erlang.Pattern.Variable ignored], Body: var absent }]
                    }
                },
                { Guard: null, Body: var other } fallback]
                || !HasUnconditionalParameters(fallback) || !TryReadPatternAlias(alias, out var whole, out var shape)
                || ReadRowPayload(shape) is not { Extra: { } args } outer || outer.ExtraIndex <= outer.Index
                || ReadRowPayload(outer.Pattern) is not
                {
                    Extra: null,
                    Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable arity] }
                } inner
                || !DistinctBindings(
                    whole,
                    second,
                    third,
                    args,
                    key,
                    arity
                )
                || !IndependentVariables(
                    [ignored],
                    whole,
                    second,
                    third,
                    args,
                    key,
                    arity
                )
                || ReadEventRecord(pattern) is not { Alias: null } row
                || !DistinctBindings([whole, second, third, args, key, arity, .. row.Fields.Keys.Select(name => new Erlang.Pattern.Variable(name))])
                || !localFunctions.TryGetValue((lookup.Function, 3), out var search) || owner.IsDeclaredNative((search.Name, search.Arity))
                || ReadPairedKeyLookup(search) is not { } domain || !domain.Row.Tag.Equals(row.Tag) || domain.Row.Count != row.Count)
                return false;

            bool pair = recursiveClosure.CaptureCount == 1;
            Expr replacement = found.Body;
            Term? marker = null;
            int testIndex = 0;
            if (pair)
            {
                if (found.Guard is not null || found.Body is not Expr.Tuple { Items: [var value, var flag] }
                    || !TryFoldSourceConstant(flag, out marker) || !MatchesVariables(
                        lookup.Arguments,
                        key,
                        arity,
                        third
                    )
                    || absent is not Expr.Tuple missing || !MatchesVariables(missing.Items, whole, second)
                    || fallback.Patterns is not [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, _]
                    || IsWildcard(a) || IsWildcard(b) || other is not Expr.Tuple pass || !MatchesVariables(pass.Items, a, b))
                    return false;

                replacement = value;
            }
            else if (recursiveClosure.CaptureCount != 2 || !MatchesVariables(
                lookup.Arguments,
                key,
                arity,
                second
            )
                || found.Guard is not Expr.Binary { Operator: ErlangOperators.Less, Left: Expr.Variable tested, Right: Expr.Variable limit }
                || limit.Name != third.Name || !row.Fields.TryGetValue(tested.Name, out testIndex)
                || absent is not Expr.Variable kept || kept.Name != whole.Name
                || fallback.Patterns is not [Erlang.Pattern.Variable original, _, _] || IsWildcard(original)
                || other is not Expr.Variable unchanged || unchanged.Name != original.Name)
                return false;

            if (ReadFoldTuple(replacement) is not
                {
                    Items: [Expr.Literal { Value: Atom tag }, var defaults,
                Expr.Variable vars, Expr.Call { Arguments: [Expr.Call build] } convert,
                Expr.Call { Arguments: [Expr.Variable body] } recurse]
                }
                || !TryFoldSourceConstant(defaults, out var annotation) || !row.Fields.TryGetValue(vars.Name, out int names)
                || !row.Fields.TryGetValue(body.Name, out int contents) || !MatchesVariables(build.Arguments, args)
                || !TryResolveOrdinaryCallTarget(build, out _) || !TryResolveOrdinaryCallTarget(convert, out _)
                || !TryResolveOrdinaryCallTarget(recurse, out _))
                return false;

            if (!pair)
            {
                owner.frameEntryTupleReads.Add((owner.nextLabel - 1, 0, outer.ExtraIndex, 4));
            }

            int miss = Label();
            int skip = Label();
            EmitDetailRecordTest(
                0,
                outer.Width,
                outer.Tag,
                skip
            );
            owner.EmitTuplePart(0, outer.Index, 3);
            if (!pair)
                owner.EmitTuplePart(0, outer.ExtraIndex, 4);

            EmitDetailRecordTest(
                3,
                inner.Width,
                inner.Tag,
                skip
            );
            owner.EmitTuplePart(3, inner.Index, 3);
            EmitTupleArityGuard(3, 2, skip);
            int slots = pair ? 3 : 4;
            EmitFrameAllocation(pair ? 4 : 5, slots);
            EmitFrameInitialization(0, 1);
            if (pair)
            {
                SaveOutgoingX(0, 1);
                SaveOutgoingX(1, 2);
            }
            else
            {
                SaveOutgoingX(4, 1);
                SaveOutgoingX(2, 2);
                SaveOutgoingX(0, 3);
            }

            owner.EmitTuplePart(3, 0, 0);
            owner.EmitTuplePart(3, 1, pair ? 1 : 2);
            if (!pair)
            {
                owner.Op(Swap, XRegisterTag, 1);
                owner.Operand(XRegisterTag, 2);
            }

            var at = EmitBranchCall(lookup, location);
            SaveOutgoingX(0, 0);
            // The search returns the tested record itself or a single atom.
            owner.Op(IsTuple, LabelTag, miss);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            if (pair)
            {
                SaveRequestField(0, names, 2);
                owner.EmitTuplePart(
                    1,
                    outer.ExtraIndex,
                    0,
                    YRegisterTag
                );
            }
            else
            {
                owner.EmitTuplePart(0, testIndex, 0);
                owner.Op(IsLess, LabelTag, miss);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 2);
                ReloadOutgoingY(1, 0);
            }

            EmitFrameInitialization(1, pair ? 2 : slots);
            at = EmitBranchCall(build, at);
            at = EmitBranchCall(convert, at);
            owner.EmitTuplePart(
                0,
                contents,
                1,
                YRegisterTag
            );
            SaveOutgoingX(0, pair ? 1 : 3);
            if (pair)
                EmitRangeTrim(1, 2);

            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitBranchCall(recurse, at);
            EmitOwnedRecordHeap(pair ? 9 : 6, 1);
            if (!pair)
                owner.EmitTuplePart(
                    0,
                    names,
                    1,
                    YRegisterTag
                );

            owner.EmitTupleHeader(XRegisterTag, 5);
            owner.LiteralOperand(tag);
            owner.LiteralOperand(annotation);
            owner.Operand(pair ? YRegisterTag : XRegisterTag, 1);
            owner.Operand(YRegisterTag, pair ? 0 : 3);
            owner.Operand(XRegisterTag, 0);
            if (pair)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(marker!);
            }

            owner.EmitFrameReturn(pair ? 2 : slots);
            Mark(miss);
            if (pair)
            {
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTagMatchTuple(0, (YRegisterTag, 1), (YRegisterTag, 2));
            }
            else
                ReloadOutgoingY(3, 0);

            owner.EmitFrameReturn(slots);
            Mark(skip);
            if (pair)
            {
                EmitOwnedRecordHeap(3, 2);
                owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (XRegisterTag, 1));
            }

            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;
        }
    }
}

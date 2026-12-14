using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProjectedExit(
            ActionShape Request,
            ActionShape State,
            ActionShape Test,
            int Column,
            int Probe,
            Term Literal,
            int ReceiverIndex,
            ActionShape Receiver,
            Action<bool> Emit
        );

        private static bool SameActionTag(ActionShape first, ActionShape second) =>
            first.Width == second.Width && first.Tag.Equals(second.Tag);

        private ProjectedExit? ReadProjectedExit(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [_, var input, var value],
                    Body: Expr.Tuple
                    {
                        Items: [var outer, var next, Expr.RecordUpdate { Fields: [var change] } replaced,
                        Expr.List
                        {
                            Tail: null, Items: [var head, Expr.Tuple
                            {
                                Items: [var reply, Expr.Variable who,
                            Expr.Tuple { Items: [var result, Expr.Variable saved] }]
                            }]
                        }]
                    }
                }
                || ReadActionShape(input) is not { Alias: null, Members: [{ Shape: Erlang.Pattern.Variable field } read] } request
                || ReadActionShape(value) is not { Alias: { } root, Members: [var a, var b] } state
                || ReadActionShape(a.Shape) is not { Alias: null, Members: [{ Shape: Erlang.Pattern.Literal match } test] } branch
                || ReadActionShape(b.Shape) is not { Alias: { } alias, Members: [{ Shape: Erlang.Pattern.Variable name } held] } part
                || !DistinctBindings(
                    root,
                    field,
                    alias,
                    name
                ) || !state.Matches(replaced)
                || change.Index != b.Index || change.Value is not Expr.RecordUpdate { Fields: [var inner] } update
                || !part.Matches(update) || inner.Index != held.Index || saved.Name != field.Name || who.Name != name.Name
                || !TryFoldSourceConstant(inner.Value, out var replacement)
                || !TryFoldSourceConstant(outer, out var tag) || !TryFoldSourceConstant(next, out var target)
                || !TryFoldSourceConstant(head, out var literal) || !TryFoldSourceConstant(reply, out var message)
                || !TryFoldSourceConstant(result, out var kind))
            {
                return null;
            }

            return new(
                request,
                state,
                branch,
                a.Index,
                test.Index,
                match.Value,
                b.Index,
                part,
                Emit
            );

            void Emit(bool shared)
            {
                int from = shared ? 4 : 0;
                int temp = shared ? 0 : 3;
                int dest = shared ? 0 : 2;
                int pair = shared ? 1 : 0;
                int old = shared ? 2 : 0;
                EmitOwnedRecordHeap(part.Width + state.Width + 18, shared ? 5 : 3);
                EmitOwnedRecordUpdate(
                    part.Width,
                    XRegisterTag,
                    from,
                    temp,
                    [(held.Index, 0, 0, replacement)]
                );
                EmitOwnedRecordUpdate(
                    state.Width,
                    XRegisterTag,
                    2,
                    dest,
                    [(b.Index, XRegisterTag, temp, null)],
                    operandType: TupleTypeBits
                );
                owner.EmitTuplePart(from, held.Index, old);
                owner.EmitTuplePart(1, read.Index, 1);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(kind);
                owner.Operand(XRegisterTag, 1);
                owner.EmitTupleHeader(XRegisterTag, 3, pair);
                owner.LiteralOperand(message);
                owner.Operand(XRegisterTag, old);
                owner.Operand(XRegisterTag, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, pair), null, pair);
                EmitBranchCons(() => owner.LiteralOperand(literal), pair, pair);
                owner.EmitTupleHeader(XRegisterTag, 4);
                owner.LiteralOperand(tag);
                owner.LiteralOperand(target);
                owner.Operand(XRegisterTag, dest);
                owner.Operand(XRegisterTag, pair);
                owner.instructions.WriteByte(Return);
            }
        }

        private bool TryEmitPairedEventRows(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 3 || function.Clauses is not
                [
                { Patterns: [Erlang.Pattern.Literal { Value: Atom selector }, _, _] } quick,
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom again }, var input, var state], Body: Expr.Try guarded },
                { Guard: null } alternative, { Guard: null } simple, { Guard: null } other
                ]
                || !selector.Equals(again) || ReadProjectedExit(quick) is not { } exit
                || ReadActionShape(input) is not { Alias: { } message } request
                || ReadActionShape(state) is not { Alias: { } value } root
                || !SameActionTag(request, exit.Request) || !SameActionTag(root, exit.State)
                || ReadNestedTailRow(alternative) is not { Checks: [_, { Child: { } child } variant, { } guard] } extra
                || !extra.Key.Equals(selector) || variant.Width >= request.Width
                || ReadNestedTailTransfer(
                    alternative.Body,
                    extra.Inputs,
                    extra.Names,
                    selector
                ) is not { } nestedTail
                || ReadNestedTailRow(simple) is not { Checks: [_, null, null] } plain
                || AtomDispatchOrder.Compare(plain.Key, selector) >= 0
                || ReadNestedTailTransfer(
                    simple.Body,
                    plain.Inputs,
                    plain.Names,
                    plain.Key
                ) is not { } direct
                || !HasUnconditionalParameters(other)
                || ReadNestedTailTransfer(
                    other.Body,
                    other.Patterns.Cast<Erlang.Pattern.Variable>().ToArray(),
                    [],
                    null
                ) is not { } fallback
                || guarded is not
                {
                    After: null, Clauses.Count: 0, Catches:
                    [{ Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom category }, var payload, var trace] }] } handler]
                }
                || !IsEffectWildcard(trace) || ReadActionShape(payload) is not { Members.Length: 0, Alias: { } reason } failure
                || !DistinctBindings(message, value, reason))
            {
                return false;
            }

            bool shared = root.Members.Any(member => member.Index == exit.Column);
            var planned = shared ? ReadMergedProductResult(
                request,
                root,
                exit,
                guarded.Body,
                handler.Body,
                reason
            )
                : ReadSelectedProductResult(
                    request,
                    root,
                    guarded.Body,
                    handler.Body,
                    reason
                );
            if (planned is null)
            {
                return false;
            }

            int column = Label();
            int first = Label();
            int second = Label();
            int large = shared ? Label() : 0;
            int alternate = Label();
            int join = Label();
            int caught = Label();
            int propagate = Label();
            int narrow = Label();
            int forward = Label();
            int miss = Label();
            int badInput = Label();
            int badOutput = Label();
            EmitAtomMatrixSelection(0, miss, [(plain.Key, forward), (selector, column)]);
            Mark(column);
            owner.EmitTupleArityDispatch(miss, [(variant.Width, narrow), (request.Width, first)], register: 1);
            Mark(first);
            owner.EmitTuplePart(1, 0, 3);
            owner.EmitAtomTest(3, request.Tag.Name, miss);
            root.Check(this, 2, miss);
            int scratch = shared ? 4 : 0;
            int probe = shared ? 3 : 0;
            owner.EmitTuplePart(2, exit.Column, probe);
            exit.Test.Check(this, probe, shared ? miss : second);
            owner.EmitTuplePart(probe, exit.Probe, scratch);
            owner.Op(ExactEqualTest, LabelTag, second);
            owner.Operand(XRegisterTag, scratch);
            owner.LiteralOperand(exit.Literal);
            owner.EmitTuplePart(2, exit.ReceiverIndex, scratch);
            exit.Receiver.Check(this, scratch, second);
            exit.Emit(shared);
            Mark(second);
            planned.Emit(new(
                miss,
                large,
                alternate,
                join,
                caught,
                propagate,
                badInput,
                badOutput,
                category,
                failure
            ));
            Mark(narrow);
            owner.EmitTuplePart(1, 0, 3);
            owner.EmitAtomTest(3, variant.Tag!.Name, miss);
            owner.EmitTuplePart(1, variant.Field, 3);
            EmitNestedTailCheck(
                child,
                3,
                3,
                miss
            );
            EmitNestedTailCheck(
                guard,
                2,
                3,
                miss
            );
            nestedTail();
            Mark(forward);
            direct();
            Mark(miss);
            fallback();
            Mark(badInput);
            planned.EmitBadInput();
            Mark(badOutput);
            planned.EmitBadOutput();

            return true;
        }

        private sealed record MergedEventLabels(
            int Miss,
            int Large,
            int Alternate,
            int Join,
            int Caught,
            int Propagate,
            int BadInput,
            int BadOutput,
            Atom Category,
            ActionShape Failure
        );

        private sealed record ProductResultPlan(Action<MergedEventLabels> Emit, Action EmitBadInput, Action EmitBadOutput);
    }
}

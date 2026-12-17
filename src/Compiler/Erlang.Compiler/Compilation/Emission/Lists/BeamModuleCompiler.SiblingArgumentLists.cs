using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSharedTupleTagSet(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is { SelfName: not null } or { GuardFailure: not null } || function.Arity != 1 || function.Clauses.Count < 3
                || function.Clauses[^1] is not { Guard: null, Patterns: [Erlang.Pattern.Variable or Erlang.Pattern.Any], Body: Expr.Literal otherwise })
            {
                return false;
            }

            int width = 0;
            Term? shared = null;
            var tags = new SortedSet<Atom>(AtomDispatchOrder);
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, ..] } tuple], Body: Expr.Literal result
                    }
                    || tuple.Items.Count < 2 || !HasUnconditionalParameters(row with { Patterns = tuple.Items.Skip(1).ToArray() })
                    || !tags.Add(key) || width != 0 && width != tuple.Items.Count
                    || shared is not null && TermOrder.Compare(shared, result.Value, exact: true) != 0)
                {
                    return false;
                }

                shared = result.Value;
                width = tuple.Items.Count;
            }

            int accept = Label();
            int reject = Label();
            owner.EmitTupleCheck(0, width, reject);
            owner.EmitTuplePart(0, 0, 0);
            EmitAtomMatrixSelection(0, reject, tags.Select(tag => (tag, accept)));
            Mark(accept);
            owner.EmitLiteralReturn(shared!);
            Mark(reject);
            owner.EmitLiteralReturn(otherwise.Value);

            return true;
        }

        private bool TryEmitTrailingCaptures(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || parentFunction is null || function.Arity < 2
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable first, ..], Body: Expr.Call
                    {
                        Arguments: [Expr.Fun { SelfName: null, Clauses: [var entry, ..] } closure, Expr.Variable value]
                    } tail
                } row]
                || !HasUnconditionalParameters(row) || first.Name != value.Name || !TryResolveOrdinaryCallTarget(tail, out var target))
            {
                return false;
            }

            var parameters = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(parameters))
            {
                return false;
            }

            var captures = ClosureCaptures.Capture(closure, parameters.ToDictionary(p => p.Name, _ => (Term)Nil.Value));
            if (captures.Count + 1 != parameters.Length || captures.ContainsKey(first.Name)
                || entry.Patterns.Count + captures.Count > BeamWire.MaximumArity)
            {
                return false;
            }

            var registers = parameters.Skip(1).Select((input, i) => (input.Name, Register: i + 1))
                .ToDictionary(pair => pair.Name, pair => pair.Register, StringComparer.Ordinal);
            owner.EmitClosureAllocation(captures.Count, parameters.Length, 1);
            EmitGeneralClosure(
                closure,
                heapChecked: true,
                destination: 1,
                captureRegisters: registers
            );
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitRegisterTailTarget(tail with { Module = target }, 2);

            return true;
        }

        // The leading value belongs to both sibling lists. Once the first
        // list consumes its prefix, the prefix slot can be recycled to save
        // a trailing argument; the first result remains in X0 until GC.
        private bool TryEmitSiblingArgumentLists(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity < 5
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.Variable shared, Erlang.Pattern.Variable left, Erlang.Pattern.Variable right, ..],
                    Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Call
                        {
                            Arguments: [Expr.List
                            {
                                Tail: null, Items: [Expr.Variable a, Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Left: Expr.Variable input, Right: var suffix
                                } append]
                            }]
                        } first,
                        Expr.Call { Arguments: [Expr.List { Tail: null, Items: [Expr.Variable b, Expr.Variable source] }] } second,
                        ..]
                    } tail
                } row]
                || !HasUnconditionalParameters(row) || !DistinctBindings(row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray())
                || left.Name != a.Name || right.Name != b.Name || input.Name != shared.Name || source.Name != shared.Name
                || !MatchesVariables(tail.Arguments.Skip(2).ToArray(), row.Patterns.Skip(3).Cast<Erlang.Pattern.Variable>().ToArray())
                || !TryFoldSourceConstant(suffix, out var literal) || !TryResolveOrdinaryCallTarget(first, out var one)
                || !TryResolveOrdinaryCallTarget(second, out var two) || !TryResolveOrdinaryCallTarget(tail, out var target))
            {
                return false;
            }

            int width = function.Arity;
            EmitBranchFrame(width, 0);
            owner.EmitConstant(literal, 1);
            var at = location;
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, width - 2), 0, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                width - 2
            );
            EmitRangeTrim(1, width - 1);
            at = EmitBranchCall(first with { Module = one }, at);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, width - 2), null, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, width - 4), 1, 1);
            SaveOutgoingX(0, width - 2);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                width - 4
            );
            EmitRangeTrim(1, width - 2);
            owner.MoveToX0(XRegisterTag, 1);
            at = EmitBranchCall(second with { Module = two }, at);

            for (int i = 2; i < width - 1; i++)
            {
                int slot = i == width - 2 ? width - 4 : i == width - 3 ? width - 5 : width - i - 4;
                ReloadOutgoingY(slot, i);
                if (i == 2)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                }
            }

            ReloadOutgoingY(width - 3, 0);
            EmitPreparedFrameTail(new EntryCall(
                tail,
                target,
                [],
                []
            ), at, width - 2);

            return true;
        }
    }
}

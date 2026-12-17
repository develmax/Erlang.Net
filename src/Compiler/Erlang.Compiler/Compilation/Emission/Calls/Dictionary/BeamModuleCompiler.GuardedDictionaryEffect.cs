using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitClosedArgumentList(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple tuple, Erlang.Pattern.Variable last],
                    Body: Expr.Call { Arguments: [var id, var text, Expr.List { Items: var parts, Tail: null }] } tail
                }]
                || tuple.Items.Count == 0 || tuple.Items.Count > MaximumTrackedTupleElements
                || tuple.Items.Any(item => item is not Erlang.Pattern.Variable)
                || parts.Count != tuple.Items.Count + 1 || !HasOrdinaryClosedTryTarget(tail)
                || !TryFoldSourceConstant(id, out var first) || !TryFoldSourceConstant(text, out var second))
            {
                return false;
            }

            var fields = tuple.Items.Cast<Erlang.Pattern.Variable>().Append(last).ToArray();
            if (!DistinctBindings(fields) || !MatchesVariables(parts, fields)
                || ReadClosedArgumentFact<Term>(function, 0, item => TryFoldSourceConstant(item, out var value) ? value : null)
                    is not TupleTerm product || product.Items.Count != tuple.Items.Count
                || product.Items.Any(field => field is not (Atom or Integer or Nil)))
            {
                return false;
            }

            EmitOwnedRecordHeap(parts.Count * ConsHeapWords, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 0);
            for (int i = product.Items.Count - 1; i >= 0; i--)
            {
                EmitBranchCons(() => owner.LiteralOperand(product.Items[i]), 0, i == 0 ? 2 : 0);
            }
            owner.EmitConstant(second, 1);
            owner.EmitConstant(first, 0);
            EmitTailLocal(owner.LocalCallTarget(tail.Function, 3, entries[(tail.Function, 3)]), 3, null);

            return true;
        }

        private bool TryEmitGuardedDictionaryEffect(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable left, Erlang.Pattern.Variable right],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Function: AutoImportNames.Get, Arguments: [Expr.Variable read] } fetch,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Case { Value: Expr.Call gate } branch,
                            Expr.Call { Function: AutoImportNames.Put, Arguments: [Expr.Variable write, var update] } put,
                            var done
                        ]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom present }], Body: var already }
                    ]
                    }
                }]
                || !DistinctBindings(key, left, right) || read.Name != key.Name || write.Name != key.Name
                || !owner.ResolvesErlangBif(fetch) || !owner.ResolvesErlangBif(put)
                || missing.Equals(present) || !TryFoldSourceConstant(update, out var flag)
                || !TryFoldSourceConstant(done, out var result) || !TryFoldSourceConstant(already, out var stopped)
                || !ReadBooleanBranches(branch, out var yes, out var no) || !TryFoldSourceConstant(no, out _)
                || ReadEntryCall(gate, []) is not { } predicate || yes is not Expr.Call action)
            {
                return false;
            }

            if (IsApplyBif(action) && action.Arguments is [
                Expr.Literal { Value: Atom m }, Expr.Literal { Value: Atom f }, Expr.List arguments])
            {
                // A macro can append a literal argument spine as the tail.
                // Open each syntactic cons once, in evaluation order. An
                // unknown tail still needs the full apply/3 checks.
                var inputs = new List<Expr>();
                Expr? rest = arguments;
                while (rest is Expr.List cells)
                {
                    inputs.AddRange(cells.Items);
                    rest = cells.Tail;
                }
                if (rest is not (null or Expr.Literal { Value: Nil }))
                {
                    return false;
                }

                action = action with
                {
                    Module = m.Name,
                    Function = f.Name,
                    Arguments = inputs
                };
            }
            if (action is not { Arguments: [var origin, var level, Expr.Variable a, Expr.Variable b] }
                || !TryFoldSourceConstant(origin, out var site) || !TryFoldSourceConstant(level, out var detail)
                || a.Name != left.Name || b.Name != right.Name || !TryResolveOrdinaryCallTarget(action, out var target))
            {
                return false;
            }

            int start = Label();
            int skip = Label();
            int invalid = Label();
            int run = Label();
            int mark = Label();
            int bad = Label();
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, fetch.Function, 1));
            int type = ReadSavedComparisonEntryType(function, 0);
            if (type == 0)
            {
                owner.Operand(XRegisterTag, 0);
            }
            else
            {
                owner.EmitTypedRegister(0, type);
            }
            owner.Operand(XRegisterTag, 3);
            EmitLiteralBranches(
                3,
                invalid,
                (missing, start),
                (present, skip)
            );
            Mark(start);
            EmitBranchFrame(3, 0);
            EmitEntryCall(predicate);
            var at = CallLocation(gate, location);
            EmitLiteralBranches(
                0,
                bad,
                (Term.A(ErlangBooleanAtoms.True), run),
                (Term.A(ErlangBooleanAtoms.False), mark)
            );
            Mark(run);
            ReloadOutgoingY(1, 2);
            owner.EmitConstant(detail, 1);
            ReloadOutgoingY(0, 3);
            EmitFrameInitialization(0, 2);
            owner.EmitConstant(site, 0);
            EmitBranchCall(action with
            {
                Module = target
            }, at);
            Mark(mark);
            owner.EmitConstant(flag, 1);
            ReloadOutgoingY(2, 0);
            EmitRangeTrim(3, 0);
            EmitBranchCall(put with
            {
                Module = ErlangModuleNames.Module
            }, at);
            owner.EmitConstant(result, 0);
            owner.EmitFrameReturn(0);
            Mark(skip);
            owner.EmitConstant(stopped, 0);
            owner.instructions.WriteByte(Return);
            Mark(bad);
            EmitCaseEnd(at);
            Mark(invalid);
            owner.EmitLine(CallLocation(fetch, location));
            owner.Op(CaseEnd, XRegisterTag, 3);

            return true;
        }
    }
}

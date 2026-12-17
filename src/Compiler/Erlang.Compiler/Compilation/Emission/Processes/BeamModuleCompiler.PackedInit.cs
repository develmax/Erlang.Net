using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private (Expr.Call Call, Term Tag, Expr.Call Identity)? ReadPackedAck(Expr expression, Erlang.Pattern.Variable parent) =>
            expression is Expr.Call
            {
                Arguments: [Expr.Variable target, Expr.Tuple
                {
                    Items: [Expr.Literal tag,
                Expr.Call { Arguments.Count: 0, Function: AutoImportNames.Self or AutoImportNames.Node } self]
                }]
            } call
            && target.Name == parent.Name && owner.ResolvesErlangBif(self) && TryResolveOrdinaryCallTarget(call, out _)
                ? (call, tag.Value, self)
                : null;

        private BeamSourceLocation EmitPackedAck(
            (Expr.Call Call, Term Tag, Expr.Call Identity) plan,
            int slots,
            BeamSourceLocation at,
            int savedResults = 0
        )
        {
            EmitOwnedRecordHeap(3, 0);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, plan.Identity.Function, 0));
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(plan.Tag);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(slots - 1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                slots - 1
            );
            EmitRangeTrim(1, slots - 1 + savedResults);

            return EmitBranchCall(plan.Call, at);
        }

        private bool TryEmitPackedInit(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure || function.Arity < 3
                || function.Clauses is not [{ Guard: null, Patterns: [Erlang.Pattern.Variable parent, ..] } row])
            {
                return false;
            }

            int width = function.Arity;
            if (row.Body is Expr.Sequence
                {
                    Items: [Expr.Call first, var reply,
                    Expr.Call { Module: null, DynamicRemote: false } tail]
                }
                && row.Patterns.OfType<Erlang.Pattern.Tuple>().ToArray() is [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable link, Erlang.Pattern.Variable kept] } pair]
                && MatchesVariables(first.Arguments, link)
                && (TryResolveOrdinaryCallTarget(first, out _) || IsUnaryBif(first, AutoImportNames.Link, link))
                && ReadPackedAck(reply, parent) is { } response && entries.TryGetValue((tail.Function, width - 1), out int entry))
            {
                int split = row.Patterns.ToList().IndexOf(pair);
                var expanded = row.Patterns.Select(p => ReferenceEquals(p, pair) ? kept : p).ToArray();
                if (split <= 0 || !IndependentVariables(expanded, link) || expanded.Any(IsWildcard) || IsWildcard(link)
                    || !MatchesVariables(tail.Arguments, expanded.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray()))
                {
                    return false;
                }

                EmitTupleArityGuard(split, 2, failure);
                EmitFrameAllocation(width, width);
                int slot = 1;
                for (int i = width - 1; i >= 0; i--)
                {
                    if (i != split)
                    {
                        SaveOutgoingX(i, slot++);
                    }
                }

                owner.EmitTuplePart(split, 0, 0);
                SaveRequestField(split, 1, 0);
                var at = EmitBranchCall(first, location);
                EmitPackedAck(response, width, at);
                ReloadOutgoingY(width - 2, split - 1);
                slot = 0;
                for (int i = width - 2; i >= 0; i--)
                {
                    if (i != split - 1)
                    {
                        ReloadOutgoingY(slot++, i);
                    }
                }

                EmitTailLocal(owner.LocalCallTarget(tail.Function, width - 1, entry), width - 1, width - 1);

                return true;
            }

            if (width < 6 || row.Body is not Expr.Case
                {
                    Value: Expr.Catch { Operand: Expr.Call { Arguments.Count: 4 } attempt },
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable result] }],
                        Body: Expr.Sequence { Items: [var confirm, Expr.Call { Module: null, DynamicRemote: false } start] }
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable error], Body: Expr.Call
                        {
                            Arguments: [
                            Expr.Variable original, Expr.Variable caught, var literal]
                        } fail
                    }]
                }
                || !IndependentVariables(row.Patterns, result) || !IndependentVariables(row.Patterns, error)
                || row.Patterns.Any(IsWildcard) || IsWildcard(result) || IsWildcard(error)
                || !MatchesVariables(attempt.Arguments, row.Patterns.Skip(2).Take(4).Cast<Erlang.Pattern.Variable>().ToArray())
                || !TryResolveOrdinaryCallTarget(attempt, out _) || ReadPackedAck(confirm, parent) is not { } acknowledge
                || original.Name != parent.Name || caught.Name != error.Name || !AttributeLiteral.TryNormalizeConstant(literal, out var constant)
                || !TryResolveOrdinaryCallTarget(fail, out _) || !entries.TryGetValue((start.Function, width), out int destination))
            {
                return false;
            }

            var args = row.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().ToList();
            int insert = start.Arguments.ToList().FindIndex(e => e is Expr.Variable value && value.Name == result.Name);
            if (insert < 0 || insert >= width)
            {
                return false;
            }

            args.Insert(insert, result);
            if (!MatchesVariables(start.Arguments, args.ToArray()))
            {
                return false;
            }

            int handler = Label();
            int bad = Label();
            EmitBranchFrame(width, 0, 1);
            EnterCatch(width, handler);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                5,
                XRegisterTag,
                3
            );
            owner.MoveToX0(XRegisterTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                2
            );
            var previous = EmitBranchCall(attempt, location);
            EndCatch(width, handler);
            SaveOutgoingX(0, width);
            owner.EmitRecordTest(
                bad,
                YRegisterTag,
                width,
                tag,
                2
            );
            EmitPackedAck(
                acknowledge,
                width,
                previous,
                1
            );
            EmitSavedTuplePart(
                width - 1,
                1,
                XRegisterTag,
                insert
            );
            int index = 0;
            for (int i = width - 1; i >= 0; i--)
            {
                if (i != insert)
                {
                    ReloadOutgoingY(index == 0 ? width - 2 : index - 1, i);
                    index++;
                }
            }

            EmitTailLocal(owner.LocalCallTarget(start.Function, width, destination), width, width);
            Mark(bad);
            ReloadOutgoingY(width, 1);
            owner.EmitConstant(constant, 2);
            ReloadOutgoingY(width - 1, 0);
            EmitBranchTail(fail, width + 1, previous);

            return true;
        }
    }
}

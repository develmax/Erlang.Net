using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A literal selector and a pid guard on the same input are
        // disjoint. The first row can reject a bad endpoint directly.
        // Delay allocation until both guards have succeeded and use the
        // pid fact for node/1 on both the direct and the saved path.
        private bool TryEmitGuardedNodeEnvelopes(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Patterns: [
                        Erlang.Pattern.Variable direct, Erlang.Pattern.Literal { Value: Atom mode },
                        Erlang.Pattern.Variable endpoint],
                    Body: Expr.Binary simple
                } immediate,
                {
                    Patterns: [
                        Erlang.Pattern.Variable recipient, Erlang.Pattern.Variable peer, Erlang.Pattern.Variable address],
                    Body: Expr.Sequence { Items: [_, .., Expr.Binary message, Expr.Call tail] } sequence
                } retained]
                || !DistinctBindings(direct, endpoint) || !DistinctBindings(recipient, peer, address)
                || ReadEntryTypeGuard(immediate, immediate.Guard) != (IsPid, 2)
                || ReadConjunctiveEntryTests(retained) is not { Length: 2 } tests
                || tests[0] != (IsPid, 1) || tests[1] != (IsPid, 2)
                || Tags(simple, direct, endpoint) is not { } directTags
                || Tags(message, recipient, address) is not { } retainedTags
                || !MatchesVariables(tail.Arguments, peer, address) || !BindColumnCall(ref tail))
            {
                return false;
            }

            var effects = new List<(Expr.Call Call, int Slot, Term[] Constants)>();
            var names = new[] { address.Name, peer.Name, recipient.Name };
            foreach (var expression in sequence.Items.SkipLast(2))
            {
                if (expression is not Expr.Call action || action.Arguments.Count >= FirstReservedXRegister)
                {
                    return false;
                }

                if (action.Arguments is [Expr.Variable arg] && Array.IndexOf(names, arg.Name) is >= 0 and var slot
                    && ResolveProtectedPair(action, AutoImportNames.Link) is { } unary)
                {
                    effects.Add((unary, slot, []));
                }
                else if (ReadConstantArguments(action.Arguments) is { } literals
                    && (action.Arguments.Count == 2
                        ? ResolveProtectedPair(action, AutoImportNames.ProcessFlag)
                        : BindColumnCall(ref action) ? action : null) is { } call)
                {
                    effects.Add((call, -1, literals));
                }
                else
                {
                    return false;
                }
            }

            int other = Label();
            owner.EmitAtomTest(1, mode.Name, other);
            EmitProjectionTest(IsPid, 2, failure);
            EmitFrameAllocation(3, 0, 3 * directTags.Count);
            Wrap(
                directTags,
                XRegisterTag,
                2,
                1
            );
            EmitMailboxSend(simple, location);
            owner.EmitFrameReturn(0);

            Mark(other);
            foreach (var test in tests)
            {
                EmitProjectionTest(test.Opcode, test.Register, failure);
            }

            EmitBranchFrame(3, 0);
            var previous = location;
            foreach (var effect in effects)
            {
                if (effect.Slot >= 0)
                {
                    ReloadOutgoingY(effect.Slot, 0);
                }

                for (int index = effect.Constants.Length - 1; index >= 0; index--)
                {
                    owner.EmitConstant(effect.Constants[index], index);
                }

                previous = EmitBranchCall(effect.Call, previous);
            }

            EmitOwnedRecordHeap(3 * retainedTags.Count, 0);
            Wrap(
                retainedTags,
                YRegisterTag,
                0,
                0
            );
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(1, 2);
            owner.EmitArithmeticLine(message.SourceLine, ref previous);
            owner.instructions.WriteByte(Send);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(tail, 2, previous);

            return true;

            List<Term>? Tags(Expr.Binary send, Erlang.Pattern.Variable to, Erlang.Pattern.Variable source)
            {
                if (send is not { Operator: ErlangOperators.Send, Left: Expr.Variable target }
                    || target.Name != to.Name)
                {
                    return null;
                }

                Expr body = send.Right;
                var tags = new List<Term>();
                while (body is Expr.Tuple { Items: [var field, var next] } && TryFoldSourceConstant(field, out var literal))
                {
                    tags.Add(literal);
                    body = next;
                }

                return tags.Count != 0 && body is Expr.Call { Function: AutoImportNames.Node } node
                    && MatchesVariables(node.Arguments, source) && owner.ResolvesErlangBif(node) ? tags : null;
            }

            void Wrap(
                IReadOnlyList<Term> tags,
                int registerTag,
                int source,
                int scratch
            )
            {
                owner.Op(BifOne, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Node, 1));
                owner.EmitTypedRegister(source, PidTypeBits, registerTag: registerTag);
                owner.Operand(XRegisterTag, scratch);
                for (int index = tags.Count - 1; index >= 0; index--)
                {
                    owner.EmitTupleHeader(XRegisterTag, 2, index == 0 ? 1 : scratch);
                    owner.LiteralOperand(tags[index]);
                    owner.Operand(XRegisterTag, scratch);
                }
            }
        }
    }
}

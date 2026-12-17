using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Two monitored identities share the outer tag. Test the reason
        // before the identity only within an ordered, overlap-free prefix.
        private Action<int>? ReadLinkedSignals(StateReceiver loop, Clause[] signals)
        {
            if (signals is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom tag },
                    Erlang.Pattern.Variable parent, Erlang.Pattern.Literal stop]
                    }],
                    Body: Expr.Call { Arguments: [Expr.Variable target] } clean
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal same,
                    Erlang.Pattern.Variable peer, Erlang.Pattern.Variable reason]
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call { Function: AutoImportNames.Exit, Arguments: [Expr.Variable channel, Expr.Variable sent] } propagate,
                        Expr.Call { Function: AutoImportNames.Exit, Arguments: [Expr.Variable raised] } raise
                    ]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal third,
                    Erlang.Pattern.Variable resource, Erlang.Pattern.Literal skip]
                    }], Body: var retry
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal fourth,
                    Erlang.Pattern.Variable failed, Erlang.Pattern.Variable detail]
                    }],
                    Body: Expr.Call { Function: AutoImportNames.Exit, Arguments.Count: 1 } terminate
                }]
                || !tag.Equals(same.Value) || !tag.Equals(third.Value) || !tag.Equals(fourth.Value)
                || parent.Name != loop.Parent.Name || peer.Name != parent.Name || !loop.Fresh(reason)
                || target.Name != loop.Resource || channel.Name != target.Name || resource.Name != target.Name
                || failed.Name != target.Name || sent.Name != reason.Name || raised.Name != reason.Name
                || !IsWildcard(detail) && !loop.Fresh(detail) || !loop.Repeats(retry)
                || !HasOrdinaryClosedTryTarget(clean) || !owner.ResolvesErlangBif(propagate)
                || !owner.ResolvesErlangBif(raise) || !owner.ResolvesErlangBif(terminate)
                || ReadCallArgumentConstructions(
                    terminate.Arguments,
                    -1,
                    new Dictionary<string, int>
                    {
                        [loop.Parent.Name] = MailboxFrame.Parent,
                        [loop.State.Alias!.Name] = MailboxFrame.State
                    },
                    inputs: new Dictionary<string, int>()
                ) is not { } plan)
            {
                return null;
            }

            return consume =>
            {
                int other = Label();
                int alternate = Label();
                EmitColumnComparison(1, tag, consume);
                EmitColumnComparison(0, stop.Value, other);
                EmitReceiveCompare(
                    2,
                    MailboxFrame.Parent,
                    alternate,
                    false
                );
                owner.instructions.WriteByte(RemoveMessage);
                ReloadOutgoingY(MailboxFrame.Resource, 0);
                EmitProtectedProjectionTail(clean, MailboxFrame.Size, location);
                Mark(other);
                EmitReceiveCompare(
                    2,
                    MailboxFrame.Parent,
                    alternate,
                    false
                );
                SaveOutgoingX(0, MailboxFrame.Catch);
                owner.instructions.WriteByte(RemoveMessage);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(MailboxFrame.Resource, 0);
                EmitRangeTrim(MailboxFrame.Size - 1, 1);
                var previous = EmitBranchCall(propagate with
                {
                    Module = ErlangModuleNames.Module
                }, location);
                ReloadOutgoingY(0, 0);
                EmitProtectedProjectionTail(raise with
                {
                    Module = ErlangModuleNames.Module
                }, 1, previous);
                Mark(alternate);
                EmitColumnComparison(
                    0,
                    skip.Value,
                    consume,
                    ExactNotEqualTest
                );
                EmitReceiveCompare(
                    2,
                    MailboxFrame.Resource,
                    consume,
                    false
                );
                EmitOwnedRecordHeap(plan.Constructions.Sum(item => item.HeapWords), 0);
                owner.instructions.WriteByte(RemoveMessage);
                EmitCallArgumentConstructions(plan, -1, heapChecked: true);
                EmitProtectedProjectionTail(terminate with
                {
                    Module = ErlangModuleNames.Module
                }, MailboxFrame.Size, location);
            };
        }
    }
}

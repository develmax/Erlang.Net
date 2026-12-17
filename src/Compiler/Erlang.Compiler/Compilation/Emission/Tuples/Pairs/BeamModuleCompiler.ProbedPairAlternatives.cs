using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProducedMembership(ImmediateAction Producer, Term Needle, Expr.Call Test);

        private ProducedMembership? ReadProducedMembership(Expr expression)
        {
            if (expression is not Expr.Call { Function: ListModuleNames.Member, Arguments: [var key, Expr.Call producer] } test
                || !BindColumnCall(ref test) || test.Module != ListModuleNames.Module || !TryFoldSourceConstant(key, out var needle)
                || ReadImmediateAction(producer) is not { } input)
            {
                return null;
            }

            return new(input, needle, test);
        }

        private BeamSourceLocation EmitProducedMembership(ProducedMembership test, BeamSourceLocation previous)
        {
            var at = EmitImmediateAction(test.Producer, previous);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(test.Needle, 0);

            return EmitBranchCall(test.Test, at);
        }

        private sealed record ProbedPairResult(
            ImmediateAction Probe,
            ImmediateAction Invoke,
            Atom Tag,
            Term? Hit,
            Term? Miss,
            Term Absent
        );

        private ProbedPairResult? ReadProbedPairResult(Expr body)
        {
            if (body is not Expr.Case
                {
                    Value: Expr.Call locate,
                    Clauses: [
                    {
                        Guard: { } test, Patterns: [Erlang.Pattern.Variable pid],
                        Body: Expr.Case
                        {
                            Value: Expr.Call query,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable value]
                                }], Body: var hit
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: var miss }
                                ]
                        }
                    },
                    { Guard: null, Patterns: [var wildcard], Body: var absent }
                    ]
                } || IsWildcard(pid) || pid.Name == value.Name || pid.Name == other.Name
                || !IsDirectStateBif(test, AutoImportNames.IsPid, pid.Name) || !IsEffectWildcard(wildcard)
                || ReadImmediateAction(locate) is not { } probe || ReadImmediateAction(query) is not { } invoke
                || !TryFoldSourceConstant(absent, out var fallback))
            {
                return null;
            }

            // Both a rebuilt {Tag,Value} and an unchanged catch-all input
            // can return the call's X0 without constructing a fresh tuple.
            Term? accepted = null;
            if (hit is not Expr.Tuple { Items: [Expr.Literal prefix, Expr.Variable field] }
                || !tag.Equals(prefix.Value) || IsWildcard(value) || field.Name != value.Name)
            {
                if (!TryFoldSourceConstant(hit, out var known))
                {
                    return null;
                }
                accepted = known;
            }

            Term? rejected = null;
            if (miss is not Expr.Variable original || IsWildcard(other) || original.Name != other.Name)
            {
                if (!TryFoldSourceConstant(miss, out var known))
                {
                    return null;
                }
                rejected = known;
            }

            return new(
                probe,
                invoke,
                tag,
                accepted,
                rejected,
                fallback
            );
        }

        private bool TryEmitProbedPairAlternatives(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 1
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable input]
                    }],
                    Body: Expr.Case
                    {
                        Value: var check,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                            Body: var taken
                        },
                        {
                            Guard: null, Patterns: [var any],
                            Body: Expr.Call { Arguments: [var prefix, Expr.Variable argument] } add
                        }
                            ]
                    }
                },
                    _, _, ..
                ] || IsWildcard(input) || input.Name != argument.Name || !IsEffectWildcard(any)
                || ReadProducedMembership(check) is not { } member || !TryFoldSourceConstant(taken, out var matched)
                || !TryFoldSourceConstant(prefix, out var key) || !HasOrdinaryClosedTryTarget(add))
            {
                return false;
            }
            var table = new SortedDictionary<Atom, ProbedPairResult>(MapKeyOrder);
            foreach (var row in function.Clauses.Skip(1))
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom atom }] }
                    || ReadProbedPairResult(row.Body) is not { } result || !table.TryAdd(atom, result))
                {
                    return false;
                }
            }

            int create = Label();
            int atoms = Label();
            owner.Op(IsTuple, LabelTag, atoms);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTaggedTuple, LabelTag, failure);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(tag);
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            var at = EmitProducedMembership(member, location);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, create);
            owner.EmitConstant(matched, 0);
            owner.EmitFrameReturn(1);
            Mark(create);
            EmitSavedRecordField(0, 1, 1);
            owner.EmitConstant(key, 0);
            EmitProtectedProjectionTail(add, 1, at);
            Mark(atoms);

            var cases = table.Reverse().Select(item => (item.Key, item.Value, Target: Label())).ToArray();
            owner.EmitMembershipSelect(0, failure, cases.Reverse().Select(item => ((Term)item.Key, item.Target)));
            foreach (var arm in cases)
            {
                var branch = arm.Value;
                int miss = Label();
                int absent = Label();
                Mark(arm.Target);
                EmitFrameAllocation(0, 0);
                at = EmitImmediateAction(branch.Probe, location);
                owner.Op(IsPid, LabelTag, absent);
                owner.Operand(XRegisterTag, 0);
                EmitImmediateAction(branch.Invoke, at);
                owner.EmitRecordTest(
                    miss,
                    XRegisterTag,
                    0,
                    branch.Tag,
                    2
                );
                ReturnResult(branch.Hit);
                Mark(miss);
                ReturnResult(branch.Miss);
                Mark(absent);
                ReturnResult(branch.Absent);
            }

            return true;

            void ReturnResult(Term? value)
            {
                if (value is not null)
                {
                    owner.EmitConstant(value, 0);
                }
                owner.EmitFrameReturn(0);
            }
        }
    }
}

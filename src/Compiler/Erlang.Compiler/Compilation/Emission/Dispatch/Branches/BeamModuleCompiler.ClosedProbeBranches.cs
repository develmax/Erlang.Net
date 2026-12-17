using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ImmediateAction(Expr.Call Call, Term[] Values);

        private ImmediateAction? ReadImmediateAction(
            Expr.Call call,
            IReadOnlyDictionary<string, Term>? bindings = null
        )
        {
            if (call.Arguments.Count >= FirstReservedXRegister || !BindColumnCall(ref call))
            {
                return null;
            }
            var values = new Term[call.Arguments.Count];
            for (int i = 0; i < values.Length; i++)
            {
                var argument = call.Arguments[i];
                if (AttributeLiteral.TryNormalizeConstant(argument, out var value, bindings))
                {
                    values[i] = value;
                    continue;
                }

                // A static external fun carries its MFA in the literal pool.
                // Never fold captures, dynamic MFA operands or ordinary calls.
                if (!LocalFunctionEntries.Walk(argument).Any(item => ReadExternalFunctionLiteral(item) is not null))
                {
                    return null;
                }
                var rewritten = BeamTargetedInlining.Rewrite(argument, item =>
                    ReadExternalFunctionLiteral(item) is { } external ? new Expr.Literal(external) : item);
                if (!AttributeLiteral.TryNormalizeConstant(rewritten, out var literal, bindings))
                {
                    return null;
                }
                values[i] = literal;
            }

            return new(call, values);
        }

        private BeamSourceLocation EmitImmediateAction(ImmediateAction action, BeamSourceLocation previous)
        {
            owner.EmitOrderedTailMoves([], action.Values.Select((value, index) => (index, value)).ToList());

            return EmitBranchCall(action.Call, previous);
        }

        private bool TryEmitClosedProbeBranches(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [{ Body: Expr.Case { Value: Expr.Call request } decision } row]
                || function.Arity > 1)
            {
                return false;
            }

            if (row is { Guard: null, Patterns: [] }
                && decision.Clauses is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }],
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable assigned, Value: var initial },
                                Expr.Case
                        {
                            Value: Expr.Call create,
                            Clauses: [
                            {
                                Guard: null,
                                Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                                Erlang.Pattern.Literal { Value: Atom accepted }, Erlang.Pattern.Variable data
                                            ]
                                }],
                                Body: Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Literal { Value: Atom expected },
                                    Value: Expr.Call { Arguments: [var identity, Expr.Variable payload] } confirm
                                } match
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable returned
                            }
                                    ]
                        }
                            ]
                    }
                },
                { Guard: null, Patterns: [var missing], Body: Expr.Literal fallback }
                ]
                && DistinctBindings(assigned, data) && DistinctBindings(assigned, other) && other.Name == returned.Name
                && payload.Name == data.Name && IsEffectWildcard(missing) && TryFoldSourceConstant(identity, out var argument)
                && AttributeLiteral.TryNormalizeConstant(initial, out var seed)
                && ReadImmediateAction(request) is { } probe
                && ReadImmediateAction(create, new Dictionary<string, Term> { [assigned.Name] = seed }) is { } next
                && BindColumnCall(ref confirm))
            {
                int done = Label();
                int idle = Label();
                int bad = Label();
                EmitFrameAllocation(0, 0);
                var at = EmitImmediateAction(probe, location);
                owner.EmitAtomTest(0, key.Name, idle);
                at = EmitImmediateAction(next, at);
                owner.EmitRecordTest(
                    done,
                    XRegisterTag,
                    0,
                    accepted,
                    2
                );
                owner.EmitTuplePart(0, 1, 1);
                owner.EmitConstant(argument, 0);
                at = EmitBranchCall(confirm, at);
                owner.EmitAtomTest(0, expected.Name, bad);
                Mark(done);
                owner.EmitFrameReturn(0);
                Mark(idle);
                owner.EmitConstant(fallback.Value, 0);
                owner.EmitFrameReturn(0);
                Mark(bad);
                if (match.SourceLine > 0 && match.SourceLine != at.Line)
                {
                    owner.EmitLine(new BeamSourceLocation(match.PreprocessorFile ?? location.File, match.SourceLine));
                }
                owner.Op(BadMatch, XRegisterTag, 0);

                return true;
            }

            if (row is not { Guard: { } test, Patterns: [Erlang.Pattern.Variable input] }
                || !IsDirectStateBif(test, AutoImportNames.IsAtom, input.Name)
                || decision.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable process], Guard: { } guard,
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable saved,
                            Value: Expr.Call { Arguments: [var receiver, Expr.Variable actual, var options] } perform
                        },
                                Expr.Case
                        {
                            Value: Expr.Call inspect,
                            Clauses: [
                            {
                                Guard: null, Patterns: [var nil], Body: Expr.Sequence
                                {
                                    Items: [var action, Expr.Literal]
                                }
                            },
                            { Guard: null, Patterns: [var nonempty], Body: Expr.Literal }
                                    ]
                        },
                                Expr.Variable result
                            ]
                    }
                },
                { Guard: null, Patterns: [var absent], Body: Expr.Literal noResult }
                ] || !DistinctBindings(input, process, saved) || actual.Name != input.Name || result.Name != saved.Name
                || !IsDirectStateBif(guard, AutoImportNames.IsPid, process.Name)
                || !IsEmptyListPattern(nil) || !IsEffectWildcard(nonempty) || !IsEffectWildcard(absent)
                || !TryFoldSourceConstant(receiver, out var target) || !TryFoldSourceConstant(options, out var parameter)
                || !BindColumnCall(ref perform) || ReadImmediateAction(request) is not { } lookup
                || ReadImmediateAction(inspect) is not { } query || UnwrapWildcardMatch(action) is not Expr.Call extra
                || ReadImmediateAction(extra) is not { } cleanup)
            {
                return false;
            }

            int restore = Label();
            int unavailable = Label();
            owner.Op(IsAtom, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            var previous = EmitImmediateAction(lookup, location);
            owner.Op(IsPid, LabelTag, unavailable);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(0, 1);
            owner.EmitConstant(parameter, 2);
            owner.EmitSlotKills([0]);
            owner.EmitConstant(target, 0);
            previous = EmitBranchCall(perform, previous);
            SaveOutgoingX(0, 0);
            previous = EmitImmediateAction(query, previous);
            owner.EmitNilTest(XRegisterTag, 0, restore);
            EmitImmediateAction(cleanup, previous);
            Mark(restore);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(unavailable);
            owner.EmitConstant(noResult.Value, 0);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}

using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // This is the outer pair returned by Erlang code, not the
        // opaque value produced by its constructor. A replaceable entry
        // cannot supply such a proof, even when its stub returns a pair.
        private bool ReturnsCheckedOuterPair(Expr.Call acquire, Atom tag)
        {
            if (!HasOrdinaryClosedTryTarget(acquire)
                || owner.OnLoadFunction is not null && owner.SourceModule?.DeclaredNifs is not { Count: > 0 })
            {
                return false;
            }

            var producer = localFunctions[(acquire.Function, acquire.Arguments.Count)];

            return !producer.IsInlineFailure && producer.Clauses.Count > 0 && producer.Clauses.All(row =>
            {
                var result = row.Body is Expr.Sequence { Items: [.., var last] } ? last : row.Body;

                return result is Expr.Tuple { Items: [Expr.Literal { Value: Atom status }, _] } && status.Equals(tag);
            });
        }

        private bool TryEmitAcquiredCallbackArguments(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: { } guard, Patterns: [Erlang.Pattern.Variable data, Erlang.Pattern.Variable options],
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom status }, Erlang.Pattern.Variable resource]
                            },
                            Value: Expr.Call { Arguments: [Expr.Literal key, Expr.Variable source] } acquire
                        },
                                Expr.Try
                        {
                            Clauses: [], Catches: [], Body: Expr.Call invoke, After: Expr.Call release
                        }
                            ]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable payload]
                    }]
                } direct
                ]
                || !DistinctBindings(data, options, resource) || !DistinctBindings(input, payload)
                || !IsDirectStateBif(guard, AutoImportNames.IsMap, options.Name)
                || source.Name != options.Name || !ReturnsCheckedOuterPair(acquire, status)
                || !MatchesVariables(invoke.Arguments, data, resource) || !BindColumnCall(ref invoke)
                || !MatchesVariables(release.Arguments, resource) || !BindColumnCall(ref release)
                || ReadPreparedCallbackBody(direct.Body, input, payload) is not { } prepare)
            {
                return false;
            }

            int other = Label();
            int cleanup = Label();
            EmitProjectionTest(IsMap, 1, other);
            EmitFrameAllocation(2, 3);
            owner.EmitSlotKills([0, 2]);
            SaveOutgoingX(0, 1);
            owner.EmitConstant(key.Value, 0);
            var at = EmitBranchCall(acquire, location);
            EmitRangeProjection(0, 1, 0);
            owner.Op(TryEnter, YRegisterTag, 2);
            owner.Operand(LabelTag, cleanup);
            owner.EmitOrderedTailMoves(
                [],
                [],
                [(0, 1), (1, 0)],
                [1]
            );
            at = EmitBranchCall(invoke, at);
            SaveOutgoingX(0, 1);
            EmitAcquiredCleanup(
                release,
                at,
                cleanup,
                known: null,
                finish: null
            );

            Mark(other);
            EmitDetailRecordTest(
                1,
                2,
                tag,
                failure
            );
            prepare();

            return true;
        }

        private bool BindPreparedUnary(ref Expr.Call call)
        {
            // A static unary remote call can be emitted directly here.
            // No property of its result is assumed.
            return call is { DynamicRemote: false, Module: not null, Arguments.Count: 1 }
                || BindColumnCall(ref call);
        }

        private Action? ReadPreparedCallbackBody(
            Expr body,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable payload
        )
        {
            Expr result = body is Expr.Sequence { Items: [.., var last] } ? last : body;
            if (result is not Expr.Call
                {
                    Arguments: [Expr.FunctionReference callback, Expr.Variable resource, var value]
                } dispatch
                || resource.Name != payload.Name || !entries.TryGetValue((callback.Name, callback.Arity), out int target)
                || !TryResolveOrdinaryCallTarget(dispatch, out var module))
            {
                return null;
            }

            var tail = new EntryCall(
                dispatch,
                module,
                [],
                []
            );
            if (body is Expr.Call && value is Expr.Call direct && MatchesVariables(direct.Arguments, input)
                && BindPreparedUnary(ref direct))
            {
                return () =>
                {
                    owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
                    owner.EmitClosureHeap(0, 2, 1);
                    SaveOutgoingX(1, 1);
                    owner.EmitDeclaredFunctionReference(
                        callback,
                        target,
                        0,
                        YRegisterTag
                    );
                    var at = EmitBranchCall(direct, location);
                    owner.EmitTuplePart(
                        1,
                        1,
                        1,
                        YRegisterTag
                    );
                    owner.EmitOrderedTailMoves([(2, 0)], [], [(0, 0)]);
                    EmitPreparedFrameTail(tail, at, 2);
                };
            }

            if (body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable prepared,
                        Value: Expr.Case
                        {
                            Value: Expr.Call convert,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Nil }
                                            or Erlang.Pattern.List { Items: [], Tail: null }],
                                Body: var empty
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable original], Body: Expr.Variable returned }
                                ]
                        }
                    },
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Literal { Value: Atom expected },
                        Value: Expr.Call { Arguments: [Expr.Variable handle, Expr.Call measure] } validate
                    } check,
                        _
                    ]
                }
                || !DistinctBindings(
                    input,
                    payload,
                    prepared,
                    original
                ) || original.Name != returned.Name
                || value is not Expr.Variable item || item.Name != prepared.Name || handle.Name != payload.Name
                || !TryFoldSourceConstant(empty, out var alternative)
                || !MatchesVariables(convert.Arguments, input) || !BindPreparedUnary(ref convert)
                || !MatchesVariables(measure.Arguments, prepared) || !BindPreparedUnary(ref measure)
                || !BindActionCall(ref validate))
            {
                return null;
            }

            return () =>
            {
                int nonempty = Label();
                int join = Label();
                int failed = Label();
                EmitGeneralFrame(2, 1, 2);
                SaveOutgoingX(1, 1);
                var at = EmitBranchCall(convert, location);
                EmitProjectionTest(IsNil, 0, nonempty);
                owner.EmitConstant(alternative, 0, YRegisterTag);
                JumpTo(join);
                Mark(nonempty);
                SaveOutgoingX(0, 0);
                Mark(join);
                ReloadOutgoingY(0, 0);
                at = EmitBranchCall(measure, at);
                EmitSavedReplyField(
                    1,
                    1,
                    YRegisterTag,
                    1
                );
                owner.EmitOrderedTailMoves([(1, 0)], [], [(0, 1)]);
                at = EmitBranchCall(validate, at);
                owner.EmitAtomTest(0, expected.Name, failed);
                owner.EmitClosureAllocation(0, 0, 1);
                owner.EmitDeclaredFunctionReference(callback, target, 0);
                owner.EmitOrderedTailMoves([], [], [(1, 1), (2, 0)]);
                EmitPreparedFrameTail(tail, at, 2);
                Mark(failed);
                if (check.SourceLine != 0 && check.SourceLine != at.Line)
                {
                    owner.EmitLine(new(check.PreprocessorFile ?? at.File, check.SourceLine));
                }

                owner.Op(BadMatch, XRegisterTag, 0);
            };
        }
    }
}

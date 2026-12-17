using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitOptionCallback(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return TryEmitTwoCaptureCall(function)
                || TryEmitLeadingOptionDispatch(function, failure);
        }

        private bool TryEmitTwoCaptureCall(FunctionDefinition function)
        {
            if (!function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper
                || function.RecursiveGenerator is not
                {
                    Qualifiers: [ComprehensionQualifier.Generator { Strict: false, Pattern: Erlang.Pattern.Variable input }],
                    Items: [Expr.Call call]
                }
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable first, Erlang.Pattern.Variable second],
                    Body: Expr.List
                    {
                        Items: [Expr.Call mapped], Tail: Expr.Call { Module: null, DynamicRemote: false } again
                    }
                }
                || !DistinctBindings(
                    head,
                    tail,
                    first,
                    second
                ) || input.Name != head.Name
                || again.Function != function.Name || !MatchesVariables(
                    again.Arguments,
                    tail,
                    first,
                    second
                )
                || mapped.Function != call.Function || !entries.TryGetValue((function.Name, function.Arity), out int recurse))
            {
                return false;
            }

            Atom? method = null;
            if (mapped is
                {
                    DynamicRemote: true, Arguments: [Expr.Variable receiver, Expr.Literal { Value: Atom member },
                        Expr.List { Tail: null, Items: var args }]
                } && IsExpandedApply(mapped) && receiver.Name == second.Name && MatchesVariables(args, head, first))
            {
                method = member;
            }
            else if (mapped.Module is not null || !TryResolveOrdinaryCallTarget(mapped, out _)
                || !MatchesVariables(
                    mapped.Arguments,
                    head,
                    first,
                    second
                ))
            {
                return false;
            }

            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(function.Arity, function.Arity);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            if (method is null)
            {
                EmitBranchCall(mapped, location);
            }
            else
            {
                owner.EmitConstant(method, 3);
                owner.EmitCallLine(mapped, location);
                owner.Op(DynamicApply, BeamWire.UnsignedTag, 2);
            }

            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(2, 1);
            SaveOutgoingX(0, 2);
            ReloadOutgoingY(1, 2);
            EmitRangeTrim(2, 1);
            owner.MoveToX0(XRegisterTag, 3);
            if (CallLocation(mapped, location) != location)
            {
                owner.EmitLine(location);
            }

            owner.EmitRecursiveCons(recurse, function.Arity);
            EmitRecursiveListMappingEnd(function, empty);

            return true;
        }

        private sealed record OptionCallback(
            Atom Tag,
            Expr.Call? Transform,
            Atom? Method,
            Expr.Call Finish,
            byte Test,
            Atom? Record,
            int Arity,
            bool TestModule
        );

        private OptionCallback? ReadLeadingOptionBody(
            Clause row,
            Erlang.Pattern.Variable options,
            Erlang.Pattern.Variable version,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable? module,
            bool direct
        )
        {
            Erlang.Pattern.Variable[] parameters = module is null ? [options, version, input] : [options, version, input, module];
            if (!DistinctBindings(parameters))
            {
                return null;
            }

            bool testModule = false;
            Expr? guard = row.Guard;
            if (module is not null && guard is Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var left, Right: var right }
                && IsUnaryEntryTest(left, AutoImportNames.IsAtom, module))
            {
                guard = right;
                testModule = true;
            }

            byte test = 0;
            Atom? tag = null;
            int arity = 0;
            if (guard is not null)
            {
                if (IsUnaryEntryTest(guard, AutoImportNames.IsTuple, input))
                {
                    test = IsTuple;
                }
                else if (IsUnaryEntryTest(guard, AutoImportNames.IsList, input))
                {
                    test = IsList;
                }
                else if (owner.ReadRecordTest(guard) is (Expr.Variable variable, var record, int size) && variable.Name == input.Name)
                {
                    test = IsTaggedTuple;
                    tag = record;
                    arity = size;
                }
                else
                {
                    return null;
                }
            }

            Expr body = row.Body;
            Erlang.Pattern.Variable? result = null;
            Expr.Call? mapping = null;
            if (!direct && body is Expr.Sequence
                {
                    Items: [Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable id, Value: Expr.Call { Module: null, DynamicRemote: false } map
                    }, var continuation]
                })
            {
                if (!DistinctBindings([.. parameters, id]) || !entries.ContainsKey((map.Function, map.Arguments.Count))
                    || !(module is null ? MatchesVariables(map.Arguments, input, version)
                        : MatchesVariables(
                            map.Arguments,
                            input,
                            version,
                            module
                        )))
                {
                    return null;
                }

                body = continuation;
                result = id;
                mapping = map;
            }

            if (body is not Expr.Tuple
                {
                    Items: [Expr.Literal { Value: Atom status }, Expr.Call
                    {
                        Function: AutoImportNames.TermToBinary, DynamicRemote: false, Arguments: [var value, Expr.Variable config]
                    } pack]
                }
                || !owner.ResolvesErlangBif(pack) || config.Name != options.Name)
            {
                return null;
            }

            Atom? method = null;
            if (direct || mapping is not null)
            {
                if (value is not Expr.Variable source || source.Name != (result ?? input).Name)
                {
                    return null;
                }
            }
            else if (value is Expr.Call transform)
            {
                IReadOnlyList<Expr> arguments = transform.Arguments;
                if (module is not null && IsExpandedApply(transform) && arguments is [
                    Expr.Variable receiver, Expr.Literal { Value: Atom member }, Expr.List { Tail: null } list]
                    && receiver.Name == module.Name)
                {
                    method = member;
                    arguments = list.Items;
                }
                else if (module is not null || !TryResolveOrdinaryCallTarget(transform, out _))
                {
                    return null;
                }

                if (!MatchesVariables(arguments, input, version) && (testModule || !MatchesVariables(arguments, input)))
                {
                    return null;
                }

                mapping = transform;
            }
            else
            {
                return null;
            }

            return new(
                status,
                mapping,
                method,
                pack,
                test,
                tag,
                arity,
                testModule
            );
        }

        private bool TryEmitLeadingOptionDispatch(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom skip }, var ignored] }],
                        Tail: Erlang.Pattern.Variable next
                    }, Erlang.Pattern.Variable firstVersion, Erlang.Pattern.Variable firstInput],
                    Body: Expr.Call { Module: null, DynamicRemote: false } recur
                },
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Atom shorthand }], Tail: Erlang.Pattern.Variable options },
                        Erlang.Pattern.Variable version, Erlang.Pattern.Variable data]
                } plain,
                {
                    Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom option }, Erlang.Pattern.Variable module] }],
                        Tail: Erlang.Pattern.Variable parameters
                    }, Erlang.Pattern.Variable revision, Erlang.Pattern.Variable input]
                } custom,
                { Patterns: [Erlang.Pattern.Variable all, Erlang.Pattern.Variable standardVersion, Erlang.Pattern.Variable original] } standard,
                ..]
                || !IsWildcard(ignored) || !DistinctBindings(next, firstVersion, firstInput)
                || !MatchesVariables(
                    recur.Arguments,
                    next,
                    firstVersion,
                    firstInput
                ) || recur.Function != function.Name
                || !entries.ContainsKey((function.Name, function.Arity)) || skip.Equals(option)
                || ReadLeadingOptionBody(
                    plain,
                    options,
                    version,
                    data,
                    null,
                    false
                ) is not { } fixedCall
                || ReadLeadingOptionBody(
                    custom,
                    parameters,
                    revision,
                    input,
                    module,
                    false
                ) is not { } variableCall
                || ReadLeadingOptionBody(
                    standard,
                    all,
                    standardVersion,
                    original,
                    null,
                    true
                ) is not { } final
                || fixedCall.Test != final.Test || variableCall.Test != final.Test
                || fixedCall.Arity != final.Arity || variableCall.Arity != final.Arity
                || !Equals(fixedCall.Record, final.Record) || !Equals(variableCall.Record, final.Record)
                || variableCall.TestModule && variableCall.Method is null)
            {
                return false;
            }

            Term? literal = null;
            if (function.Clauses.Count > 4 && (function.Clauses.Count != 5 || function.Clauses[^1] is not { Guard: null } last
                || !HasUnconditionalParameters(last) || !TryFoldSourceConstant(last.Body, out literal)))
            {
                return false;
            }

            int repeat = Label();
            int dynamicBranch = Label();
            int atom = Label();
            int fallback = Label();
            int invalid = literal is null ? failure : Label();
            EmitProjectList(
                0,
                3,
                4,
                fallback
            );
            EmitProjectionTest(IsTuple, 3, atom);
            owner.Op(TestArity, LabelTag, fallback);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(3, 0, 5);
            EmitLiteralBranches(
                5,
                fallback,
                (skip, repeat),
                (option, dynamicBranch)
            );
            Mark(repeat);
            owner.MoveToX0(XRegisterTag, 4);
            EmitPreparedTail(recur, location);

            Mark(dynamicBranch);
            EmitGuard(variableCall);
            if (variableCall.TestModule)
            {
                owner.EmitTuplePart(3, 1, 3);
                EmitProjectionTest(IsAtom, 3, fallback);
            }

            EmitTransform(variableCall, true);
            Mark(atom);
            owner.EmitAtomTest(3, shorthand.Name, fallback);
            EmitGuard(fixedCall);
            EmitTransform(fixedCall, false);
            Mark(fallback);
            EmitGuard(final);
            EmitFrameAllocation(3, 0);
            owner.EmitOrderedTailMoves([(1, 0), (0, 2)], []);
            EmitResult(final, location);
            if (literal is not null)
            {
                Mark(invalid);
                owner.EmitLiteralReturn(literal);
            }

            return true;

            void EmitGuard(OptionCallback plan)
            {
                if (plan.Record is { } record)
                {
                    EmitDetailRecordTest(
                        2,
                        plan.Arity,
                        record,
                        invalid
                    );
                }
                else if (plan.Test != 0)
                {
                    EmitProjectionTest(plan.Test, 2, invalid);
                }
            }

            void EmitTransform(OptionCallback plan, bool fromTuple)
            {
                EmitFrameAllocation(5, 1);
                SaveOutgoingX(4, 0);
                var call = plan.Transform!;
                var at = CallLocation(call, location);
                if (!fromTuple)
                {
                    owner.MoveToX0(XRegisterTag, 2);
                }
                else if (plan.TestModule)
                {
                    owner.MoveToX0(XRegisterTag, 2);
                    owner.MoveRegister(
                        XRegisterTag,
                        3,
                        XRegisterTag,
                        2
                    );
                    owner.EmitConstant(plan.Method!, 3);
                }
                else
                {
                    owner.EmitTuplePart(3, 1, 0);
                    if (plan.Method is not null && call.Arguments[2] is Expr.List { Items.Count: 1 })
                    {
                        owner.EmitOrderedTailMoves([(1, 0), (0, 2)], [(2, plan.Method)]);
                    }
                    else
                    {
                        if (plan.Method is not null)
                        {
                            owner.EmitConstant(plan.Method, 3);
                        }

                        owner.Op(Swap, XRegisterTag, 0);
                        owner.Operand(XRegisterTag, 2);
                    }
                }

                if (plan.Method is null)
                {
                    EmitBranchCall(call, location);
                }
                else
                {
                    owner.EmitCallLine(call, location);
                    owner.Op(DynamicApply, BeamWire.UnsignedTag, ((Expr.List)call.Arguments[2]).Items.Count);
                }

                ReloadOutgoingY(0, 1);
                EmitRangeTrim(1, 0);
                EmitResult(plan, at);
            }

            void EmitResult(OptionCallback plan, BeamSourceLocation previous)
            {
                EmitBranchCall(plan.Finish, previous);
                EmitOwnedRecordHeap(3, 1);
                EmitWrappingPair(plan.Tag, 0);
                owner.EmitFrameReturn(0);
            }
        }
    }
}

using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record MappedConstant(Term Key, Term Result, Expr.Call Loop);

        private sealed record ConstantListExpansion(MappedConstant Product, MappedConstant[] Atoms, Expr.Call Preserve);

        private ConstantListExpansion? ReadConstantListExpansion(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                { Guard: null, Patterns: [var empty], Body: var nil },
                _, _, _, ..,
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable first], Tail: Erlang.Pattern.Variable tail
                    }], Body: Expr.List
                    {
                        Items: [Expr.Variable head],
                        Tail: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable next] } keep
                    }
                }
            ] || !IsEmptyListPattern(empty) || !IsNilExpression(nil) || !DistinctBindings(first, tail)
                || first.Name != head.Name || tail.Name != next.Name || keep.Function != function.Name)
            {
                return null;
            }

            MappedConstant? product = null;
            var atoms = new SortedDictionary<Atom, MappedConstant>(AtomDispatchOrder);
            foreach (var branch in function.Clauses.Skip(1).SkipLast(1))
            {
                if (branch is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List { Items: [var pattern], Tail: Erlang.Pattern.Variable rest }],
                        Body: Expr.List
                        {
                            Items: [var value], Tail: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable suffix] } loop
                        }
                    } || IsWildcard(rest) || rest.Name != suffix.Name || loop.Function != function.Name
                    || ReadClosedTuplePatternLiteral(pattern) is not { } literal || !AttributeLiteral.TryNormalizeConstant(value, out var item))
                {
                    return null;
                }

                var row = new MappedConstant(literal, item, loop);
                if (literal is TupleTerm && product is null)
                {
                    product = row;
                }
                else if (literal is not Atom atom || !atoms.TryAdd(atom, row))
                {
                    return null;
                }
            }

            return product is null ? null : new(product, atoms.Values.Reverse().ToArray(), keep);
        }

        private bool TryEmitConstantListExpansion(FunctionDefinition function)
        {
            if (ReadConstantListExpansion(function) is not { } plan)
            {
                return false;
            }

            int info = owner.nextLabel - 2;
            int scalar = Label();
            var rows = plan.Atoms.Select(item => (Branch: item, Start: Label())).ToArray();
            int forward = Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.Op(ExactEqualTest, LabelTag, scalar);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(plan.Product.Key);
            Build(plan.Product);
            Mark(scalar);
            EmitAtomMatrixSelection(1, forward, rows.Reverse().Select(row => ((Atom)row.Branch.Key, row.Start)));
            foreach (var (item, start) in rows)
            {
                Mark(start);
                Build(item);
            }
            Mark(forward);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            EmitBranchCall(plan.Preserve, location);
            ReturnSavedHead();
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, info);
            owner.instructions.WriteByte(Return);

            return true;

            void Build(MappedConstant item)
            {
                EmitFrameAllocation(1, 0);
                EmitBranchCall(item.Loop, location);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitBranchCons(() => owner.LiteralOperand(item.Result), 0, 0);
                owner.EmitFrameReturn(0);
            }
        }

        private sealed record PairCriterion(
            Atom Key,
            Expr.Call? Member,
            Term? Domain,
            Atom[]? Atoms,
            Expr.Call Continue
        );

        private sealed record PairCriteria(PairCriterion[] Tests, Atom Pass, Atom Reject);

        private PairCriteria? ReadPairCriteria(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                { Guard: null, Patterns: [var nil], Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } pass } },
                    _, _, ..,
                { Guard: null, Patterns: [var any], Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } reject } }
                ] || !IsEmptyListPattern(nil) || !IsEffectWildcard(any))
            {
                return null;
            }

            var tests = new SortedDictionary<Atom, PairCriterion>(AtomDispatchOrder);
            foreach (var row in function.Clauses.Skip(1).SkipLast(1))
            {
                if (row.Patterns is not [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable item] }],
                        Tail: Erlang.Pattern.Variable tail
                    }] || !DistinctBindings(item, tail))
                {
                    return null;
                }

                Expr yes = row.Body;
                Expr.Call? member = null;
                Term? domain = null;
                Atom[]? atoms = null;
                if (row.Guard is null)
                {
                    if (row.Body is not Expr.Case
                        {
                            Value: Expr.Call
                            {
                                Module: ListModuleNames.Module, DynamicRemote: false, Function: ListModuleNames.Member,
                                Arguments: [Expr.Variable argument, var allowed]
                            } check
                        } decision || argument.Name != item.Name || !AttributeLiteral.TryNormalizeConstant(allowed, out domain)
                        || !ReadBooleanBranches(decision, out yes, out var no) || no is not Expr.Literal refusal || !refusal.Value.Equals(reject))
                    {
                        return null;
                    }
                    member = check;
                }
                else if (!IsDirectStateBif(row.Guard, AutoImportNames.IsBoolean, item.Name))
                {
                    var keys = new List<Atom>();
                    if (!ReadAtomGuardKeys(row.Guard, item.Name, keys) || keys.Count < 2 || keys.Count != keys.Distinct().Count())
                    {
                        return null;
                    }
                    atoms = keys.OrderBy(atom => atom, AtomDispatchOrder).ToArray();
                }

                if (yes is not Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable rest] } next
                    || tail.Name != rest.Name || function.Name != next.Function || !tests.TryAdd(key, new(
                        key,
                        member,
                        domain,
                        atoms,
                        next
                    )))
                {
                    return null;
                }
            }

            return new(tests.Values.Reverse().ToArray(), pass, reject);
        }

        private bool TryEmitPairCriteria(FunctionDefinition function)
        {
            if (ReadPairCriteria(function) is not { } plan)
            {
                return false;
            }

            bool seeded = false;
            bool proper = HasOnlyLocalCalls(
                function,
                1,
                (caller, call) =>
            {
                if (plan.Tests.Any(item => ReferenceEquals(item.Continue, call)))
                {
                    return true;
                }
                if (call.Arguments is not [Expr.Variable actual] || caller.Clauses is not [
                    {
                        Guard: null, Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable mapped,
                                Value: Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 1 } expand
                            },
                            Expr.Case { Value: Expr.Call test }
                        ]
                        }
                    }
                ] || !ReferenceEquals(call, test) || mapped.Name != actual.Name
                    || !localFunctions.TryGetValue((expand.Function, 1), out var producer)
                    || owner.IsDeclaredNative((expand.Function, 1)) || ReadConstantListExpansion(producer) is null)
                {
                    return false;
                }

                seeded = true;

                return true;
            }
            ) && seeded;

            var arms = plan.Tests.Select(row => (Item: row, Label: Label(), Extra: row.Member is null && row.Atoms is null ? 0 : Label())).ToArray();
            int reject = Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitTupleArityGuard(1, 2, reject);
            owner.EmitTuplePart(1, 0, 2);
            owner.EmitTuplePart(1, 1, 1);
            EmitAtomMatrixSelection(2, reject, arms.Reverse().Select(row => (row.Item.Key, row.Label)));
            foreach (var (item, start, extra) in arms)
            {
                Mark(start);
                if (item.Member is { } member)
                {
                    EmitFrameAllocation(2, 1);
                    SaveOutgoingX(0, 0);
                    owner.MoveToX0(XRegisterTag, 1);
                    owner.EmitConstant(item.Domain!, 1);
                    var at = EmitBranchCall(member, location);
                    owner.EmitAtomTest(0, ErlangBooleanAtoms.True, extra);
                    ReloadOutgoingY(0, 0);
                    EmitPreparedFrameTail(new EntryCall(
                        item.Continue,
                        null,
                        [],
                        []
                    ), at, 1);
                    Mark(extra);
                    owner.EmitConstant(plan.Reject, 0);
                    owner.EmitFrameReturn(1);
                    continue;
                }
                if (item.Atoms is { } keys)
                {
                    EmitAtomMatrixSelection(1, reject, keys.Select(key => (key, extra)));
                    Mark(extra);
                }
                else
                {
                    owner.Op(IsBoolean, LabelTag, reject);
                    owner.Operand(XRegisterTag, 1);
                }
                EmitRegisterTailTarget(item.Continue, 1);
            }

            Mark(reject);
            owner.EmitConstant(plan.Reject, 0);
            owner.instructions.WriteByte(Return);
            Mark(empty);
            if (!proper)
            {
                owner.EmitNilTest(XRegisterTag, 0, reject);
            }
            owner.EmitConstant(plan.Pass, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitCheckedPairEffects(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable options, Value: var transform },
                        Expr.Case
                        {
                            Value: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable argument] } test,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                        Expr.Call { Arguments: [Expr.Fun { SelfName: null } callback, Expr.Variable items] } effect, var ok
                                    ]
                                }
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: var error }
                            ]
                        }
                    ]
                    }
                }
            ] || !DistinctBindings(input, options) || options.Name != argument.Name || options.Name != items.Name
                || ReadProjectionChain(transform, input.Name) is not { Length: > 0 } chain
                || !localFunctions.TryGetValue((test.Function, 1), out var check) || ReadPairCriteria(check) is null
                || ClosureCaptures.Capture(callback, new Dictionary<string, Term> { [input.Name] = Nil.Value, [options.Name] = Nil.Value }).Count != 0
                || !AttributeLiteral.TryNormalizeConstant(ok, out var accepted) || !AttributeLiteral.TryNormalizeConstant(error, out var rejected)
                || !TryResolveOrdinaryCallTarget(effect, out var target))
            {
                return false;
            }

            int denied = Label();
            EmitGeneralFrame(1, 0, 1);
            var at = EmitProjectionChain(chain);
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(test, at);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, denied);
            owner.EmitClosureAllocation(0, 0, 1);
            EmitGeneralClosure(callback, heapChecked: true);
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(1, 0);
            EmitBranchCall(effect with { Module = target }, at);
            owner.EmitConstant(accepted, 0);
            owner.EmitFrameReturn(0);
            Mark(denied);
            owner.EmitConstant(rejected, 0);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}

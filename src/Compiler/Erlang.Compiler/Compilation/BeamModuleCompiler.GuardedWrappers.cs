using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitGuardedWrappers(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.IsInlineFailure)
            {
                return false;
            }
            if (function.Arity == 1)
            {
                return TryEmitClosedConversion(function);
            }

            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable original, Erlang.Pattern.Literal { Value: Atom off }],
                    Body: Expr.Variable same
                },
                {
                    Patterns: [Erlang.Pattern.Variable list, Erlang.Pattern.Literal { Value: Atom on }], Guard: var listGuard,
                    Body: Expr.Case { Value: Expr.Call checkList } one
                },
                {
                    Patterns: [Erlang.Pattern.Variable binary, Erlang.Pattern.Literal { Value: Atom active }], Guard: var binaryGuard,
                    Body: Expr.Case { Value: Expr.Call checkBinary } two
                }]
                || IsWildcard(original) || IsWildcard(list) || IsWildcard(binary) || original.Name != same.Name
                || on.Name != active.Name || CompareAtoms(off, on) >= 0
                || !IsUnaryBif(listGuard, AutoImportNames.IsList, list) || !IsUnaryBif(binaryGuard, AutoImportNames.IsBinary, binary)
                || !MatchesVariables(checkList.Arguments, list) || !MatchesVariables(checkBinary.Arguments, binary)
                || !TryResolveOrdinaryCallTarget(checkList, out _) || !TryResolveOrdinaryCallTarget(checkBinary, out _)
                || !HasBooleanExit(checkList, []) || !HasBooleanExit(checkBinary, [])
                || !ReadBooleanBranches(one, out var expanded, out var skip) || !ReadBooleanBranches(two, out var encoded, out var bypass)
                || expanded is not Expr.Binary
                {
                    Operator: ErlangOperators.Append, Left: Expr.List
                    {
                        Items: [Expr.Literal prefix],
                        Tail: Expr.Variable source
                    }, Right: Expr.Literal suffix
                } append
                || source.Name != list.Name || skip is not Expr.Variable plain || plain.Name != list.Name
                || bypass is not Expr.Variable unchanged || unchanged.Name != binary.Name || encoded is not Expr.Bits bits
                || bits.Segments.Any(segment => segment.IsStringLiteral && segment.Value is not Expr.Literal))
            {
                return false;
            }

            List<BinaryConstructionSegment> segments;
            try
            {
                segments = ReadBinaryConstruction(bits);
            }
            catch (NotSupportedException)
            {
                return false;
            }

            if (segments.Count < 2 || segments.Any(segment => segment.PartialBitLength.HasValue)
                || segments.Where(segment => segment.Bytes is null).ToArray() is not
                [
                    {
                        Kind: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit, Value: Expr.Variable input,
                        Size: Expr.Literal { Value: Atom { Name: BitSizeAtoms.All } }
                    }] || input.Name != binary.Name)
            {
                return false;
            }

            int enabled = Label();
            int alternate = Label();
            int keep = Label();
            int disabled = Label();
            owner.EmitMembershipSelect(1, failure, [(off, disabled), (on, enabled)]);
            Mark(enabled);
            owner.Op(IsList, LabelTag, alternate);
            owner.Operand(XRegisterTag, 0);
            var at = Test(checkList);
            owner.EmitConstant(suffix.Value, 1);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 0);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.LiteralOperand(prefix.Value), 0, 0);
            owner.EmitFrameReturn(0);
            Mark(alternate);
            owner.Op(IsBinary, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            at = Test(checkBinary);
            EmitBinaryConstructionHeader(
                bits,
                segments,
                0,
                null,
                at
            );
            foreach (var segment in segments)
            {
                if (!EmitBinaryConstructionSegment(segment))
                {
                    owner.EmitTypedRegister(
                        0,
                        MatchableTypeBits,
                        registerTag: YRegisterTag,
                        unit: BitSyntaxDefaults.BinaryUnit
                    );
                    owner.LiteralOperand(((Expr.Literal)segment.Size).Value);
                }
            }
            owner.EmitFrameReturn(1);
            Mark(keep);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(disabled);
            owner.instructions.WriteByte(Return);

            return true;

            BeamSourceLocation Test(Expr.Call predicate)
            {
                EmitBranchFrame(1, 0);
                var previous = EmitBranchCall(predicate, location);
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, keep);

                return previous;
            }
        }

        private bool TryEmitClosedConversion(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable binary], Guard: var guard, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable converted, Value: Expr.Call convert },
                        Expr.Call { Module: null, DynamicRemote: false } recur]
                    }
                },
                {
                    Patterns: [Erlang.Pattern.Variable list], Guard: var listGuard, Body: Expr.Case
                    {
                        Value: Expr.Call parse, Clauses: var results
                    } decision
                }]
                || !DistinctBindings(binary, converted) || IsWildcard(list) || results.Count < 2
                || !IsUnaryBif(guard, AutoImportNames.IsBinary, binary) || !IsUnaryBif(listGuard, AutoImportNames.IsList, list)
                || !IsUnaryBif(convert, AutoImportNames.BinaryToList, binary)
                || recur.Function != function.Name || !MatchesVariables(recur.Arguments, converted)
                || !MatchesVariables(parse.Arguments, list) || !TryResolveOrdinaryCallTarget(parse, out _)
                || !TryResolveOrdinaryCallTarget(recur, out _) || owner.IsDeclaredNative((function.Name, 1)))
            {
                return false;
            }

            var arms = new Dictionary<Atom, Term>();
            foreach (var result in results)
            {
                if (result is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom tag }, var ignored]
                        }], Body: Expr.Literal value
                    }
                    || !IndependentVariables([ignored], list) || !arms.TryAdd(tag, value.Value))
                {
                    return false;
                }
            }

            bool seen = false;
            if (!HasOnlyLocalCalls(
                function,
                1,
                (caller, call) =>
                {
                    if (ReferenceEquals(call, recur))
                    {
                        return true;
                    }
                    if (call.Arguments[0] is not Expr.Variable argument || argument.Name == VariableScopeNames.Wildcard)
                    {
                        return false;
                    }
                    var clause = caller.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, call));
                    if (clause?.Patterns.OfType<Erlang.Pattern.Variable>().FirstOrDefault(value => value.Name == argument.Name) is not { } input
                        || !(IsUnaryBif(clause.Guard, AutoImportNames.IsBinary, input)
                            || IsUnaryBif(clause.Guard, AutoImportNames.IsList, input)))
                    {
                        return false;
                    }

                    seen = true;

                    return true;
                }
            ) || !seen)
            {
                return false;
            }

            int asList = Label();
            var choices = arms.OrderByDescending(pair => pair.Key, Comparer<Atom>.Create(CompareAtoms))
                .Select(pair => (pair.Key, pair.Value, Entry: Label())).ToArray();
            int invalid = Label();
            owner.Op(IsBinary, LabelTag, asList);
            owner.EmitTypedRegister(0, ProperListTypeBits | MatchableTypeBits, unit: BitSyntaxDefaults.BinaryUnit);
            EmitFrameAllocation(1, 0);
            EmitBranchTail(recur, 0, EmitBranchCall(convert, location));
            Mark(asList);
            EmitFrameAllocation(1, 0);
            var at = EmitBranchCall(parse, location);
            owner.EmitTupleCheck(0, 2, invalid);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitMembershipSelect(1, invalid, choices.Reverse().Select(pair => ((Term)pair.Key, pair.Entry)));
            foreach (var choice in choices)
            {
                Mark(choice.Entry);
                owner.EmitConstant(choice.Value, 0);
                owner.EmitFrameReturn(0);
            }
            Mark(invalid);
            if (CaseSourceLocation(decision) is { } where && at != where)
            {
                owner.EmitLine(where);
            }
            owner.Op(CaseEnd, XRegisterTag, 0);

            return true;
        }
    }
}

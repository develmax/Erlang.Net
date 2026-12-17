using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedDropHead(FunctionDefinition function, int failure)
        {
            if (function.Arity != 3 || !CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable, Erlang.Pattern.Variable] first, Body: var empty },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable source, MapPattern
                    {
                        Fields: [
                        { Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Variable projected }]
                    },
                        Erlang.Pattern.Variable argument], Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable predicate, Value: Expr.Fun { SelfName: null, Clauses: [{ Patterns.Count: 1 }] } fun },
                        Expr.Case
                            {
                                Value: Expr.Call
                                {
                                    Module: ListModuleNames.Module, Function: ListModuleNames.DropWhile,
                                    DynamicRemote: false, Arguments: [Expr.Variable invoked, Expr.Variable input]
                                } call, Clauses: [
                                { Guard: null, Patterns: [var none], Body: var absent },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: { } rest }],
                                    Body: Expr.Variable value
                                }]
                            }]
                        }
                }]
                || !IsEmptyListPattern(nil) || !IndependentVariables(first.Skip(1)) || !IsEmptyListPattern(none)
                || !IsEffectWildcard(rest) || !DistinctBindings(
                    source,
                    projected,
                    argument,
                    predicate,
                    head
                )
                || invoked.Name != predicate.Name || input.Name != source.Name || value.Name != head.Name
                || !TryFoldSourceConstant(empty, out var early) || !TryFoldSourceConstant(absent, out var fallback))
            {
                return false;
            }

            var bindings = new[] { source, projected, argument }.ToDictionary(v => v.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            var registers = new Dictionary<string, int>(StringComparer.Ordinal) { [argument.Name] = 2, [projected.Name] = 3 };
            if (!ClosureCaptures.Capture(fun, bindings).Keys.ToHashSet(StringComparer.Ordinal).SetEquals(registers.Keys))
            {
                return false;
            }

            int select = Label();
            int missing = Label();
            owner.EmitNilTest(XRegisterTag, 0, select);
            owner.EmitLiteralReturn(early);
            Mark(select);
            owner.Op(IsMap, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            EmitKnownMapFields(
                XRegisterTag,
                1,
                failure,
                (key, XRegisterTag, 3)
            );
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
            owner.EmitClosureHeap(registers.Count, 4, 1);
            var prior = entryCaptureOrder;
            var previous = variables;
            try
            {
                variables = new(StringComparer.Ordinal);
                entryCaptureOrder = registers;
                EmitGeneralClosure(
                    fun,
                    heapChecked: true,
                    destination: 1,
                    captureRegisters: registers
                );
            }
            finally
            {
                entryCaptureOrder = prior;
                variables = previous;
            }

            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCall(call, location);
            // lists:dropwhile can retain an improper tail, but every normal
            // return is either [] or the unconsumed input beginning with a cons.
            owner.EmitNonemptyList(0, missing);
            owner.Op(GetHead, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(0);
            Mark(missing);
            owner.EmitConstant(fallback, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool ReturnsCheckedBoolean(Expr.Call call)
        {
            if (HasPredicateResult(call) || HasProvenBooleanResult(call))
            {
                return true;
            }

            return HasOrdinaryClosedTryTarget(call)
                && localFunctions[(call.Function, call.Arguments.Count)].Clauses.All(row =>
                    IsBooleanResult(row.Body) || HasBooleanOperatorResult(row.Body));
        }

        private static Expr[] ReadConjuncts(Expr input)
        {
            var items = new List<Expr>();
            Read(input);

            return items.ToArray();

            void Read(Expr item)
            {
                if (item is Expr.Binary { Operator: ErlangOperators.AndAlso } conjunction)
                {
                    Read(conjunction.Left);
                    Read(conjunction.Right);
                }
                else
                {
                    items.Add(item);
                }
            }
        }

        private void EmitBooleanChoice(int invalid, int yes, int no) =>
            owner.EmitMembershipSelect(0, invalid, [(Term.A(ErlangBooleanAtoms.False), no), (Term.A(ErlangBooleanAtoms.True), yes)]);

        // A rejected list element has two possible continuations. Pattern
        // mismatches precede the frame. Later predicate failures must restore
        // the invariant arguments and the tail from the frame.
        private bool TryEmitProjectedPredicateLoop(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity + 3 >= FirstReservedXRegister
                || function.Clauses is not [
                { Guard: null, Patterns: [.., Erlang.Pattern.List { Items.Count: 0, Tail: null }] } nil,
                {
                    Guard: null,
                    Patterns: [.., Erlang.Pattern.List { Items: [AliasPattern row], Tail: Erlang.Pattern.Variable rest }],
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match { Value: Expr.Variable subject } unpack,
                                Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable shared,
                            Value: Expr.Call { Arguments: [Expr.RecordAccess { Value: Expr.Variable operand } access] } prepare
                        },
                                Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable condition,
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                                Left: Expr.Variable expected,
                                Right: Expr.RecordAccess comparison
                            } equal
                        }, .., Expr.Case decision]
                    } body
                } step,
                {
                    Guard: null,
                    Patterns: [.., Erlang.Pattern.List { Items: [Erlang.Pattern.Variable skipped], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.Call skip
                } fallback]
                || !AttributeLiteral.TryNormalizeConstant(nil.Body, out var empty)
                || !TryReadPatternAlias(row, out var element, out var shape) || element.Name != subject.Name
                || shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple
                || ReadEventRecord(unpack.Pattern) is not { Alias: null } fields
                || !fields.Tag.Equals(tag) || fields.Count != tuple.Items.Count
                || !TryResolveOrdinaryCallTarget(prepare, out _)
                || !ReadBooleanBranches(decision, out var yes, out var no)
                || yes is not Expr.Tuple { Items: [Expr.Literal { Value: Atom success }, Expr.Variable found] }
                || found.Name != element.Name || no is not Expr.Call retry)
            {
                return false;
            }

            int arity = function.Arity;
            int list = arity - 1;
            var inputs = new Dictionary<string, int>(StringComparer.Ordinal);
            var bound = new HashSet<string>(StringComparer.Ordinal);
            if (!IsRetry(
                retry,
                step,
                rest,
                bound
            ) || !IsRetry(
                skip,
                fallback,
                tail,
                [skipped.Name]
            )
                || !Bind(element) || !Bind(shared) || !Bind(condition) || !fields.Fields.Keys.All(bound.Add))
            {
                return false;
            }

            if (!HasUnconditionalParameters(nil with { Patterns = nil.Patterns.Take(list).ToArray() }))
            {
                return false;
            }

            for (int i = 0; i < list; i++)
            {
                inputs.Add(((Erlang.Pattern.Variable)step.Patterns[i]).Name, i);
            }

            int keyField = -1;
            EventRecord? key = null;
            for (int i = 1; i < tuple.Items.Count; i++)
            {
                if (tuple.Items[i] is Erlang.Pattern.Variable part && (IsWildcard(part) || Bind(part)))
                {
                    continue;
                }

                if (key is not null || ReadEventRecord(tuple.Items[i]) is not { Alias: { } alias } record
                    || !Bind(alias) || !record.Fields.Keys.All(bound.Add))
                {
                    return false;
                }

                keyField = i;
                key = record;
            }

            if (key is null || !key.Fields.TryGetValue(operand.Name, out int checkedField)
                || !inputs.TryGetValue(expected.Name, out int compared) || !IsKeyField(comparison))
            {
                return false;
            }

            // Calls bound before the decision are eager. The andalso chain
            // can bypass their tests, but never their side effects.
            var probes = new List<(Expr.Call Make, Expr.Call Test, int Input, int Field, Expr.Binary Guard)>();
            if (decision.Value is not Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso, Left: Expr.Variable start, Right: var remaining
                } || start.Name != condition.Name)
            {
                return false;
            }

            for (int i = 3; i < body.Items.Count - 1; i++)
            {
                if (body.Items[i] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable name,
                        Value: Expr.Call
                        {
                            Arguments: [
                                Expr.Call { Arguments: [Expr.Variable mode, Expr.Variable value] } make,
                                Expr.RecordAccess projection]
                        } test
                    }
                    || !Bind(name) || mode.Name != shared.Name || !inputs.TryGetValue(value.Name, out int input)
                    || !IsKeyField(projection) || !TryResolveOrdinaryCallTarget(make, out _) || !TryResolveOrdinaryCallTarget(test, out _)
                    || remaining is not Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso, Left: Expr.Variable read
                    } guard || read.Name != name.Name)
                {
                    return false;
                }

                probes.Add((make, test, input, projection.Index, guard));
                remaining = guard.Right;
            }

            var checks = new List<(Expr.Call Call, int Field, Atom Expected)>();
            while (remaining is Expr.Binary { Operator: ErlangOperators.AndAlso } next)
            {
                if (!AddCheck(next.Left))
                {
                    return false;
                }

                remaining = next.Right;
            }

            if (probes.Count < 2 || !AddCheck(remaining))
            {
                return false;
            }

            // The invariant arguments, tail and two checked records are
            // live at the first call. Reserve one root for the equality
            // and reuse the shared input slot for the penultimate result.
            int frame = arity + 2 + probes.Count;
            int inner = probes.Count;
            int outer = inner + 1;
            int equality = inner - 1;
            int keyRegister = arity + 1;
            int checkedRegister = arity + 2;
            int done = Label();
            int bypass = Label();
            int again = Label();
            int invalid = Label();
            var errors = probes.Select(_ => Label()).ToArray();
            EmitProjectionTest(IsNonemptyList, list, done);
            owner.EmitListParts(
                list,
                XRegisterTag,
                arity,
                XRegisterTag,
                list
            );
            EmitDetailRecordTest(
                arity,
                fields.Count,
                fields.Tag,
                bypass
            );
            owner.EmitTuplePart(arity, keyField, keyRegister);
            EmitDetailRecordTest(
                keyRegister,
                key.Count,
                key.Tag,
                bypass
            );
            owner.EmitTuplePart(keyRegister, checkedField, checkedRegister);
            EmitDetailRecordTest(
                checkedRegister,
                access.Arity,
                Term.A(access.Name),
                invalid
            );
            EmitFrameAllocation(arity + 3, frame);
            EmitFrameInitialization(0, inner);
            for (int x = keyRegister; x >= 0; x--)
            {
                SaveOutgoingX(x, frame - 1 - x);
            }

            owner.EmitTuplePart(checkedRegister, access.Index, 0);
            var at = EmitBranchCall(prepare, location);
            owner.EmitTuplePart(
                inner,
                comparison.Index,
                1,
                YRegisterTag
            );
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, equal.Operator, 2));
            owner.Operand(YRegisterTag, frame - 1 - compared);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, equality);
            SaveOutgoingX(0, 0);
            for (int i = 0; i < probes.Count; i++)
            {
                var probe = probes[i];
                if (i == probes.Count - 1)
                {
                    owner.Op(Swap, YRegisterTag, 0);
                    owner.Operand(XRegisterTag, 0);
                }
                else if (i > 0)
                {
                    SaveOutgoingX(0, i);
                    ReloadOutgoingY(0, 0);
                }

                ReloadOutgoingY(frame - 1 - probe.Input, 1);
                at = EmitBranchCall(probe.Make, at);
                owner.EmitTuplePart(
                    inner,
                    probe.Field,
                    1,
                    YRegisterTag
                );
                if (i == probes.Count - 1)
                {
                    owner.EmitSlotKills([inner]);
                }

                at = EmitBranchCall(probe.Test, at);
            }

            owner.Op(ExactEqualTest, LabelTag, again);
            owner.Operand(YRegisterTag, equality);
            owner.Operand(AtomTag, owner.Intern(ErlangBooleanAtoms.True));
            for (int i = 0; i < probes.Count; i++)
            {
                int nextLabel = Label();
                var (sourceTag, source) = Result(i);
                owner.Op(SelectValue, sourceTag, source);
                owner.Operand(LabelTag, errors[i]);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 4);
                owner.Operand(AtomTag, owner.Intern(ErlangBooleanAtoms.False));
                owner.Operand(LabelTag, again);
                owner.Operand(AtomTag, owner.Intern(ErlangBooleanAtoms.True));
                owner.Operand(LabelTag, nextLabel);
                Mark(nextLabel);
            }

            for (int i = 0; i < checks.Count; i++)
            {
                var check = checks[i];
                owner.EmitTuplePart(
                    outer,
                    check.Field,
                    0,
                    YRegisterTag
                );
                if (i == 0)
                {
                    EmitFrameInitialization(0, inner);
                }

                at = EmitBranchCall(check.Call, at);
                owner.EmitAtomTest(
                    0,
                    check.Expected.Name,
                    again,
                    ReadCallResultUnion(check.Call)
                );
            }

            EmitOwnedRecordHeap(3, 0);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(success.Name)), (YRegisterTag, outer));
            owner.EmitFrameReturn(frame);
            for (int i = probes.Count - 1; i >= 0; i--)
            {
                var (sourceTag, source) = Result(i);
                Mark(errors[i]);
                EmitOwnedRecordHeap(3, sourceTag == XRegisterTag ? 1 : 0);
                owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(ErlangErrorReasons.BadArgument)), (sourceTag, source));
                var guard = probes[i].Guard;
                owner.EmitLine(new(guard.PreprocessorFile ?? location.File, guard.SourceLine));
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
                owner.Operand(BeamWire.UnsignedTag, frame);
            }

            Mark(again);
            for (int i = list; i >= 0; i--)
            {
                ReloadOutgoingY(frame - 1 - i, i);
            }

            EmitTerminalCallTail(
                retry,
                null,
                true,
                frame
            );
            Mark(bypass);
            EmitTerminalCallTail(
                skip,
                null,
                false,
                0
            );
            Mark(done);
            EmitProjectionTest(IsNil, list, failure);
            owner.EmitLiteralReturn(empty);
            EmitResultFailure(
                invalid,
                new(access.PreprocessorFile ?? location.File, access.SourceLine),
                BadRecord,
                checkedRegister
            );

            return true;

            (int Tag, int Index) Result(int index) => index == probes.Count - 1
                ? (XRegisterTag, 0)
                : (YRegisterTag, index == probes.Count - 2 ? 0 : index + 1);

            bool Bind(Erlang.Pattern.Variable variable) => !IsWildcard(variable) && bound.Add(variable.Name);

            bool IsKeyField(Expr.RecordAccess field) => field.Value is Expr.Variable value
                && value.Name == key.Alias!.Name && field.Arity == key.Count && field.Name == key.Tag.Name;

            bool IsRetry(
                Expr.Call call,
                Clause clause,
                Erlang.Pattern.Variable nextTail,
                HashSet<string> names
            )
            {
                if (!HasOrdinaryClosedTryTarget(call) || call.Function != function.Name || call.Arguments.Count != arity)
                {
                    return false;
                }

                for (int i = 0; i < arity; i++)
                {
                    if ((i == list ? nextTail : clause.Patterns[i]) is not Erlang.Pattern.Variable input
                        || IsWildcard(input) || !names.Add(input.Name)
                        || call.Arguments[i] is not Expr.Variable actual || actual.Name != input.Name)
                    {
                        return false;
                    }
                }

                return true;
            }

            bool AddCheck(Expr expression)
            {
                if (expression is not Expr.Binary
                    {
                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                        Left: Expr.Call { Arguments: [Expr.Variable arg] } call,
                        Right: Expr.Literal { Value: Atom atom }
                    }
                    || !TryResolveOrdinaryCallTarget(call, out _) || !fields.Fields.TryGetValue(arg.Name, out int field))
                {
                    return false;
                }

                checks.Add((call, field, atom));

                return true;
            }
        }

        private void EmitGuardValueError(int label, int frame, Expr.Call at)
        {
            Mark(label);
            EmitOwnedRecordHeap(3, 1);
            EmitMatchedPair(Term.A(ErlangErrorReasons.BadArgument), 0);
            owner.EmitLine(CallLocation(at, location));
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
            owner.Operand(BeamWire.UnsignedTag, frame);
        }

        private bool TryEmitProjectedHeadPredicate(FunctionDefinition function)
        {
            if (recursiveClosure is not { SelfName: null, CaptureCount: 2 } || !CanUseEntryTypeFacts()
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [
                    Erlang.Pattern.Variable item, Erlang.Pattern.Variable first, Erlang.Pattern.Variable second],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable selected, Value: Expr.Case
                                {
                                    Value: Expr.RecordAccess { Value: Expr.Variable receiver } field, Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: { } rest }],
                                        Body: Expr.Variable chosen
                                    },
                                    { Guard: null, Patterns: [Erlang.Pattern.Variable original], Body: Expr.Variable retained }]
                                }
                            },
                        Expr.Unary { Operator: ErlangOperators.Not, Operand: var test }]
                        }
                    }]
                || !DistinctBindings(
                    item,
                    first,
                    second,
                    selected,
                    head
                ) || !DistinctBindings(
                    item,
                    first,
                    second,
                    selected,
                    original
                )
                || !IsEffectWildcard(rest) || item.Name != receiver.Name || head.Name != chosen.Name || original.Name != retained.Name
                || ReadConjuncts(test) is not [
                    Expr.Call { Arguments: [Expr.RecordAccess condition] } check,
                    Expr.Call { Arguments: [Expr.RecordAccess value, Expr.Variable collection] } contains,
                    Expr.Binary
                {
                    Operator: ErlangOperators.OrElse, Left: Expr.Call predicate, Right: Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual or ErlangOperators.NumericEqual,
                        Left: Expr.Variable final, Right: Expr.Literal { Value: Atom empty }
                    }
                }]
                || !IsFoldField(
                    condition,
                    item.Name,
                    field.Name,
                    field.Arity
                )
                || !IsFoldField(
                    value,
                    item.Name,
                    field.Name,
                    field.Arity
                )
                || collection.Name != second.Name || !MatchesVariables(predicate.Arguments, selected, first) || final.Name != selected.Name
                || !BindActionCall(ref check) || !BindActionCall(ref contains) || !BindActionCall(ref predicate)
                || !ReturnsCheckedBoolean(contains) || !ReturnsCheckedBoolean(predicate))
            {
                return false;
            }

            int notList = Label();
            int resume = Label();
            int more = Label();
            int negative = Label();
            int invert = Label();
            int shortCut = Label();
            int invalid = Label();
            int wrong = Label();
            owner.EmitRecordTest(
                wrong,
                XRegisterTag,
                0,
                Term.A(field.Name),
                field.Arity
            );
            EmitFrameAllocation(3, 4);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(0, 2);
            SaveOutgoingX(1, 3);
            owner.EmitTuplePart(0, field.Index, 0);
            owner.EmitNonemptyList(0, notList);
            owner.Op(GetHead, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            SaveOutgoingX(0, 0);
            JumpTo(resume);
            Mark(notList);
            SaveOutgoingX(0, 0);
            Mark(resume);
            owner.EmitTuplePart(
                2,
                condition.Index,
                0,
                YRegisterTag
            );
            var at = EmitBranchCall(check, location);
            EmitBooleanChoice(invalid, more, shortCut);
            Mark(more);
            owner.EmitTuplePart(
                2,
                value.Index,
                0,
                YRegisterTag
            );
            ReloadOutgoingY(1, 1);
            EmitFrameInitialization(1, 3);
            at = EmitBranchCall(contains, at);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, negative);
            ReloadOutgoingY(3, 1);
            EmitFrameInitialization(3, 4);
            ReloadOutgoingY(0, 0);
            EmitBranchCall(predicate, at);
            EmitColumnComparison(
                0,
                Term.A(ErlangBooleanAtoms.True),
                invert,
                ExactNotEqualTest
            );
            EmitTotalBinaryBif(ErlangOperators.ExactEqual, () => owner.Operand(YRegisterTag, 0), () => owner.LiteralOperand(empty));
            JumpTo(invert);
            Mark(negative);
            owner.EmitConstant(Term.A(ErlangBooleanAtoms.False), 0);
            Mark(invert);
            EmitTotalBinaryBif(
                ErlangOperators.ExactEqual,
                () => owner.EmitTypedRegister(0, AtomTypeBits),
                () => owner.LiteralOperand(Term.A(ErlangBooleanAtoms.False))
            );
            owner.EmitFrameReturn(4);
            Mark(shortCut);
            owner.EmitConstant(Term.A(ErlangBooleanAtoms.True), 0);
            owner.EmitFrameReturn(4);
            EmitGuardValueError(invalid, 4, check);
            EmitColumnRecordFailure(
                wrong,
                field,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}

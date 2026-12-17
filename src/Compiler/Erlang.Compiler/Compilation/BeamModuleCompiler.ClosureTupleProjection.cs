using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Only fold pure copies and constants. Keep the tested argument
        // in its entry register until the last comparison has succeeded.
        private bool TryEmitLiteralAliasTails(FunctionDefinition function)
        {
            if (function.Arity != 1 || function.Clauses.Count < 2)
            {
                return false;
            }

            var rows = new List<(Term Key, EntryCall Tail)>();
            foreach (var row in function.Clauses)
            {
                if (row.Patterns is not [global::Erlang.Pattern.Variable parameter] || IsWildcard(parameter)
                    || row.Guard is not Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual, Left: Expr.Variable tested, Right: var key
                    } || tested.Name != parameter.Name || !AttributeLiteral.TryNormalizeConstant(key, out var value)
                    || value is not Cons || row.Body is not Expr.Sequence { Items: [_, .., Expr.Call { Module: null, DynamicRemote: false } tail] } sequence)
                {
                    return false;
                }

                var aliases = new Dictionary<string, Expr>(StringComparer.Ordinal) { [parameter.Name] = tested };
                foreach (var item in sequence.Items.SkipLast(1))
                {
                    if (item is not Expr.Match { Pattern: global::Erlang.Pattern.Variable target, Value: var source } || IsWildcard(target))
                    {
                        return false;
                    }

                    if (source is Expr.Variable variable && aliases.TryGetValue(variable.Name, out var prior))
                    {
                        source = prior;
                    }
                    else if (!AttributeLiteral.TryNormalizeConstant(source, out _))
                    {
                        return false;
                    }

                    if (!aliases.TryAdd(target.Name, source))
                    {
                        return false;
                    }
                }

                var args = tail.Arguments.Select(arg => arg is Expr.Variable v && aliases.TryGetValue(v.Name, out var bound) ? bound : arg).ToArray();
                if (ReadEntryCall(tail with { Arguments = args }, [parameter.Name]) is not { Module: null } call)
                {
                    return false;
                }

                rows.Add((value, call));
            }

            int failure = owner.nextLabel - 2;
            for (int i = 0; i < rows.Count; i++)
            {
                int next = i + 1 == rows.Count ? failure : Label();
                EmitExactInput(0, rows[i].Key, next);
                EmitRegisterTailCall(rows[i].Tail);
                if (next != failure)
                {
                    Mark(next);
                }
            }

            return true;
        }

        // The first finite if proves exactly which atoms can reach the
        // second one. An uncovered key must still raise if_clause.
        private bool TryEmitCorrelatedAtomTails(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                Expr.Match { Pattern: global::Erlang.Pattern.Variable a, Value: Expr.If first },
                Expr.Match { Pattern: global::Erlang.Pattern.Variable b, Value: Expr.If second },
                Expr.Call { Module: null, DynamicRemote: false } tail
            ]
                    }
                } clause] || !HasUnconditionalParameters(clause)
                || function.Arity >= FirstReservedXRegister || first.Clauses.Count < 3
                || first.Clauses[0].Guard is not Expr.Binary { Left: Expr.Variable selector })
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<global::Erlang.Pattern.Variable>().ToArray();
            int input = Array.FindIndex(parameters, p => p.Name == selector.Name);
            if (input < 0 || !DistinctBindings([.. parameters, a, b])
                || ReadTable(first) is not { } left || ReadTable(second) is not { } right
                || !left.Keys.SequenceEqual(right.Keys) || right.Values.Distinct().Count() != right.Count
                || left.Values.Distinct().Count() != left.Count)
            {
                return false;
            }

            string[] bindings = [.. parameters.Select(p => p.Name), a.Name];
            bindings[input] = b.Name;
            if (ReadEntryCall(tail, bindings) is not { Module: null } call
                || !tail.Arguments.OfType<Expr.Variable>().Any(v => v.Name == a.Name)
                || !tail.Arguments.OfType<Expr.Variable>().Any(v => v.Name == b.Name))
            {
                return false;
            }

            int failure = Label();
            int join = Label();
            var branches = left.Select(pair => (pair.Key, pair.Value, Target: Label())).ToArray();
            EmitLiteralBranches(input, failure, branches.Select(x => ((Term)x.Key, x.Target)).ToArray());
            for (int i = branches.Length - 1; i >= 0; i--)
            {
                Mark(branches[i].Target);
                owner.EmitConstant(branches[i].Value, function.Arity);
                if (i != 0)
                {
                    JumpTo(join);
                }
            }

            Mark(join);
            int done = Label();
            var paths = right.Select(pair => (pair.Key, pair.Value, Target: pair.Key.Equals(pair.Value) ? done : Label())).ToArray();
            owner.instructions.WriteByte(SelectValue);
            owner.EmitTypedRegister(input, AtomTypeBits);
            owner.EmitMembershipSelectTable(paths[^1].Target, paths.SkipLast(1).Select(x => ((Term)x.Key, x.Target)).ToArray());
            var bodies = paths.SkipLast(1).Reverse().Append(paths[^1]).Where(x => x.Target != done).ToArray();
            for (int i = 0; i < bodies.Length; i++)
            {
                Mark(bodies[i].Target);
                owner.EmitConstant(bodies[i].Value, input);
                if (i + 1 != bodies.Length)
                {
                    JumpTo(done);
                }
            }

            Mark(done);
            EmitRegisterTailCall(call);
            Mark(failure);
            if (first.SourceLine > 0)
            {
                owner.EmitLine(new BeamSourceLocation(first.PreprocessorFile ?? location.File, first.SourceLine));
            }

            owner.instructions.WriteByte(IfEnd);

            return true;

            SortedDictionary<Atom, Atom>? ReadTable(Expr.If table)
            {
                var result = new SortedDictionary<Atom, Atom>(Comparer<Atom>.Create(CompareAtoms));
                foreach (var row in table.Clauses)
                {
                    if (row.Guard is not Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual, Left: Expr.Variable key, Right: Expr.Literal { Value: Atom atom }
                        } || key.Name != selector.Name || row.Body is not Expr.Literal { Value: Atom value }
                        || !result.TryAdd(atom, value))
                    {
                        return null;
                    }
                }

                return result;
            }
        }

        // Arity is checked once. The last field can overwrite the selector
        // only if every remaining edge uses projections instead of the tuple.
        private bool TryEmitGroupedTupleRetry(FunctionDefinition function)
        {
            if (function.Arity != 2 || function.Clauses is not [
                {
                    Patterns: [global::Erlang.Pattern.Variable context, global::Erlang.Pattern.Tuple fields], Guard: Expr.Call atomTest,
                    Body: Expr.Call
                    {
                        Module: not (null or ErlangModuleNames.Module), DynamicRemote: false,
                        Arguments: [Expr.Variable sink, var literal, Expr.List { Items: var items, Tail: null }]
                    } output
                },
                {
                    Patterns: [global::Erlang.Pattern.Variable carry, global::Erlang.Pattern.Tuple source], Guard: Expr.Call numberTest,
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: global::Erlang.Pattern.Variable result, Value: Expr.Call { Module: not null, DynamicRemote: false, Arguments.Count: 0 } produce },
                    Expr.Match { Pattern: global::Erlang.Pattern.Variable boxed, Value: Expr.Tuple tuple },
                    Expr.Call convert]
                    }
                },
                {
                    Patterns: [global::Erlang.Pattern.Variable unused, global::Erlang.Pattern.Tuple invalid], Guard: null,
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                    Expr.Tuple { Items: [Expr.Literal { Value: Atom error }, Expr.Tuple detail] }]
                    } reject
                },
                {
                    Patterns: [global::Erlang.Pattern.Variable preserved, global::Erlang.Pattern.Tuple wide], Guard: null,
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: global::Erlang.Pattern.Variable packed, Value: Expr.Tuple pair },
                    Expr.Call shrink]
                    }
                },
                {
                    Patterns: [global::Erlang.Pattern.Variable skip, global::Erlang.Pattern.Variable bad], Guard: null,
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                    Expr.Tuple { Items: [Expr.Literal { Value: Atom reason }, Expr.Variable rejected] }]
                    } fallback
                }]
                || fields.Items.Count < 4 || fields.Items.Count + 2 >= FirstReservedXRegister
                || fields.Items.Count != source.Items.Count || fields.Items.Count != invalid.Items.Count
                || wide.Items.Count != fields.Items.Count + 1 || context.Name != sink.Name || rejected.Name != bad.Name
                || !DistinctBindings(skip, bad) || !entries.ContainsKey((reject.Function, 1)) || !entries.ContainsKey((fallback.Function, 1))
                || !AttributeLiteral.TryNormalizeConstant(literal, out var constant)
                || !Read(context, fields, out var normal) || !MatchesVariables(items, normal)
                || !Read(
                    carry,
                    source,
                    out var values,
                    result,
                    boxed
                )
                || !Read(unused, invalid, out var errors)
                || !Read(
                    preserved,
                    wide,
                    out var expanded,
                    packed
                ))
            {
                return false;
            }

            int width = normal.Length;
            int index = GuardField(atomTest, IsAtom, normal);
            int next = GuardField(numberTest, IsInteger, values);
            if (index < 0 || next != index + 1 || next + 1 >= width
                || !MatchesVariables(tuple.Items, values[index], values[next])
                || !MatchesVariables(pair.Items, expanded[next], expanded[next + 1])
                || !MatchesVariables(detail.Items, errors[index], errors[next])
                || !Retry(convert, carry, [.. values.Take(index), result, boxed, .. values.Skip(next + 1)])
                || !Retry(shrink, preserved, [.. expanded.Take(next), packed, .. expanded.Skip(next + 2)]))
            {
                return false;
            }

            int larger = Label();
            int common = Label();
            int alternate = Label();
            int invalidFields = Label();
            int other = Label();
            owner.EmitTupleArityDispatch(other, [(width, common), (width + 1, larger)], 1);
            Mark(larger);
            int words = width + 1 + tuple.Items.Count + 1;
            EmitOwnedRecordHeap(words, 2);
            Project(width + 1);
            int temporary = Field(next, width + 1);
            owner.EmitTagMatchTuple(temporary, (XRegisterTag, temporary), (XRegisterTag, Field(next + 1, width + 1)));
            owner.EmitTupleHeader(XRegisterTag, width, 1);
            for (int i = 0; i < width; i++)
            {
                owner.Operand(XRegisterTag, Field(i > next ? i + 1 : i, width + 1));
            }

            EmitRegisterTailTarget(shrink, 2);
            Mark(common);
            Project(width);
            owner.Op(IsAtom, LabelTag, alternate);
            owner.Operand(XRegisterTag, Field(index, width));
            EmitOwnedRecordHeap(width * ConsHeapWords, width + 1);
            int? tail = null;
            for (int i = width - 1; i >= 0; i--)
            {
                EmitBranchCons(() => owner.Operand(XRegisterTag, Field(i, width)), tail, i == 0 ? 2 : 1);
                tail = 1;
            }

            owner.EmitConstant(constant, 1);
            EmitRegisterTailTarget(output, 3);

            Mark(alternate);
            owner.Op(IsInteger, LabelTag, invalidFields);
            owner.Operand(XRegisterTag, Field(next, width));
            EmitFrameAllocation(width + 1, width + 1);
            for (int i = 0; i < width; i++)
            {
                SaveOutgoingX(Field(i, width), i);
            }

            SaveOutgoingX(0, width);
            EmitBranchCall(produce, location);
            EmitOwnedRecordHeap(words, 1);
            owner.EmitTagMatchTuple(1, (YRegisterTag, index), (YRegisterTag, next));
            owner.EmitTupleHeader(XRegisterTag, width, 1);
            for (int i = 0; i < width; i++)
            {
                if (i == index || i == next)
                {
                    owner.Operand(XRegisterTag, i - index);
                }
                else
                {
                    owner.Operand(YRegisterTag, i);
                }
            }

            owner.MoveToX0(YRegisterTag, width);
            EmitTailLocal(entries[(convert.Function, 2)], 2, width + 1);

            Mark(invalidFields);
            EmitOwnedRecordHeap(6, Field(next, width) + 1);
            owner.EmitTagMatchTuple(0, (XRegisterTag, Field(index, width)), (XRegisterTag, Field(next, width)));
            Reject(error, 0, reject);
            Mark(other);
            EmitOwnedRecordHeap(3, 2);
            Reject(reason, 1, fallback);

            return true;

            void Reject(Atom key, int value, Expr.Call target)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(key);
                owner.Operand(XRegisterTag, value);
                EmitRegisterTailTarget(target, 1);
            }

            void Project(int size)
            {
                for (int i = 0; i < size; i++)
                {
                    owner.EmitTuplePart(1, i, Field(i, size));
                }
            }

            static int Field(int field, int size) => field + 1 == size ? 1 : field + 2;

            bool Retry(Expr.Call call, global::Erlang.Pattern.Variable pass, global::Erlang.Pattern.Variable[] args) =>
                call is { Module: null, DynamicRemote: false, Arguments: [Expr.Variable original, Expr.Tuple row] }
                && pass.Name == original.Name && call.Function == function.Name && entries.ContainsKey((call.Function, 2))
                && MatchesVariables(row.Items, args);

            int GuardField(Expr.Call test, byte opcode, global::Erlang.Pattern.Variable[] args) =>
                test.Arguments is [Expr.Variable read] && owner.ResolvesErlangBif(test) && TypeGuardOpcode(test) == opcode
                    ? Array.FindIndex(args, arg => arg.Name == read.Name) : -1;

            static bool Read(
                global::Erlang.Pattern.Variable input,
                global::Erlang.Pattern.Tuple row,
                out global::Erlang.Pattern.Variable[] args,
                params global::Erlang.Pattern.Variable[] extra
            )
            {
                args = row.Items.OfType<global::Erlang.Pattern.Variable>().ToArray();

                return args.Length == row.Items.Count && DistinctBindings([input, .. args, .. extra]);
            }
        }

        private bool TryEmitClosureTupleProjection(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            if (recursiveClosure is null && (TryEmitLiteralAliasTails(function)
                || TryEmitCorrelatedAtomTails(function) || TryEmitGroupedTupleRetry(function)))
            {
                return true;
            }

            if (recursiveClosure is { SelfName: null, CaptureCount: 1, GuardFailure: null }
                && TryEmitProjectedListDispatch(function))
            {
                return true;
            }

            if (recursiveClosure is not null)
            {
                if (recursiveClosure is { SelfName: null, CaptureCount: 0, GuardFailure: null, EntryPatternFailure: false }
                    && (TryEmitProjectedTypePredicate(function) || TryEmitImmediateTupleTail(function)))
                {
                    return true;
                }

                return TryEmitClosureTupleTransfer(function);
            }

            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Call report, ..,
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.List { Tail: null, Items: [Erlang.Pattern.Variable result] },
                            Value: Expr.Call { Arguments: [Expr.Variable caller, Expr.List { Tail: null, Items: [Expr.Tuple tuple] }] } collect
                        } singleton,
                            Expr.Variable returned
                        ]
                    } sequence
                } row]
                || !DistinctBindings(input, result) || caller.Name != input.Name || returned.Name != result.Name
                || tuple.Items.Count >= FirstReservedXRegister || tuple.Items.Count != sequence.Items.Count - 3
                || ReadDictionaryNotification(report, null) is not { } notification || !BindActionCall(ref collect))
            {
                return false;
            }

            var environment = new Dictionary<string, Term>(StringComparer.Ordinal) { [input.Name] = Nil.Value };
            var occurrences = new List<Action>();
            var operands = new List<Action>();
            int words = tuple.Items.Count + 1 + ConsHeapWords;
            for (int i = 0; i < tuple.Items.Count; i++)
            {
                if (sequence.Items[i + 1] is not Expr.Match { Pattern: Erlang.Pattern.Variable variable, Value: var value }
                    || IsWildcard(variable) || environment.ContainsKey(variable.Name) || result.Name == variable.Name
                    || tuple.Items[i] is not Expr.Variable operand || operand.Name != variable.Name)
                {
                    return false;
                }

                int register = occurrences.Count;
                if (value is Expr.Fun { SelfName: null } closure)
                {
                    closure = SubstituteAnonymousHelper(row, closure) ?? closure;
                    var free = ClosureCaptures.Capture(closure, environment);
                    if (free.Keys.Any(name => name != input.Name))
                    {
                        return false;
                    }

                    words += free.Count;
                    occurrences.Add(() => EmitStackBoundClosure(closure, new Dictionary<string, int>(StringComparer.Ordinal)
                    {
                        [input.Name] = 0
                    }, register));
                    operands.Add(() => owner.Operand(XRegisterTag, register));
                }
                else if (value is Expr.FunctionReference reference && entries.TryGetValue((reference.Name, reference.Arity), out int entry))
                {
                    occurrences.Add(() => owner.EmitDeclaredFunctionReference(reference, entry, register));
                    operands.Add(() => owner.Operand(XRegisterTag, register));
                }
                else if (ReadExternalFunctionLiteral(value) is { } external)
                {
                    operands.Add(() => owner.LiteralOperand(external));
                }
                else if (TryFoldSourceConstant(value, out var constant))
                {
                    operands.Add(() => owner.LiteralOperand(constant));
                }
                else
                {
                    return false;
                }

                environment.Add(variable.Name, Nil.Value);
            }

            if (occurrences.Count == 0)
            {
                return false;
            }

            int invalid = Label();
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            var at = EmitDictionaryNotification(notification, null);
            owner.EmitClosureAllocation(words, 0, occurrences.Count);
            foreach (var make in occurrences)
            {
                make();
            }

            owner.EmitTupleHeader(XRegisterTag, operands.Count);
            foreach (var emit in operands)
            {
                emit();
            }

            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 0);
            EmitBranchCall(collect, at);
            EmitProjectList(
                0,
                1,
                2,
                invalid
            );
            EmitProjectionTest(IsNil, 2, invalid);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitFrameReturn(0);
            EmitColumnMatchFailure(
                invalid,
                singleton,
                XRegisterTag,
                0
            );

            return true;
        }

        private bool TryEmitClosureTupleTransfer(FunctionDefinition function)
        {
            if (recursiveClosure is not { SelfName: null, CaptureCount: 1, GuardFailure: null, EntryPatternFailure: false }
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [_, .., Erlang.Pattern.Variable data],
                    Body: Expr.Call
                    {
                        DynamicRemote: false, Function: AutoImportNames.Exit or AutoImportNames.Throw,
                        Arguments: [Expr.Tuple { Items: [Expr.Literal tag, Expr.Tuple tuple] }]
                    } finish
                } row]
                || !owner.ResolvesErlangBif(finish) || !IndependentVariables(row.Patterns)
                || function.Arity >= FirstReservedXRegister)
            {
                return false;
            }

            var args = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(args))
            {
                return false;
            }

            var used = new HashSet<int>();
            var items = new List<Action>();
            Expr.Call? prepare = null;
            foreach (var part in tuple.Items)
            {
                if (part is Expr.Variable variable)
                {
                    int index = Array.FindIndex(args, arg => arg.Name == variable.Name);
                    if (index < 0 || index >= function.Arity - 1)
                    {
                        return false;
                    }

                    used.Add(index);
                    items.Add(() => owner.Operand(YRegisterTag, index));
                }
                else if (TryFoldSourceConstant(part, out var value))
                {
                    items.Add(() => owner.LiteralOperand(value));
                }
                else if (prepare is null && part is Expr.Call read && MatchesVariables(read.Arguments, data) && BindActionCall(ref read))
                {
                    items.Add(() => owner.Operand(XRegisterTag, 0));
                    prepare = read;
                }
                else
                {
                    return false;
                }
            }

            if (prepare is null || used.Count != args.Length - 1)
            {
                return false;
            }

            int slots = used.Count;
            EmitFrameAllocation(args.Length, slots);
            for (int i = 0; i < slots; i++)
            {
                SaveOutgoingX(i, i);
            }

            owner.MoveToX0(XRegisterTag, slots);
            var at = EmitBranchCall(prepare, location);
            EmitOwnedRecordHeap(items.Count + 1 + 3, 1);
            owner.EmitTupleHeader(XRegisterTag, items.Count);
            foreach (var emit in items)
            {
                emit();
            }

            EmitMatchedPair(tag.Value, 0);
            EmitProtectedProjectionTail(finish with
            {
                Module = ErlangModuleNames.Module
            }, slots, at);

            return true;
        }
    }
}

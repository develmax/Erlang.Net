using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitConstructedListSelector(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable arg, Erlang.Pattern.Variable tail, Erlang.Pattern.Variable saved],
                    Body: Expr.Sequence
                    {
                        Items: [
                    ..,
                    Expr.Match { Pattern: Erlang.Pattern.Variable path, Value: Expr.List { Items: [.., Expr.Call project] heads, Tail: Expr.Variable rest } },
                    Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable source, Expr.Variable list, var last] } invoke,
                            Clauses: [
                            {
                                Guard: null, Patterns: [
                                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable payload] }
                                ],
                                Body: Expr.Call use
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable ignored], Body: var result }
                        ]
                        }
                ] items
                    }
                }] || items.Count is not (2 or 3) || items.Count != heads.Count + 1
                || !DistinctBindings(
                    arg,
                    tail,
                    saved,
                    path
                )
                || source.Name != arg.Name || list.Name != path.Name || rest.Name != tail.Name
                || !MatchesVariables(project.Arguments, arg) || !BindActionCall(ref project) || !BindActionCall(ref invoke)
                || !MatchesVariables(
                    use.Arguments,
                    payload,
                    arg,
                    saved
                ) || !BindActionCall(ref use)
                || !TryFoldSourceConstant(last, out var suffix) || !TryFoldSourceConstant(result, out var rejected))
            {
                return false;
            }

            var names = new HashSet<string>(StringComparer.Ordinal) { arg.Name, tail.Name, saved.Name, path.Name };
            Expr.Call? before = null;
            Atom? kind = null;
            Expr.Match? check = null;
            if (items.Count == 3)
            {
                if (items[0] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable binding] },
                        Value: Expr.Call { Arguments: [] } get
                    } match || !BindOnce(names, binding) || !BindActionCall(ref get)
                    || heads[0] is not Expr.Variable prefix || prefix.Name != binding.Name)
                {
                    return false;
                }
                before = get;
                kind = key;
                check = match;
            }
            if (!IsWildcard(ignored) && names.Contains(ignored.Name) || !BindOnce(names, payload))
            {
                return false;
            }

            int decline = Label();
            int failure = before is null ? -1 : Label();
            int slots = heads.Count + 2;
            EmitBranchFrame(3, slots - 3);
            var at = location;
            if (before is not null)
            {
                at = EmitBranchCall(before, at);
                SaveOutgoingX(0, 0);
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    0,
                    kind!,
                    2
                );
                ReloadOutgoingY(slots - 1, 0);
            }
            at = EmitBranchCall(project, at);
            EmitOwnedRecordHeap(heads.Count * ConsHeapWords, 1);
            if (before is not null)
            {
                EmitSavedRecordField(0, 1, 1);
            }
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, slots - 2);
            owner.Operand(XRegisterTag, before is null ? 1 : 0);
            if (before is not null)
            {
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 1);
            }
            owner.EmitConstant(suffix, 2);
            owner.EmitSlotKills(before is null ? [slots - 2] : [0, slots - 2]);
            ReloadOutgoingY(slots - 1, 0);
            at = EmitBranchCall(invoke, at);
            owner.EmitRecordTest(
                decline,
                XRegisterTag,
                0,
                tag,
                2
            );
            owner.EmitTuplePart(0, 1, 0);
            ReloadOutgoingY(slots - 3, 2);
            ReloadOutgoingY(slots - 1, 1);
            EmitPreparedFrameTail(new EntryCall(
                use,
                use.Module,
                [],
                []
            ), at, slots);
            Mark(decline);
            owner.EmitConstant(rejected, 0);
            owner.EmitFrameReturn(slots);
            if (check is not null)
            {
                EmitColumnMatchFailure(
                    failure,
                    check,
                    XRegisterTag,
                    0
                );
            }

            return true;
        }

        // Follow only unchanged parameters and exact recursive back edges.
        // A normal lists:append/2 exit is a proper list when its suffix is.
        private bool HasForwardedListSuffix(FunctionDefinition root, int position)
        {
            if (owner.HasListEntryFactWithCallResults((root.Name, root.Arity), position))
            {
                return true;
            }
            var active = new HashSet<(string, int, int)>();

            return Trace(root, position);

            bool Trace(FunctionDefinition target, int index)
            {
                var key = (target.Name, target.Arity, index);
                if (owner.IsDeclaredNative((target.Name, target.Arity)) || !active.Add(key))
                {
                    return false;
                }
                bool seed = false;
                bool proved = HasOnlyLocalCalls(
                    target,
                    target.Arity,
                    (caller, call) =>
                {
                    var argument = call.Arguments[index];
                    if (argument is Expr.Call
                        {
                            DynamicRemote: false, Module: ListModuleNames.Module, Function: ListModuleNames.Append,
                            Arguments: [_, var tail]
                        } && TryFoldSourceConstant(tail, out var literal) && ProvesProperListAppendSuffix(literal))
                    {
                        seed = true;

                        return true;
                    }
                    if (argument is not Expr.Variable variable || caller.Clauses is not [{ Patterns: var parameters } clause]
                        || !HasUnconditionalParameters(clause)
                        || LocalFunctionEntries.Walk(clause.Body).Any(node => node is
                            Expr.Fun or Expr.ListComprehension or Expr.MapComprehension or Expr.BinaryComprehension))
                    {
                        return false;
                    }
                    int input = Array.FindIndex(parameters.ToArray(), value => value is Erlang.Pattern.Variable name && name.Name == variable.Name);
                    if (input < 0)
                    {
                        return false;
                    }
                    if (caller.Name == target.Name && caller.Arity == target.Arity)
                    {
                        return input == index;
                    }

                    seed = true;

                    return Trace(caller, input);
                }
                );
                active.Remove(key);

                return proved && seed;
            }
        }

        private bool TryEmitSharedCursorLookup(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable cursor, Erlang.Pattern.Variable previous, Erlang.Pattern.Variable limit],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable token, Value: Expr.Call { Arguments: [var input] } create },
                        Expr.Case
                        {
                            Value: Expr.Call read,
                            Clauses: [
                            { Guard: null, Patterns: [var same], Body: var skip },
                            {
                                Guard: null, Patterns: [var candidate], Body: Expr.Case
                                {
                                    Value: Expr.Call inspect, Clauses: [
                                    {
                                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom success }, var value] }],
                                        Guard: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable field, Right: Expr.Variable threshold },
                                        Body: Expr.Sequence { Items: [Expr.Call stop, var accepted] }
                                    },
                                    { Guard: null, Patterns: [Erlang.Pattern.Variable fallback], Body: var failed }
                                        ]
                                }
                            },
                                ..
                            ] rows
                        }
                    ]
                    }
                }] || rows.Count < 4 || !DistinctBindings(
                    cursor,
                    previous,
                    limit,
                    token
                )
                || !TryFoldSourceConstant(input, out var literal) || !BindActionCall(ref create)
                || !MatchesVariables(read.Arguments, cursor) || !BindActionCall(ref read)
                || !MatchesVariables(stop.Arguments, cursor) || !BindActionCall(ref stop)
                || !TryFoldSourceConstant(accepted, out var yes) || threshold.Name != limit.Name
                || ReadActionShape(value) is not { Alias: null, Members: [{ Shape: Erlang.Pattern.Variable member } column] } record
                || member.Name != field.Name || !ReadField(
                    same,
                    token,
                    out var tag,
                    out var nested,
                    out var kind,
                    out var bound
                )
                || bound.Name != previous.Name
                || !ReadField(
                    candidate,
                    token,
                    out var nextTag,
                    out var nextNested,
                    out var nextKind,
                    out var key
                )
                || !tag.Equals(nextTag) || !nested.Equals(nextNested) || !kind.Equals(nextKind)
                || !MatchesVariables(inspect.Arguments, key) || !BindActionCall(ref inspect))
            {
                return false;
            }
            var names = new HashSet<string>(StringComparer.Ordinal) { cursor.Name, previous.Name, limit.Name, token.Name };
            if (!IsLoop(skip) || !IsLoop(failed) || !BindOnce(names, key)
                || !IsWildcard(fallback) && names.Contains(fallback.Name)
                || !BindOnce(names, member) || !HasOrdinaryClosedTryTarget((Expr.Call)skip))
            {
                return false;
            }
            var keys = new HashSet<Atom>();
            Expr.Call? close = null;
            Term? no = null;
            Atom? final = null;
            foreach (var row in rows.Skip(2))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                    Erlang.Pattern.Literal { Value: Atom selector }, Erlang.Pattern.Variable discarded
                ]
                        }]
                    } || !keys.Add(selector)
                    || !IsWildcard(discarded) && new[] { cursor.Name, previous.Name, limit.Name, token.Name }.Contains(discarded.Name))
                {
                    return false;
                }
                if (IsLoop(row.Body))
                {
                    continue;
                }
                if (close is not null || tag.Equals(selector) || row.Body is not Expr.Sequence { Items: [Expr.Call finish, var result] }
                    || !MatchesVariables(finish.Arguments, cursor) || !BindActionCall(ref finish)
                    || !TryFoldSourceConstant(result, out var rejected))
                {
                    return false;
                }
                close = finish;
                no = rejected;
                final = selector;
            }
            if (close is null || !keys.Contains(tag))
            {
                return false;
            }

            bool proper = HasForwardedListSuffix(function, 1);
            int examine = Label();
            int repeat = Label();
            int end = Label();
            int fail = Label();
            EmitBranchFrame(3, 1);
            owner.EmitConstant(literal, 0);
            var at = EmitBranchCall(create, location);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(3, 0);
            at = EmitBranchCall(read, at);
            EmitTupleArityGuard(0, 2, fail);
            owner.EmitTuplePart(0, 0, 1);
            EmitLiteralBranches(1, fail, keys.Select(item => ((Term)item,
                item.Equals(tag) ? examine : item.Equals(final) ? end : repeat)).ToArray());

            Mark(examine);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitRecordTest(
                repeat,
                XRegisterTag,
                0,
                nested,
                4
            );
            owner.EmitTuplePart(0, 2, 1);
            owner.EmitAtomTest(1, kind.Name, repeat);
            owner.EmitTuplePart(0, 3, 1);
            EmitTupleArityGuard(1, 2, repeat);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(ExactEqualTest, LabelTag, repeat);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitTuplePart(1, 0, 0);
            owner.frameEntryTupleReads.Add((examine, 1, 1, 1));
            owner.EmitTuplePart(1, 1, 1);
            owner.Op(ExactNotEqualTest, LabelTag, repeat);
            owner.Operand(XRegisterTag, 0);
            if (proper)
            {
                owner.EmitTypedRegister(2, ProperListTypeBits, registerTag: YRegisterTag);
            }
            else
            {
                owner.Operand(YRegisterTag, 2);
            }
            owner.Op(ExactEqualTest, LabelTag, repeat);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.EmitSlotKills([0]);
            var inspected = EmitBranchCall(inspect, at);
            owner.EmitRecordTest(
                repeat,
                XRegisterTag,
                0,
                success,
                2
            );
            owner.EmitTuplePart(0, 1, 0);
            record.Check(this, 0, repeat);
            owner.EmitTuplePart(0, column.Index, 0);
            owner.Op(IsLess, LabelTag, repeat);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            Finish(stop, yes, inspected);
            Mark(repeat);
            for (int i = 2; i >= 0; i--)
            {
                ReloadOutgoingY(3 - i, i);
            }
            EmitPreparedFrameTail(new EntryCall(
                (Expr.Call)skip,
                null,
                [],
                []
            ), at, 4);
            Mark(end);
            Finish(close, no!, at);
            Mark(fail);
            EmitCaseEnd(at);

            return true;

            bool IsLoop(Expr expression) =>
                expression is Expr.Call { Module: null, DynamicRemote: false } call && call.Function == function.Name
                && MatchesVariables(
                    call.Arguments,
                    cursor,
                    previous,
                    limit
                );

            void Finish(Expr.Call effect, Term result, BeamSourceLocation last)
            {
                ReloadOutgoingY(3, 0);
                EmitRangeTrim(4, 0);
                EmitBranchCall(effect, last);
                owner.EmitConstant(result, 0);
                owner.EmitFrameReturn(0);
            }

            static bool ReadField(
                Pattern shape,
                Erlang.Pattern.Variable expected,
                out Atom tag,
                out Atom nested,
                out Atom kind,
                out Erlang.Pattern.Variable key
            )
            {
                if (shape is Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Literal { Value: Atom a },
                    Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom b }, Erlang.Pattern.Variable first, Erlang.Pattern.Literal { Value: Atom c },
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable name, Erlang.Pattern.Variable last] }
                    ]
                        }
                ]
                    } && first.Name == expected.Name && last.Name == expected.Name)
                {
                    tag = a;
                    nested = b;
                    kind = c;
                    key = name;

                    return true;
                }
                tag = nested = kind = null!;
                key = null!;

                return false;
            }
        }
    }
}

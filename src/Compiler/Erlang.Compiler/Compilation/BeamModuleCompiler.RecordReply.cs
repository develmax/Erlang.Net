using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ReplyValue(int Tag, int Index, int Type = 0);

        private Action? PlanRecordReply(
            CursorFlow flow,
            Expr body,
            Erlang.Pattern.Variable state,
            IReadOnlyDictionary<string, ReplyValue> inputs,
            int frame = 0,
            int? saved = null
        )
        {
            if (body is not Expr.Tuple { Items: [.., Expr.RecordUpdate { Value: Expr.Variable target } update] } result
                || target.Name != state.Name || IsWildcard(state) || update.FailureSourceLine <= 0
                || update.Fields.Count == 0 || update.Arity >= RecordUpdateArityLimit)
            {
                return null;
            }

            int sourceTag = saved.HasValue ? YRegisterTag : XRegisterTag;
            int source = saved ?? 2;
            int live = saved.HasValue ? 0 : 3;

            Action? Read(Expr argument, bool retained)
            {
                if (AttributeLiteral.TryNormalizeConstant(argument, out var literal))
                {
                    return () => owner.LiteralOperand(literal);
                }
                if (argument is not Expr.Variable variable || !inputs.TryGetValue(variable.Name, out var value)
                    || retained && value.Tag == XRegisterTag && value.Index == 0)
                {
                    return null;
                }
                if (value.Tag == XRegisterTag)
                {
                    live = Math.Max(live, value.Index + 1);
                }

                return () =>
                {
                    if (value.Type != 0)
                    {
                        owner.EmitTypedRegister(value.Index, value.Type, registerTag: value.Tag);
                    }
                    else
                    {
                        owner.Operand(value.Tag, value.Index);
                    }
                };
            }

            var fields = new SortedDictionary<int, Action>();
            foreach (var field in update.Fields)
            {
                if (Read(field.Value, false) is not { } write || !fields.TryAdd(field.Index, write))
                {
                    return null;
                }
            }
            var prefix = result.Items.SkipLast(1).Select(item => Read(item, true)).ToArray();
            if (prefix.Any(action => action is null))
            {
                return null;
            }

            var error = new CursorBlock(() =>
            {
                owner.EmitLine(new(update.FailureSourceFile ?? location.File, update.FailureSourceLine));
                owner.Op(BadRecord, sourceTag, source);
            })
            { Incoming = true };
            flow.Fail(error);

            return () =>
            {
                owner.EmitRecordTest(
                    error.Label,
                    sourceTag,
                    source,
                    Term.A(update.Name),
                    update.Arity
                );
                EmitOwnedRecordHeap(update.Arity + 1 + result.Items.Count + 1, live);
                owner.Op(UpdateRecord, AtomTag, owner.Intern(fields.Count == 1 ? "reuse" : "copy"));
                owner.Operand(BeamWire.UnsignedTag, update.Arity);
                owner.EmitTypedRegister(source, TupleTypeBits, registerTag: sourceTag);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, fields.Count * 2);
                foreach (var field in fields)
                {
                    owner.Operand(BeamWire.UnsignedTag, field.Key + 1);
                    field.Value();
                }
                owner.EmitTupleHeader(XRegisterTag, result.Items.Count);
                foreach (var field in prefix)
                {
                    field!();
                }
                owner.Operand(XRegisterTag, 0);
                if (frame == 0)
                {
                    owner.instructions.WriteByte(Return);
                }
                else
                {
                    owner.EmitFrameReturn(frame);
                }
            };
        }

        private bool PlanListOptionReply(
            CursorFlow flow,
            Clause clause,
            Atom key,
            CursorBlock bypass
        )
        {
            if (clause is not
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [_, Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal keyAgain, Erlang.Pattern.Variable left, Erlang.Pattern.Variable right]
                        },
                        Erlang.Pattern.Variable options]
                    }, var ignored, Erlang.Pattern.Variable state],
                    Guard: Expr.Call { Function: AutoImportNames.IsList } guard,
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result,
                            Value: Expr.Case
                            {
                                Value: Expr.Call { Arguments: [Expr.Literal name, Expr.Variable input] } fetch, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: Expr.Literal { Value: Atom fallback } },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Variable present], Body: Expr.Call
                                    {
                                        Module: ListModuleNames.Module,
                                        Function: ListModuleNames.Member, DynamicRemote: false, Arguments: [Expr.Literal option, Expr.Variable list]
                                    } member
                                }]
                            }
                        },
                        var reply]
                    }
                }
                || !key.Equals(keyAgain.Value) || !IndependentVariables(
                    [ignored],
                    left,
                    right,
                    options,
                    state,
                    result,
                    present
                )
                || !DistinctBindings(
                    left,
                    right,
                    options,
                    state,
                    result,
                    present
                )
                || !owner.ResolvesErlangBif(guard) || !MatchesVariables(guard.Arguments, options)
                || input.Name != options.Name || list.Name != present.Name || !TryResolveOrdinaryCallTarget(fetch, out _)
                || PlanRecordReply(
                    flow,
                    reply,
                    state,
                    new Dictionary<string, ReplyValue>(StringComparer.Ordinal)
                    {
                        [left.Name] = new(YRegisterTag, 0),
                        [right.Name] = new(YRegisterTag, 1),
                        [result.Name] = new(XRegisterTag, 0, AtomTypeBits)
                    },
                    3,
                    2
                ) is not { } emit)
            {
                return false;
            }

            var joined = new CursorBlock(emit) { Incoming = true };
            var presentBlock = new CursorBlock(() =>
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(option.Value, 0);
                EmitBranchCall(member, CallLocation(fetch, location));
            })
            { Incoming = true };
            flow.Place(new(() =>
            {
                owner.Op(IsList, LabelTag, bypass.Label);
                owner.Operand(XRegisterTag, 5);
                EmitFrameAllocation(6, 3);
                SaveOutgoingX(0, 0);
                SaveOutgoingX(1, 1);
                SaveOutgoingX(2, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    5,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(name.Value, 0);
                EmitBranchCall(fetch, location);
                owner.EmitAtomTest(0, missing.Name, presentBlock.Label);
                owner.EmitConstant(fallback, 0);
                JumpTo(joined.Label);
            }));
            flow.Place(presentBlock);
            flow.Place(joined);

            return true;
        }

        private Action? ReadImmediateReply(
            CursorFlow flow,
            Clause clause,
            int input,
            int first
        )
        {
            if (clause is not { Guard: null, Patterns: [Erlang.Pattern.Tuple outer, var ignored, Erlang.Pattern.Variable state] }
                || IsWildcard(state))
            {
                return null;
            }

            var registers = new Dictionary<string, ReplyValue>(StringComparer.Ordinal);
            var extra = outer.Items.Skip(2).Append(ignored).ToList();
            var item = outer.Items[1];
            if (item is Erlang.Pattern.Tuple tuple)
            {
                for (int i = 0; i < tuple.Items.Count; ++i)
                {
                    if (tuple.Items[i] is Erlang.Pattern.Variable variable && !IsWildcard(variable))
                    {
                        if (!registers.TryAdd(variable.Name, new(XRegisterTag, i - first)))
                        {
                            return null;
                        }
                        extra.Add(variable);
                    }
                }
            }
            else if (item is Erlang.Pattern.Variable variable && !IsWildcard(variable))
            {
                registers.Add(variable.Name, new(XRegisterTag, input));
                extra.Add(variable);
            }

            return IndependentVariables(extra, state) ? PlanRecordReply(
                flow,
                clause.Body,
                state,
                registers
            ) : null;
        }

        private bool PlanTaggedReplyRows(CursorFlow flow, CursorBlock entry, List<Clause> rows)
        {
            Erlang.Pattern Item(Clause row) => ((Erlang.Pattern.Tuple)row.Patterns[0]).Items[1];

            if (rows.Count < 4 || Item(rows[^1]) is not Erlang.Pattern.Variable
                || rows.SkipLast(1).Any(row => Item(row) is not (Erlang.Pattern.Tuple or Erlang.Pattern.Literal { Value: Atom })))
            {
                return false;
            }

            var triples = rows.Where(row => Item(row) is Erlang.Pattern.Tuple { Items.Count: 3 }).ToArray();
            var pairs = rows.Where(row => Item(row) is Erlang.Pattern.Tuple { Items.Count: 2 }).ToArray();
            var atoms = rows.Where(row => Item(row) is Erlang.Pattern.Literal).ToArray();
            if (triples.Length is not (1 or 2) || pairs.Length is not (1 or 2)
                || atoms.Length != 1 || triples.Length + pairs.Length + atoms.Length + 1 != rows.Count
                || Item(triples[^1]) is not Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom tag },
                    Erlang.Pattern.Variable, Erlang.Pattern.Variable]
                }
                || Item(pairs[^1]) is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable, Erlang.Pattern.Variable] })
            {
                return false;
            }

            var three = new CursorBlock { Incoming = true };
            var two = new CursorBlock { Incoming = true };
            var scalar = new CursorBlock { Incoming = true };
            var fallback = new CursorBlock { Incoming = true };
            entry.Emit = () => owner.EmitTupleArityDispatch(
                fallback.Label,
                [(2, two.Label), (3, three.Label)],
                4,
                typeFailure: scalar.Label
            );
            flow.Place(entry);

            three.Emit = () =>
            {
                owner.EmitTuplePart(4, 0, 0);
                owner.EmitAtomTest(0, tag.Name, fallback.Label);
                owner.EmitTuplePart(4, 1, 0);
                owner.EmitTuplePart(4, 2, 1);
            };
            flow.Place(three);
            var plain = new CursorBlock { Incoming = triples.Length > 1 };
            if (triples.Length == 2 && !PlanListOptionReply(
                flow,
                triples[0],
                tag,
                plain
            ))
            {
                return false;
            }

            plain.Emit = ReadImmediateReply(
                flow,
                triples[^1],
                4,
                1
            );
            flow.Place(plain);
            two.Emit = () =>
            {
                owner.EmitTuplePart(4, 0, 0);
                owner.EmitTuplePart(4, 1, 1);
            };
            flow.Place(two);
            var next = new CursorBlock { Incoming = pairs.Length > 1 };
            if (pairs.Length == 2)
            {
                if (Item(pairs[0]) is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal left, Erlang.Pattern.Literal right] }
                    || ReadImmediateReply(
                        flow,
                        pairs[0],
                        4,
                        0
                    ) is not { } special)
                {
                    return false;
                }

                flow.Place(new(() =>
                {
                    owner.Op(ExactEqualTest, LabelTag, next.Label);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(left.Value);
                    owner.Op(ExactEqualTest, LabelTag, next.Label);
                    owner.Operand(XRegisterTag, 1);
                    owner.LiteralOperand(right.Value);
                    special();
                }));
            }

            next.Emit = ReadImmediateReply(
                flow,
                pairs[^1],
                4,
                0
            );
            flow.Place(next);
            if (ReadImmediateReply(
                flow,
                atoms[0],
                4,
                0
            ) is not { } single)
            {
                return false;
            }

            scalar.Emit = () =>
            {
                owner.Op(ExactEqualTest, LabelTag, fallback.Label);
                owner.Operand(XRegisterTag, 4);
                owner.LiteralOperand(((Erlang.Pattern.Literal)Item(atoms[0])).Value);
                single();
            };
            flow.Place(scalar);
            fallback.Emit = ReadImmediateReply(
                flow,
                rows[^1],
                4,
                0
            );
            flow.Place(fallback);

            return true;
        }
    }
}

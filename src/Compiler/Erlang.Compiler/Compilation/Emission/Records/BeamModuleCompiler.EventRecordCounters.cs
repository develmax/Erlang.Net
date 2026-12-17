using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed class CounterStep(
            Atom? pattern,
            bool pair,
            int index,
            Expr.Binary operation,
            Integer delta
        )
        {
            internal Atom? Pattern { get; } = pattern;
            internal bool Pair { get; } = pair;
            internal int Index { get; } = index;
            internal Expr.Binary Operation { get; } = operation;
            internal Integer Delta { get; } = delta;
            internal int Label;
            internal int BadRecord;
        }

        private sealed class EventRecordPlan(
            Atom kind,
            Atom method,
            EntryCall target,
            Expr.RecordAccess payload
        )
        {
            internal Atom Kind { get; } = kind;
            internal Atom Method { get; } = method;
            internal EntryCall Target { get; } = target;
            internal Expr.RecordAccess Payload { get; } = payload;
            internal List<Atom> Keys { get; } = [];
            internal Expr.Binary? Append;
            internal Expr.Case? Dispatch;
            internal List<CounterStep> Steps { get; } = [];
            internal int Join;
            internal int Invalid;
        }

        private EventRecordPlan? ReadEventRecordPlan(Clause clause)
        {
            if (clause.Guard is not null || clause.Patterns.Count is not (4 or 5)
                || clause.Patterns is not [
                    Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Variable id,
                    Erlang.Pattern.Variable data, .., Erlang.Pattern.Variable record
                ] || clause.Body is not Expr.Sequence sequence)
            {
                return null;
            }

            var items = sequence.Items.Where((expr, index) => index == sequence.Items.Count - 1 || expr is not Expr.Literal).ToArray();
            if (items.Length is not (2 or 3)
                || items[0] is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable list, Value: Expr.List { Items.Count: 1 or 2, Tail: { } tail } entries
                }
                || items[^1] is not Expr.Call
                {
                    Arguments: [Expr.Literal { Value: Atom method }, Expr.List
                    {
                        Tail: null, Items: [
                        Expr.Literal { Value: Atom input }, Expr.Variable argument, Expr.RecordAccess { Value: Expr.Variable state } read
                    ]
                    }, var result]
                } invoke || !TryResolveOrdinaryCallTarget(invoke, out var module)
                || !kind.Equals(input) || list.Name != argument.Name || state.Name != record.Name
                || entries.Items.Count != clause.Patterns.Count - 3
                || !DistinctBindings(
                    id,
                    data,
                    record,
                    list
                ))
            {
                return null;
            }

            var row = new EventRecordPlan(
                kind,
                method,
                new EntryCall(
                    invoke,
                    module,
                    [],
                    []
                ),
                read
            );
            var bound = new HashSet<string>(StringComparer.Ordinal) { id.Name, data.Name, record.Name, list.Name };
            string? second = null;
            if (tail is Expr.Binary
                {
                    Operator: ErlangOperators.Append, Left: Expr.Variable lhs, Right: Expr.Variable rhs
                } append)
            {
                if (clause.Patterns.Count != 5 || clause.Patterns[3] is not Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable status, Erlang.Pattern.Variable extra]
                    } || !BindOnce(bound, status, extra) || lhs.Name != data.Name || rhs.Name != extra.Name)
                {
                    return null;
                }
                second = status.Name;
                row.Append = append;
            }
            else if (tail is not Expr.Variable variable || variable.Name != data.Name)
            {
                return null;
            }
            else if (clause.Patterns.Count == 5)
            {
                if (clause.Patterns[3] is not Erlang.Pattern.Variable reason || !BindOnce(bound, reason))
                {
                    return null;
                }
                second = reason.Name;
            }

            foreach (var entry in entries.Items)
            {
                if (entry is not Expr.Tuple { Items: [Expr.Literal { Value: Atom key }, Expr.Variable value] }
                    || value.Name != (row.Keys.Count == 0 ? id.Name : second))
                {
                    return null;
                }
                row.Keys.Add(key);
            }

            bool Add(Expr expression, Atom? tag, bool pair)
            {
                if (expression is not Expr.RecordUpdate
                    {
                        Value: Expr.Variable origin,
                        Fields: [
                        {
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                                Left: Expr.RecordAccess { Value: Expr.Variable operand } current,
                                Right: Expr.Literal { Value: Integer change }
                            } operation
                        } field]
                    } update || origin.Name != record.Name || operand.Name != record.Name
                    || update.Name != read.Name || update.Arity != read.Arity || field.Index != current.Index
                    || current.Name != read.Name || current.Arity != read.Arity
                    || row.Steps.Any(step => step.Pair == pair && Equals(step.Pattern, tag)))
                {
                    return false;
                }

                row.Steps.Add(new CounterStep(
                    tag,
                    pair,
                    field.Index,
                    operation,
                    change
                ));

                return true;
            }

            if (items.Length == 2)
            {
                if (result is Expr.Variable retained && retained.Name == record.Name)
                {
                    return row;
                }

                return row.Append is null && Add(result, null, false) ? row : null;
            }

            if (row.Append is null || items[1] is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable changed, Value: Expr.Case { Value: Expr.Variable tested } decision
                } || result is not Expr.Variable destination || tested.Name != second
                || !BindOnce(bound, changed) || destination.Name != changed.Name)
            {
                return null;
            }

            row.Dispatch = decision;
            foreach (var arm in decision.Clauses)
            {
                if (arm.Guard is not null)
                {
                    return null;
                }
                if (arm.Patterns is [Erlang.Pattern.Literal { Value: Atom atom }])
                {
                    if (!Add(arm.Body, atom, false))
                    {
                        return null;
                    }
                }
                else if (arm.Patterns is not [Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom tag }, var ignored]
                }] || !IsEffectWildcard(ignored) || !Add(arm.Body, tag, true))
                {
                    return null;
                }
            }

            if (row.Steps.Count(step => !step.Pair) != 1 || row.Steps.Count < 3)
            {
                return null;
            }

            row.Steps.Sort((a, b) => a.Pair != b.Pair ? b.Pair.CompareTo(a.Pair) : AtomDispatchOrder.Compare(b.Pattern!, a.Pattern!));

            return row;
        }

        private bool TryEmitEventRecordCounters(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [var left, var right]
                || ReadEventRecordPlan(left) is not { } a || ReadEventRecordPlan(right) is not { } b
                || a.Kind.Equals(b.Kind)
                || !HasOnlyLocalCalls(
                    function,
                    function.Arity,
                    (_, call) =>
                    call.Arguments[0] is Expr.Literal { Value: Atom tag } && (tag.Equals(a.Kind) || tag.Equals(b.Kind))
                ))
            {
                return false;
            }

            EventRecordPlan[] rows = [a, b];
            if (AtomDispatchOrder.Compare(a.Kind, b.Kind) < 0)
            {
                Array.Reverse(rows);
            }
            int failed = owner.nextLabel - 2;
            int second = 0;
            foreach (var row in rows)
            {
                if (row != rows[0])
                {
                    second = Label();
                }
                if (row.Dispatch is not null)
                {
                    foreach (var step in row.Steps)
                    {
                        step.Label = Label();
                    }
                    row.Join = Label();
                }
            }

            var errors = new List<(int Label, int Tag, int Register, BeamSourceLocation Source, bool BadRecord)>();
            foreach (var row in rows)
            {
                int source = row.Append is null ? function.Arity - 1 : 0;
                int tag = row.Append is null ? XRegisterTag : YRegisterTag;
                if (row.Dispatch is not null)
                {
                    foreach (var step in row.Steps)
                    {
                        step.BadRecord = Label();
                        errors.Add((step.BadRecord, tag, source, new BeamSourceLocation(location.File, step.Operation.SourceLine), true));
                    }
                    row.Invalid = Label();
                    errors.Add((row.Invalid, XRegisterTag, 1, new BeamSourceLocation(row.Dispatch.PreprocessorFile, row.Dispatch.SourceLine), false));
                }
                else
                {
                    row.Invalid = Label();
                    errors.Add((row.Invalid, tag, source, new BeamSourceLocation(row.Payload.PreprocessorFile, row.Payload.SourceLine), true));
                }
            }

            owner.EmitAtomTest(0, rows[0].Kind.Name, second);
            EmitEventRecordRow(rows[0], failed, function.Arity);
            Mark(second);
            EmitEventRecordRow(rows[1], failed, function.Arity);
            foreach (var failure in errors)
            {
                Mark(failure.Label);
                owner.EmitLine(failure.Source);
                owner.Op(failure.BadRecord ? BadRecord : CaseEnd, failure.Tag, failure.Register);
            }

            return true;
        }

        private void EmitEventRecordRow(EventRecordPlan row, int failed, int arity)
        {
            bool framed = row.Append is not null;
            int record = framed ? 0 : arity - 1;
            int source = framed ? YRegisterTag : XRegisterTag;
            var previous = owner.lastEmittedLine;
            if (row.Append is { } append)
            {
                EmitTupleArityGuard(3, 2, failed);
                EmitFrameAllocation(5, 3);
                owner.MoveRegister(
                    XRegisterTag,
                    4,
                    YRegisterTag,
                    0
                );
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    YRegisterTag,
                    1
                );
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    YRegisterTag,
                    2
                );
                owner.EmitTuplePart(3, 1, 1);
                owner.MoveToX0(XRegisterTag, 2);
                owner.EmitArithmeticLine(append.SourceLine, ref previous);
                Call(ErlangModuleNames.Module, append.Operator, 2);
            }

            EmitOwnedRecordHeap(row.Keys.Count * (3 + ConsHeapWords), framed ? 1 : arity);
            if (framed)
            {
                EmitSavedRecordField(1, 0, 1);
            }
            for (int i = row.Keys.Count - 1; i >= 0; i--)
            {
                int tuple = framed ? row.Dispatch is null ? 1 : 2 : i == 0 && row.Keys.Count > 1 ? 1 : 0;
                owner.EmitTupleHeader(XRegisterTag, 2, tuple);
                owner.LiteralOperand(row.Keys[i]);
                if (framed)
                {
                    owner.Operand(i == 0 ? YRegisterTag : XRegisterTag, i == 0 ? 2 : 1);
                }
                else
                {
                    owner.Operand(XRegisterTag, i == 0 ? 1 : 3);
                }

                EmitBranchCons(() => owner.Operand(XRegisterTag, tuple), !framed && i == row.Keys.Count - 1 ? 2 : 0, 0);
            }

            int width = row.Payload.Arity;
            var tag = Term.A(row.Payload.Name);

            void Update(CounterStep step, int live, int extra)
            {
                owner.EmitTuplePart(
                    record,
                    step.Index,
                    1,
                    source
                );
                owner.EmitArithmeticLine(step.Operation.SourceLine, ref previous);
                EmitCheckedArithmetic(step.Operation.Operator, live);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(step.Delta);
                owner.Operand(XRegisterTag, 1);
                EmitOwnedRecordHeap(width + 1 + extra, live);
                owner.Op(UpdateRecord, AtomTag, owner.Intern("copy"));
                owner.Operand(BeamWire.UnsignedTag, width);
                owner.EmitTypedRegister(record, TupleTypeBits, registerTag: source);
                owner.Operand(XRegisterTag, 1);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.Operand(BeamWire.UnsignedTag, step.Index + 1);
                owner.EmitTypedRegister(1, NumberTypeBits);
            }

            int cons = 3 * ConsHeapWords;
            if (row.Dispatch is not null)
            {
                var atom = row.Steps[^1];
                owner.Op(IsTuple, LabelTag, atom.Label);
                owner.Operand(XRegisterTag, 1);
                owner.Op(TestArity, LabelTag, row.Invalid);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.EmitTuplePart(1, 0, 2);
                EmitAtomMatrixSelection(2, row.Invalid, row.Steps.Where(step => step.Pair).Reverse().Select(step => (step.Pattern!, step.Label)));
                foreach (var step in row.Steps)
                {
                    Mark(step.Label);
                    if (!step.Pair)
                    {
                        owner.EmitAtomTest(1, step.Pattern!.Name, row.Invalid);
                    }
                    owner.EmitRecordTest(
                        step.BadRecord,
                        source,
                        record,
                        tag,
                        width
                    );
                    Update(step, 2, 0);
                    if (step.Pair)
                    {
                        JumpTo(row.Join);
                    }
                }

                Mark(row.Join);
                EmitOwnedRecordHeap(cons, 2);
            }
            else
            {
                owner.EmitRecordTest(
                    row.Invalid,
                    source,
                    record,
                    tag,
                    width
                );
                if (row.Steps.Count == 0)
                {
                    EmitOwnedRecordHeap(cons, framed ? 1 : arity);
                }
                else
                {
                    Update(row.Steps[0], arity, cons);
                }
            }

            bool changed = row.Steps.Count != 0;
            int payload = changed ? 2 : 1;
            owner.EmitTuplePart(
                record,
                row.Payload.Index,
                payload,
                source
            );
            EmitBranchCons(() => owner.Operand(XRegisterTag, payload), null, payload);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), payload, 0);
            EmitBranchCons(() => owner.LiteralOperand(row.Kind), 0, changed ? 0 : 1);
            if (changed)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
            }
            else
            {
                owner.MoveRegister(
                    source,
                    record,
                    XRegisterTag,
                    2
                );
            }
            owner.EmitConstant(row.Method, 0);
            if (framed)
            {
                EmitPreparedFrameTail(row.Target, previous, 3);
            }
            else
            {
                EmitRegisterTailTarget(row.Target.Call with { Module = row.Target.Module }, 3, previous);
            }
        }
    }
}

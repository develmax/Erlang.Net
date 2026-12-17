using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record EnvelopeEvent(
            Atom Outer,
            Term Kind,
            Atom Inner,
            Term Operation,
            Erlang.Pattern.Variable Sender,
            Erlang.Pattern.Variable Metadata,
            IReadOnlyList<Erlang.Pattern> Fields,
            Erlang.Pattern Destination,
            Expr.Sequence Actions
        );

        private sealed record EventSink(
            bool Pair,
            Atom? Retained,
            Term? Target,
            Expr.Call Project,
            Term Format,
            Expr.Call Write,
            Expr.Call? Release,
            Term? Result
        );

        private static EnvelopeEvent? ReadEnvelopeEvent(Clause clause)
        {
            if (clause is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable who, Erlang.Pattern.Literal kind,
                    Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom inner }, Erlang.Pattern.Literal op,
                        Erlang.Pattern.List { Tail: null, Items: { Count: >= 4 } fields }]
                        },
                    Erlang.Pattern.Variable timestamp]
                    }, var destination], Body: Expr.Sequence body
                })
            {
                return null;
            }

            return new(
                tag,
                kind.Value,
                inner,
                op.Value,
                who,
                timestamp,
                fields,
                destination,
                body
            );
        }

        private EventSink? ReadEventSink(EnvelopeEvent item, Erlang.Pattern.Variable head)
        {
            var shape = item.Destination;
            Erlang.Pattern.Variable? alias = null;
            if (shape is AliasPattern pattern && !TryReadPatternAlias(pattern, out alias, out shape))
            {
                return null;
            }
            Erlang.Pattern.Variable? ignored = null;
            if (shape is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable prefix, var target] })
            {
                ignored = prefix;
                shape = target;
            }
            bool pair = ignored is not null;
            var binding = alias ?? shape as Erlang.Pattern.Variable;
            if (binding is null || IsWildcard(binding) || IsWildcard(item.Metadata)
                || !IndependentVariables(
                    ignored is null ? [] : [ignored],
                    item.Sender,
                    item.Metadata,
                    head,
                    binding
                )
                || item.Actions.Items is not [
                    Expr.Catch
                {
                    Operand: Expr.Call
                    {
                        Arguments: [var receiver, Expr.Literal format,
                        Expr.List { Tail: null, Items: [Expr.Call project] }]
                    } write
                }, .., var done]
                || !MatchesVariables(project.Arguments, item.Metadata)
                || !TryResolveOrdinaryCallTarget(project, out _) || !TryResolveOrdinaryCallTarget(write, out _))
            {
                return null;
            }

            if (alias is not null && shape is Erlang.Pattern.Literal { Value: Atom value }
                && item.Actions.Items.Count == 2 && done is Expr.Variable result && result.Name == binding.Name)
            {
                Term? constant = receiver switch
                {
                    Expr.Literal literal => literal.Value,
                    Expr.Variable variable when !pair && variable.Name == binding.Name => value,
                    _ => null
                };

                return constant is null ? null : new(
                    pair,
                    value,
                    constant,
                    project,
                    format.Value,
                    write,
                    null,
                    null
                );
            }
            if (alias is null && receiver is Expr.Variable destination && destination.Name == binding.Name
                && item.Actions.Items is [_, Expr.Catch { Operand: Expr.Call close }, Expr.Literal answer]
                && MatchesVariables(close.Arguments, binding) && TryResolveOrdinaryCallTarget(close, out _))
            {
                return new(
                    pair,
                    null,
                    null,
                    project,
                    format.Value,
                    write,
                    close,
                    answer.Value
                );
            }

            return null;
        }

        private bool TryEmitTerminalEvents(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                { Guard: null, Patterns: [var unused, AliasPattern closed], Body: Expr.Variable kept },
                    var a, var b, var c, var d, var normal,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable state],
                    Body: Expr.Sequence { Items: [Expr.Catch { Operand: Expr.Call fallback }, Expr.Variable unchanged] }
                }]
                || !IsWildcard(unused) || !TryReadPatternAlias(closed, out var binding, out var shape)
                || shape is not Erlang.Pattern.Literal { Value: Atom end } || IsWildcard(binding) || binding.Name != kept.Name
                || !DistinctBindings(input, state) || !MatchesVariables(fallback.Arguments, state, input)
                || unchanged.Name != state.Name || !TryResolveOrdinaryCallTarget(fallback, out _)
                || ReadEnvelopeEvent(normal) is not
                {
                    Destination: Erlang.Pattern.Variable retained,
                    Actions.Items: [Expr.Catch { Operand: Expr.Call report }, Expr.Variable result]
                } general
                || !TryResolveOrdinaryCallTarget(report, out _) || retained.Name != result.Name
                || !IndependentVariables(
                    general.Fields,
                    retained,
                    general.Metadata,
                    general.Sender
                )
                || !DistinctBindings(retained, general.Metadata, general.Sender) || general.Fields.Any(IsWildcard))
            {
                return false;
            }

            var columns = general.Fields.Cast<Erlang.Pattern.Variable>().ToArray();
            var sources = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                [general.Sender.Name] = 0,
                [retained.Name] = 1,
                [columns[0].Name] = 3,
                [general.Metadata.Name] = 4
            };
            for (int i = 1; i < columns.Length; i++)
            {
                sources.Add(columns[i].Name, i + 4);
            }
            var moves = new List<(int Destination, int Source)>();
            for (int i = 0; i < report.Arguments.Count; i++)
            {
                if (report.Arguments[i] is not Expr.Variable argument || !sources.TryGetValue(argument.Name, out int register))
                {
                    return false;
                }
                if (register != i)
                {
                    moves.Add((i, register));
                }
            }

            var sinks = new List<EventSink>();
            var prefix = new List<Term>();
            var trailer = new List<Term>();
            Term? last = null;
            foreach (var row in new[] { a, b, c, d })
            {
                if (ReadEnvelopeEvent(row) is not { } special || !special.Outer.Equals(general.Outer)
                    || !special.Inner.Equals(general.Inner) || !special.Kind.Equals(general.Kind) || !special.Operation.Equals(general.Operation)
                    || special.Fields.Count != columns.Length || special.Fields is not [
                        Erlang.Pattern.Variable head, Erlang.Pattern.Literal { Value: Cons text }, ..,
                        Erlang.Pattern.List { Tail: null, Items: [Erlang.Pattern.Literal final] }]
                    || !special.Fields.Skip(2).SkipLast(1).All(p => p is Erlang.Pattern.Literal)
                    || ReadEventSink(special, head) is not { } sink)
                {
                    return false;
                }
                var literals = new List<Term>();
                Term rest = text;
                while (rest is Cons cons)
                {
                    literals.Add(cons.Head);
                    rest = cons.Tail;
                }
                var suffix = special.Fields.Skip(2).SkipLast(1).Cast<Erlang.Pattern.Literal>().Select(field => field.Value).ToArray();
                if (rest is not Nil || last is not null && (!last.Equals(final.Value) || !prefix.SequenceEqual(literals) || !trailer.SequenceEqual(suffix)))
                {
                    return false;
                }
                prefix = literals;
                trailer = suffix.ToList();
                last = final.Value;
                sinks.Add(sink);
            }
            if (sinks is not [{ Pair: true, Retained: not null } pairValue, { Pair: false, Retained: not null } singleValue,
                { Pair: true, Result: not null } pairAny, { Pair: false, Result: not null } singleAny]
                || !pairAny.Result.Equals(singleAny.Result))
            {
                return false;
            }

            int start = Label();
            int donePair = Label();
            int dynamicPair = Label();
            int pairCaught = Label();
            int closePair = Label();
            int pairClosed = Label();
            int atom = Label();
            int doneAtom = Label();
            int any = Label();
            int anyCaught = Label();
            int closeAny = Label();
            int anyClosed = Label();
            int finish = Label();
            int ordinary = Label();
            int reportCaught = Label();
            int other = Label();
            int fallbackCaught = Label();
            int complete = Label();
            owner.EmitAtomTest(1, end.Name, start);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(start);
            Tagged(0, 5, general.Outer);
            owner.EmitTuplePart(0, 2, 2);
            Exact(2, general.Kind, other);
            owner.EmitTuplePart(0, 3, 2);
            Tagged(2, 3, general.Inner);
            owner.EmitTuplePart(2, 1, 3);
            Exact(3, general.Operation, other);
            owner.EmitTuplePart(2, 2, 2);
            owner.EmitNonemptyList(2, other);
            owner.EmitListParts(
                2,
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            owner.EmitNonemptyList(2, other);
            owner.EmitTuplePart(0, 4, 4);
            owner.EmitListParts(
                2,
                XRegisterTag,
                5,
                XRegisterTag,
                2
            );
            MatchItems(prefix, 5, ordinary);
            owner.EmitNilTest(XRegisterTag, 7, ordinary);
            MatchItems(trailer, 2, other);
            owner.EmitNonemptyList(7, ordinary);
            owner.EmitListParts(
                7,
                XRegisterTag,
                6,
                XRegisterTag,
                7
            );
            owner.EmitNonemptyList(6, ordinary);
            owner.EmitListParts(
                6,
                XRegisterTag,
                8,
                XRegisterTag,
                6
            );
            Exact(8, last!, ordinary);
            owner.EmitNilTest(XRegisterTag, 6, ordinary);
            owner.EmitNilTest(XRegisterTag, 7, ordinary);

            owner.Op(IsTuple, LabelTag, atom);
            owner.Operand(XRegisterTag, 1);
            owner.Op(TestArity, LabelTag, any);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(1, 1, 0);
            owner.EmitAtomTest(0, pairValue.Retained.Name, dynamicPair);
            EmitSink(pairValue, 1, donePair);
            Mark(dynamicPair);
            EmitSink(
                pairAny,
                0,
                pairCaught,
                closePair,
                pairClosed
            );
            Mark(atom);
            owner.EmitAtomTest(1, singleValue.Retained.Name, any);
            EmitSink(singleValue, 1, doneAtom);
            Mark(any);
            EmitSink(
                singleAny,
                1,
                anyCaught,
                closeAny,
                anyClosed
            );
            Mark(finish);
            owner.EmitConstant(pairAny.Result, 0);
            owner.EmitFrameReturn(2);

            Mark(ordinary);
            for (int i = 2; i < columns.Length; i++)
            {
                owner.EmitNonemptyList(2, other);
                owner.EmitListParts(
                    2,
                    XRegisterTag,
                    i + 4,
                    XRegisterTag,
                    2
                );
            }
            owner.EmitNilTest(XRegisterTag, 2, other);
            owner.EmitTuplePart(0, 1, 0);
            Begin(columns.Length + 4, 1, reportCaught);
            owner.EmitOrderedTailMoves(moves, []);
            EmitBranchCall(report, location);
            Catch(reportCaught, complete, true);
            Mark(other);
            Begin(2, 1, fallbackCaught);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCall(fallback, location);
            Catch(fallbackCaught, complete, false);
            Mark(complete);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(2);

            return true;

            void MatchItems(List<Term> items, int startRegister, int fail)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    int source = i == 0 ? startRegister : 7;
                    owner.EmitNonemptyList(source, i == 0 ? fail : ordinary);
                    owner.EmitListParts(
                        source,
                        XRegisterTag,
                        6,
                        XRegisterTag,
                        7
                    );
                    Exact(6, items[i], ordinary);
                }
            }

            void Tagged(int register, int arity, Atom tag)
            {
                owner.Op(IsTaggedTuple, LabelTag, other);
                owner.Operand(XRegisterTag, register);
                owner.Operand(BeamWire.UnsignedTag, arity);
                owner.LiteralOperand(tag);
            }

            void Exact(int inputRegister, Term expected, int fail)
            {
                owner.Op(ExactEqualTest, LabelTag, fail);
                owner.Operand(XRegisterTag, inputRegister);
                owner.LiteralOperand(expected);
            }

            void Begin(int live, int source, int handler)
            {
                EmitFrameAllocation(live, 2);
                SaveOutgoingX(source, 0);
                owner.Op(TryEnter, YRegisterTag, 1);
                owner.Operand(LabelTag, handler);
            }

            void Catch(int handler, int destination, bool jump)
            {
                owner.Op(TryEnd, YRegisterTag, 1);
                JumpTo(destination);
                Mark(handler);
                owner.Op(TryCase, YRegisterTag, 1);
                if (jump)
                {
                    JumpTo(destination);
                }
            }

            void EmitSink(
                EventSink sink,
                int source,
                int caught,
                int release = 0,
                int closedLabel = 0
            )
            {
                Begin(5, source, caught);
                owner.MoveToX0(XRegisterTag, 4);
                var at = EmitBranchCall(sink.Project, location);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 2);
                owner.EmitConstant(sink.Format, 1);
                if (sink.Target is not null)
                {
                    owner.EmitConstant(sink.Target, 0);
                }
                else
                {
                    ReloadOutgoingY(0, 0);
                }
                EmitBranchCall(sink.Write, at);
                if (sink.Release is null)
                {
                    Catch(caught, complete, true);

                    return;
                }

                Catch(caught, release, false);
                Mark(release);
                owner.Op(TryEnter, YRegisterTag, 1);
                owner.Operand(LabelTag, closedLabel);
                ReloadOutgoingY(0, 0);
                owner.EmitSlotKills([0]);
                EmitBranchCall(sink.Release, location);
                Catch(closedLabel, finish, sink.Pair);
            }
        }
    }
}

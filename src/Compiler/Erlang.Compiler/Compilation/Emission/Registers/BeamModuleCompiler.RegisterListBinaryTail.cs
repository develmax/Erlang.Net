using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RegisterListBinaryTail(
            Expr.Call Call,
            Expr.Bits Bits,
            int Output,
            List<BinaryConstructionSegment> Segments
        );

        private RegisterListBinaryTail? ReadRegisterListBinaryTail(Expr body, Erlang.Pattern.Variable[] parameters)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || parameters.Length < 3 || parameters.Length - 1 > BeamWire.MaximumArity
                || !DistinctBindings(parameters)
                || body is not Expr.Call { Module: null, DynamicRemote: false } call
                || call.Arguments.Count != parameters.Length - 1
                || !entries.ContainsKey((call.Function, call.Arguments.Count)))
            {
                return null;
            }

            int output = call.Arguments.ToList().FindIndex(argument => argument is Expr.Bits);
            if (output < 0 || call.Arguments[output] is not Expr.Bits { Segments.Count: > 0 } bits
                || bits.Segments.Any(segment => segment is not
                {
                    Type: BitSegmentTypes.Binary, Size: null, Unit: BitSyntaxDefaults.BinaryUnit, Endian: BitByteOrders.Big,
                    Signed: false, IsStringLiteral: false, Value: Expr.Variable
                }))
            {
                return null;
            }

            var available = parameters.Select(v => v.Name).ToHashSet(StringComparer.Ordinal);
            if (bits.Segments.Any(segment => !available.Contains(((Expr.Variable)segment.Value).Name)))
            {
                return null;
            }

            // Except for the binary there may be one pure tuple after it.
            // Keep forwarded values distinct for the parallel copy scheduler.
            // A match or call would require an independent failure continuation.
            bool hasTuple = false;
            var forwarded = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < call.Arguments.Count; i++)
            {
                if (i == output)
                {
                    continue;
                }

                if (call.Arguments[i] is Expr.Tuple { Items.Count: > 0 } tuple && i > output && !hasTuple
                    && tuple.Items.All(item => item is Expr.Variable field && available.Contains(field.Name)))
                {
                    hasTuple = true;
                    continue;
                }

                if (call.Arguments[i] is not Expr.Variable value || !available.Contains(value.Name) || !forwarded.Add(value.Name))
                {
                    return null;
                }
            }

            return new(
                call,
                bits,
                output,
                ReadBinaryConstruction(bits)
            );
        }

        private void EmitRegisterListBinaryTail(
            RegisterListBinaryTail plan,
            IReadOnlyDictionary<string, int> registers,
            int live
        )
        {
            var at = location;
            owner.EmitArithmeticLine(plan.Bits.SourceLine, ref at);
            // Neither the list in X0 nor its cursor is live after is_nil.
            // Prefer the outgoing slot unless it contains a later input.
            var forwarded = plan.Call.Arguments.OfType<Expr.Variable>().Select(value => registers[value.Name]).ToHashSet();
            var tuple = plan.Call.Arguments.OfType<Expr.Tuple>().SingleOrDefault();
            var sources = tuple?.Items.Cast<Expr.Variable>().Select(field => registers[field.Name]).ToArray() ?? [];
            int destination = forwarded.Contains(plan.Output) || sources.Contains(plan.Output) ? 0 : plan.Output;
            int words = tuple is null ? 0 : sources.Length + 1;
            owner.BeginBinaryConstruction(
                0,
                live,
                BinaryConstructionResultUnit(plan.Segments),
                destination,
                plan.Segments.Count,
                words
            );
            foreach (var segment in plan.Segments)
            {
                EmitBinaryConstructionSegment(segment);
                owner.Operand(XRegisterTag, registers[((Expr.Variable)segment.Value).Name]);
                owner.LiteralOperand(((Expr.Literal)segment.Size).Value);
            }

            var moves = new List<(int Destination, int Source)>();
            for (int i = 0; i < plan.Call.Arguments.Count; i++)
            {
                int from;
                if (i == plan.Output)
                {
                    from = destination;
                }
                else if (plan.Call.Arguments[i] is Expr.Variable variable)
                {
                    from = registers[variable.Name];
                }
                else
                {
                    // The tuple reads its operands before overwriting its result.
                    from = i;
                    if (forwarded.Contains(from) || from == destination)
                    {
                        from = Enumerable.Range(0, live).First(slot => slot != destination && !forwarded.Contains(slot));
                    }

                    owner.EmitTupleHeader(XRegisterTag, sources.Length, from);
                    foreach (int source in sources)
                    {
                        owner.Operand(XRegisterTag, source);
                    }
                }

                if (i != from)
                {
                    moves.Add((i, from));
                }
            }

            owner.EmitOrderedTailMoves(moves, []);
            EmitRegisterTailTarget(plan.Call, plan.Call.Arguments.Count);
        }
    }
}

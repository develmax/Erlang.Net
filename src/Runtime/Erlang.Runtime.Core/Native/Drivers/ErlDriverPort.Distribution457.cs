namespace Erlang;

internal sealed unsafe partial class ErlDriverPort
{
    internal void OutputDistribution457(byte[] bytes)
        => Invoke(
            0,
            true,
            () =>
        {
            if (!started) throw new InvalidOperationException(ErlDriverHostNames.InvalidFrame);
            var vector = Entry.Callback<ErlDriverEntryTypes.Binary>(ErlDriverEntryNames.OutputVector);
            if (vector is not null)
            {
                using var input = new ErlDriverDistributionVector(memory, layout457, bytes);
                vector(data, input.Pointer);
            }
            else
            {
                var output = Entry.Callback<ErlDriverEntryTypes.Output>(ErlDriverEntryNames.Output);
                if (output is not null)
                    fixed (byte* input = bytes) output(data, (nint)input, checked((nuint)bytes.Length));
            }

            return true;
        }
        );
}

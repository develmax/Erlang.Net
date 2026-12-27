namespace Erlang;

internal static class SourceLoadNifFilename
{
    internal static bool IsValidUtf8(Term value) => TryValidate(value, out _);

    internal static bool TryValidate(Term value, out byte[]? binaryBytes)
    {
        binaryBytes = null;
        if (value is BitString binary)
        {
            if (!binary.IsBinary)
                return false;

            // erts_convert_filename_to_encoding rejects NUL before choosing a platform.
            // Other binary bytes pass through unchanged, even when they are not UTF-8.
            binaryBytes = binary.ToArray();

            return !binaryBytes.AsSpan().Contains((byte)0);
        }

        if (value is not Cons and not Nil)
            return false;
        var pending = new Stack<Term>();
        while (true)
        {
            while (value is Cons cell)
            {
                switch (cell.Head)
                {
                    case Integer number:
                        if (number.Value < SourceLoadNifFilenameParameters.MinimumCodePoint
                            || number.Value > SourceLoadNifFilenameParameters.MaximumCodePoint
                            || number.Value >= SourceLoadNifFilenameParameters.FirstSurrogate
                                && number.Value <= SourceLoadNifFilenameParameters.LastSurrogate)
                            return false;
                        break;
                    case Nil:
                        break;
                    case Cons:
                        pending.Push(cell.Tail);
                        value = cell.Head;
                        continue;
                    default:
                        return false;
                }
                value = cell.Tail;
            }
            if (value is not Nil)
                return false;
            if (pending.Count == 0)
                return true;
            value = pending.Pop();
        }
    }
}

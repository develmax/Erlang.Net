namespace Erlang;

internal static class ReOptions
{
    private static Term[] Items(Term options)
    {
        try
        {
            return Cons.Items(options).ToArray();
        }
        catch (ErlangException)
        {
            throw new ReBadOption();
        }
    }

    private static bool ExecutionOnly(string name) => name is ReOptionNames.Notempty or ReOptionNames.NotemptyAtstart
        or ReOptionNames.Notbol or ReOptionNames.Noteol or ReOptionNames.Global or ReOptionNames.ReportErrors;

    private static bool HeldTuple(TupleTerm tuple)
    {
        if (tuple.Items.Count == 3 && tuple.Items[0].Equals(Term.A(ReOptionNames.Capture))) return true;
        if (tuple.Items.Count != 2 || tuple.Items[0] is not Atom key) throw new ReBadOption();
        if (key.Name == ReProtocolNames.Newline)
        {
            if (tuple.Items[1] is not Atom { Name: ReOptionNames.Cr or ReOptionNames.Crlf or ReOptionNames.Lf or ReOptionNames.Nul or ReOptionNames.Anycrlf or ReOptionNames.Any }) throw new ReBadOption();

            return false;
        }
        if (key.Name == ReOptionNames.Capture) return true;
        if (key.Name is ReOptionNames.Offset or ReOptionNames.MatchLimit or ReOptionNames.MatchLimitRecursion)
        {
            if (tuple.Items[1] is not Integer number || number.Value < 0 || number.Value > int.MaxValue) throw new ReBadOption();

            return true;
        }
        throw new ReBadOption();
    }

    internal static bool Compile(Term options)
    {
        bool unicode = false;
        foreach (var option in Items(options))
        {
            if (option is Atom { Name: ReAtomNames.Unicode }) unicode = true;
            else if (option is Atom atom && ReNames.ValidHeldOptions.Contains(atom.Name))
            {
                if (ExecutionOnly(atom.Name)) throw new ReBadOption();
                throw new NotSupportedException(ReNames.Unsupported);
            }
            else if (option is TupleTerm tuple)
            {
                if (HeldTuple(tuple)) throw new ReBadOption();
                throw new NotSupportedException(ReNames.Unsupported);
            }
            else throw new ReBadOption();
        }

        return unicode;
    }

    internal static ReCaptureMode Run(Term options)
    {
        if (options is Nil) return ReCaptureMode.Index;
        Term[] items = Items(options);
        bool binary = items.Length == 1 && items[0] is TupleTerm { Items.Count: 3 } capture
            && capture.Items[0].Equals(Term.A(ReOptionNames.Capture))
            && capture.Items[1] is Atom { Name: ReCaptureNames.All }
            && capture.Items[2] is Atom { Name: ReCaptureNames.Binary };
        bool none = items.Length == 1 && items[0] is TupleTerm { Items.Count: 2 } noCapture
            && noCapture.Items[0].Equals(Term.A(ReOptionNames.Capture))
            && noCapture.Items[1] is Atom { Name: ReCaptureNames.None };
        foreach (var option in items)
        {
            if (option is Atom atom && (atom.Name == ReAtomNames.Unicode || ReNames.ValidHeldOptions.Contains(atom.Name))) continue;
            if (option is TupleTerm tuple)
            {
                HeldTuple(tuple);
                continue;
            }
            throw new ReBadOption();
        }
        if (binary) return ReCaptureMode.Binary;
        if (none) return ReCaptureMode.None;
        throw new NotSupportedException(ReNames.Unsupported);
    }
}

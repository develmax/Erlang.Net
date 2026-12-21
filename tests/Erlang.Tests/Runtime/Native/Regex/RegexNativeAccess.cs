namespace Erlang.Tests;

internal static class RegexNativeAccess
{
    internal static string Admission()
    {
        for (DirectoryInfo? path = new(AppContext.BaseDirectory); path is not null; path = path.Parent)
        {
            string candidate = Path.Combine(path.FullName, RegexNativeNames.AdmissionRelative);
            if (File.Exists(candidate)) return candidate;
        }
        throw new FileNotFoundException(RegexNativeNames.AdmissionRelative);
    }

    internal static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException(RegexNativeNames.Failed);
    }

    internal static async ValueTask<Term> Call(ProcessContext context, string function, params Term[] arguments)
        => await context.Runtime.Modules.Call(
            context,
            RegexNativeNames.Module,
            function,
            arguments
        );

    internal static Term Pattern(Term result)
    {
        Require(result is TupleTerm { Items.Count: 2 } value && value.Items[0].Equals(Term.A(RegexNativeNames.Ok)));

        return ((TupleTerm)result).Items[1];
    }

    internal static Term Match(long start, long length) => Term.Tuple(Term.A(RegexNativeNames.MatchAtom), Term.List(Term.Tuple(Term.I(start), Term.I(length))));

    internal static void Empty(RuntimeRegexEngine411 engine)
    {
        var report = engine.Report;
        Require(report.Closed && report.Active == 0 && report.RetainedCodes == 0 && report.CodesCreated == report.CodesFreed && report.MatchDataCreated == report.MatchDataFreed && report.LibraryFreed);
    }
}

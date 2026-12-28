namespace Erlang;

internal static class SchedulerSource
{
    private const string File = "scheduler.erl";
    internal const string CreateSample = "create_sample";
    internal const string Tag = "sched_tag";
    internal const string TagFunction = "-create_sample/2-fun-0-";
    internal const string ZipFunction = "-utilization/2-zlc$^0/2-0-";
    internal const string FoldFunction = "-utilization/2-fun-1-";
    internal const string Accumulate = "acc";
    internal const string SafeDivide = "safe_div";
    internal const string Percent = "percent";
    internal const int SampleStatistics = 114;
    internal const int Enable = 116;
    internal const int ReadStatistics = 146;
    internal const int Sort = 154;
    internal const int Map = 155;
    internal const int UnaryClause = 234;
    internal const int Start = 235;
    internal const int First = 236;
    internal const int Wait = 237;
    internal const int Second = 238;
    internal const int Stop = 239;
    internal const int Current = 244;
    internal const int BinaryClause = 260;
    internal const int Subtract = 261;
    internal const int Generate = 262;
    internal const int Fold = 264;
    internal const int Ratio = 265;
    internal const int FormatRatio = 266;
    internal const int Add = 267;
    internal const int Total = 272;
    internal const int Reverse = 273;
    internal const int Available = 274;
    internal const int Quota = 277;
    internal const int Weight = 282;
    internal const int FormatWeight = 283;
    internal const int FormatTotal = 285;
    internal const int FilterSecond = 289;
    internal const int FilterFirst = 293;
    internal const int AccClause = 296;
    internal const int Sum = 299;
    internal const int Divide = 309;
    internal const int NormalCount = 313;
    internal const int CpuCount = 314;
    internal const int Format = 323;

    internal static IDisposable Scope(
        ProcessContext context,
        string function,
        int arity,
        int line
    ) => context.EnterGeneratedFunction(
        SchedulerModule.Name,
        function,
        arity,
        Term.List(
            Term.Tuple(Term.A(ErlangSourceLocationNames.File), Term.String(File)),
            Term.Tuple(Term.A(ErlangSourceLocationNames.Line), Term.I(line))
        ),
        new object()
    );

    internal static IDisposable Unary(ProcessContext context, int line)
        => Scope(
            context,
            SchedulerFunctionNames.Utilization,
            1,
            line
        );

    internal static IDisposable Binary(ProcessContext context, int line)
        => Scope(
            context,
            SchedulerFunctionNames.Utilization,
            2,
            line
        );

    internal static ErlangException Clause(
        ProcessContext context,
        string function,
        int line,
        params Term[] arguments
    )
    {
        using var frame = Scope(
            context,
            function,
            arguments.Length,
            line
        );

        return context.CaptureSourceFailure(new ErlangException(ErlangErrorReasons.FunctionClause), arguments);
    }
}

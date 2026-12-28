// SPDX-License-Identifier: Apache-2.0
// Restricted re:compile/2 and re:run/3 calls from OTP-29.2.1 filelib and rand.
using System.Text;
using System.Text.RegularExpressions;
using static Erlang.ManagedRegexNames;

namespace Erlang;

internal static partial class ManagedFilenameRegex
{
    private static readonly UTF8Encoding Utf8 = new(false, true);

    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(target =>
        {
            target.RegisterReviewedManagedLibrary789(
                ReNames.Module,
                ReFacetNames.Compile,
                2,
                Compile
            );
            target.RegisterReviewedManagedLibrary789(
                ReNames.Module,
                ReFacetNames.Run,
                3,
                Run
            );
        });

    private static async ValueTask<Term> Compile(ProcessContext context, IReadOnlyList<Term> args)
    {
        bool unicode;
        try
        {
            unicode = ReOptions.Compile(args[1]);
        }
        catch (ReBadOption)
        {
            throw InvalidOption(context, args, ReFacetNames.Compile);
        }
        catch (NotSupportedException)
        {
            throw new NotSupportedException(Option);
        }

        string expression;
        try
        {
            expression = await Input(
                context,
                args,
                unicode,
                true
            );
        }
        catch (DecoderFallbackException error)
        {
            if (error.BytesUnknown is [>= IllegalByte])
                return Failure(InvalidByte, error.Index);
            throw new NotSupportedException(InvalidUtf8);
        }

        var (pattern, failure) = Parse(expression, unicode);
        if (failure is not null)
            return failure;

        var reference = context.Runtime.ReferenceResources.CreateManagedRegex(pattern!);

        return Term.Tuple(
            Term.A(ReAtomNames.Ok),
            Term.Tuple(
                Term.A(ReNames.Pattern),
                pattern!.CaptureCount,
                pattern.UnicodeFlag,
                Term.I(0),
                reference
            )
        );
    }

    private static async ValueTask<Term> Run(ProcessContext context, IReadOnlyList<Term> args)
    {
        if (GlobalOptions(args[2], out bool utf, out string newline))
            return await RunGlobal(
                context,
                args,
                utf,
                newline
            );
        try
        {
            if (ReOptions.Run(args[2]) != ReCaptureMode.None)
                throw new NotSupportedException(Option);
        }
        catch (ReBadOption)
        {
            throw InvalidOption(context, args, ReFacetNames.Run);
        }
        catch (NotSupportedException)
        {
            throw new NotSupportedException(Option);
        }

        var pattern = args[1];
        if (pattern is TupleTerm { Items: [Atom { Name: ReNames.Pattern }, var count, var unicode, var crlf, ReferenceTerm reference] })
        {
            using var lease = context.Runtime.ReferenceResources.AcquireManagedRegex(reference);
            if (lease is null || !lease.Value.CaptureCount.Equals(count) || !lease.Value.UnicodeFlag.Equals(unicode) || !crlf.Equals(Term.I(0)))
                throw new ErlangException(ErlangErrorReasons.BadArgument);

            return await Match(context, args, lease.Value);
        }

        var bytes = await BinaryWrapperOutput.Flatten(context, pattern);
        if (bytes.ByteLength > MaximumPattern)
            throw new NotSupportedException(Limit);
        var (parsed, _) = Parse(Encoding.Latin1.GetString(bytes.ToArray()), false);
        if (parsed is null)
            throw new ErlangException(ErlangErrorReasons.BadArgument);

        return await Match(context, args, parsed);
    }

    private static async ValueTask<Term> Match(ProcessContext context, IReadOnlyList<Term> args, ManagedFilenamePattern pattern)
    {
        try
        {
            var text = await Input(
                context,
                args,
                pattern.Unicode,
                false
            );
            context.Cancellation.ThrowIfCancellationRequested();
            var result = pattern.Expression.IsMatch(text);
            context.Cancellation.ThrowIfCancellationRequested();

            return Term.A(result ? ReAtomNames.Match : ReAtomNames.Nomatch);
        }
        catch (DecoderFallbackException)
        {
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        }
        catch (RegexMatchTimeoutException)
        {
            throw new NotSupportedException(ManagedRegexNames.Timeout);
        }
    }

    private static async ValueTask<string> Input(
        ProcessContext context,
        IReadOnlyList<Term> args,
        bool unicode,
        bool compile
    )
    {
        var value = args[0];
        BitString bytes;
        if (unicode && value is not BitString { IsBinary: true })
        {
            try
            {
                var converted = await context.Runtime.Modules.Call(
                    context,
                    UnicodeNativeNames.Module,
                    UnicodeNativeNames.ToBinary,
                    value,
                    Term.A(ReAtomNames.Unicode)
                );
                bytes = converted as BitString ?? throw new ErlangException(ErlangErrorReasons.BadArgument);
            }
            catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Error)
            {
                var line = compile ? UnicodeCompile : UnicodeRun;
                var function = compile ? ReFacetNames.Compile : ReFacetNames.Run;
                using var site = context.EnterGeneratedFunction(
                    ReNames.Module,
                    function,
                    args.Count,
                    Term.List(
                        Term.Tuple(Term.A(ErlangSourceLocationNames.File), Term.String(Source)),
                        Term.Tuple(Term.A(ErlangSourceLocationNames.Line), Term.I(line))
                    ),
                    new object()
                );
                throw context.CaptureSourceFailure(new ErlangException(error.Reason), args);
            }
        }
        else
            bytes = await BinaryWrapperOutput.Flatten(context, value);

        if (bytes.ByteLength > (compile ? MaximumPattern : MaximumSubject))
            throw new NotSupportedException(Limit);

        return (unicode ? Utf8 : Encoding.Latin1).GetString(bytes.ToArray());
    }

    private static ErlangException InvalidOption(ProcessContext context, IReadOnlyList<Term> args, string function)
        => context.CaptureNativeFailureWithInfo(
            new ErlangException(ErlangErrorReasons.BadArgument),
            ReNames.Module,
            function,
            args,
            new MapTerm([
                new(Term.A(RuntimeExceptionNames.Module), Term.A(ReNames.Formatter)),
                new(Term.A(ReNames.Cause), Term.A(ReNames.BadOption))
            ])
        );

    private static Term Failure(string message, int offset)
        => Term.Tuple(Term.A(ReAtomNames.Error), Term.Tuple(Term.String(message), Term.I(offset)));
}

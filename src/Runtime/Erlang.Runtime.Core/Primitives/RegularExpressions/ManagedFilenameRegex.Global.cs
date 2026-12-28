// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/stdlib/src/re.erl, process_parameters, loopexec and forward.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using static Erlang.ManagedRegexNames;

namespace Erlang;

internal static partial class ManagedFilenameRegex
{
    private static bool GlobalOptions(Term options, out bool unicode, out string newline)
    {
        bool global = false, captures = false, specified = false;
        unicode = false;
        newline = ReOptionNames.Lf;
        while (options is Cons item)
        {
            options = item.Tail;
            switch (item.Head)
            {
                case Atom { Name: ReOptionNames.Global }:
                    global = true;
                    break;
                case Atom { Name: ReAtomNames.Unicode }:
                    unicode = true;
                    break;
                case TupleTerm { Items: [Atom { Name: ReOptionNames.Capture }, Atom { Name: Subcaptures }, Atom { Name: ReCaptureNames.Binary }] }
                    when !captures:
                    captures = true;
                    break;
                case TupleTerm
                {
                    Items: [Atom { Name: ReProtocolNames.Newline }, Atom
                    {
                        Name: ReOptionNames.Any or ReOptionNames.Lf
                    or ReOptionNames.Anycrlf or ReOptionNames.Crlf
                    } convention]
                } when !specified:
                    specified = true;
                    newline = convention.Name;
                    break;
                default:
                    return false;
            }
        }

        return options is Nil && global && captures;
    }

    private static async ValueTask<Term> RunGlobal(
        ProcessContext context,
        IReadOnlyList<Term> args,
        bool unicode,
        string newline
    )
    {
        try
        {
            if (args[1] is TupleTerm { Items: [Atom { Name: ReNames.Pattern }, var count, var flag, var crlf, ReferenceTerm reference] })
            {
                using var lease = context.Runtime.ReferenceResources.AcquireManagedRegex(reference);
                if (unicode || newline != ReOptionNames.Lf || lease == null || !lease.Value.CaptureCount.Equals(count)
                    || !lease.Value.UnicodeFlag.Equals(flag) || !crlf.Equals(Term.I(0)))
                    throw new ErlangException(ErlangErrorReasons.BadArgument);
                var subject = await Input(
                    context,
                    args,
                    lease.Value.Unicode,
                    false
                );

                return await Collect(
                    context,
                    subject,
                    lease.Value,
                    false
                );
            }

            var expression = await Input(
                context,
                [args[1], args[2]],
                unicode,
                true
            );
            var (pattern, _) = Parse(expression, unicode, newline);
            if (pattern == null) throw new ErlangException(ErlangErrorReasons.BadArgument);
            string text = await Input(
                context,
                args,
                unicode,
                false
            );

            return await Collect(
                context,
                text,
                pattern,
                newline != ReOptionNames.Lf
            );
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

    private static async ValueTask<Term> Collect(
        ProcessContext context,
        string text,
        ManagedFilenamePattern pattern,
        bool crlf
    )
    {
        var matches = new List<Term>();
        Encoding encoding = pattern.Unicode ? Utf8 : Encoding.Latin1;
        Regex? retry = null;
        int offset = 0, empty = -1, slots = 0, bytes = 0;
        long started = Stopwatch.GetTimestamp();

        void Append(Match match)
        {
            int last = match.Groups.Count - 1;
            while (last > 0 && !match.Groups[last].Success) --last;
            slots += last + 1;
            if (slots > CaptureLimit) throw new NotSupportedException(Limit);
            Term result = Nil.Value;
            for (int i = last; i > 0; --i)
            {
                // PCRE drops absent groups at the end and retains an empty
                // binary in every unmatched slot preceding a captured group.
                string value = match.Groups[i].Value;
                bytes += encoding.GetByteCount(value);
                if (bytes > MaximumSubject * 4) throw new NotSupportedException(Limit);
                result = new Cons(BitString.FromOwnedBytes(encoding.GetBytes(value)), result);
            }
            matches.Add(result);
        }

        while (offset <= text.Length)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            if (Stopwatch.GetElapsedTime(started).TotalMilliseconds > DeadlineMilliseconds)
                throw new NotSupportedException(ManagedRegexNames.Timeout);
            Match match = pattern.Expression.Match(text, offset);
            if (!match.Success) break;
            if (match.Length != 0)
            {
                Append(match);
                offset = match.Index + match.Length;
            }
            else
            {
                if (empty != match.Index) Append(match);
                empty = match.Index;
                // A zero-length match must be followed by a second attempt
                // anchored at the search offset with empty matches disabled.
                // Use the already translated subset and a bounded retry.
                retry ??= new Regex(
                    NonemptyStart + pattern.Expression + NonemptyEnd,
                    RegexOptions.CultureInvariant,
                    TimeSpan.FromMilliseconds(DeadlineMilliseconds)
                );
                Match extra = retry.Match(text, offset);
                if (extra.Success && extra.Length > 0)
                {
                    Append(extra);
                    offset = match.Index + extra.Length;
                }
                else if (match.Index != offset && match.Index != text.Length) offset = match.Index;
                else
                {
                    int index = match.Index;
                    bool pair = index + 1 < text.Length && (crlf && text[index] == '\r' && text[index + 1] == '\n'
                        || pattern.Unicode && char.IsSurrogatePair(text, index));
                    offset = index + (pair ? 2 : 1);
                }
            }
            await context.ReduceAsync();
        }

        return matches.Count == 0 ? Term.A(ReAtomNames.Nomatch) : Term.Tuple(Term.A(ReAtomNames.Match), Cons.From(matches));
    }
}

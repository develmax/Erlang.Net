// SPDX-License-Identifier: Apache-2.0
using System.Text;
using System.Text.RegularExpressions;
using static Erlang.ManagedRegexNames;

namespace Erlang;

internal static partial class ManagedFilenameRegex
{
    // Translate only the shared subset. In particular PCRE without UCP has ASCII
    // shorthand classes, and one dot in UTF mode consumes an entire scalar.
    private static (ManagedFilenamePattern? Pattern, Term? Error) Parse(string expression, bool unicode, string newline = ReOptionNames.Lf)
    {
        var source = new StringBuilder();
        var offsets = new List<int> { 0 };

        void Append(string value, int position)
        {
            source.Append(value);
            for (int j = 0; j < value.Length; j++)
                offsets.Add(position);
        }

        int ByteIndex(int position) => unicode ? Encoding.UTF8.GetByteCount(expression.AsSpan(0, position)) : position;

        bool inClass = false, inverted = false, first = false;
        for (int i = 0; i < expression.Length; i++)
        {
            char current = expression[i];
            char next = i + 1 < expression.Length ? expression[i + 1] : '\0';
            if (current == '\\')
            {
                if (++i == expression.Length)
                    return (null, Failure(TerminalEscape, ByteIndex(i)));
                first = false;
                if (char.IsSurrogate(next))
                    throw new NotSupportedException(Syntax);
                var translated = next switch
                {
                    'd' when !inClass => DigitClass,
                    's' when !inClass => SpaceClass,
                    'w' when !inClass => WordClass,
                    'n' or 'r' or 't' or 'f' => expression.Substring(i - 1, 2),
                    _ when !char.IsLetterOrDigit(next) => !inClass
                        ? Regex.Escape(next.ToString()) : expression.Substring(i - 1, 2),
                    _ => throw new NotSupportedException(Syntax)
                };
                Append(translated, i + 1);
                continue;
            }

            if (inClass)
            {
                if (current == ']' && !first)
                {
                    Append(inverted ? ClosedNegation : current.ToString(), i + 1);
                    inClass = false;
                    continue;
                }
                if (current == '[' || char.IsSurrogate(current))
                    throw new NotSupportedException(Syntax);
                if (inverted && first && current is ']' or '-')
                {
                    Append("\\" + current, i + 1);
                    first = false;
                    continue;
                }
                first = false;
            }
            else if (current == '[')
            {
                inClass = first = true;
                inverted = unicode && next == '^';
                if (next == '^')
                {
                    Append(inverted ? NegatedStart : expression.Substring(i, 2), i + 2);
                    i++;
                    continue;
                }
            }
            else if (current == '(' && next is '?' or '*')
            {
                if (!expression.AsSpan(i).StartsWith(OpenGroup, StringComparison.Ordinal))
                    throw new NotSupportedException(Syntax);
                Append(OpenGroup, i + OpenGroup.Length);
                i += OpenGroup.Length - 1;
                continue;
            }
            else if (current is '*' or '?' or '+' or '}' && next == '+')
                throw new NotSupportedException(Syntax);
            else if (current == '{')
            {
                // PCRE2 permits bounds such as {,4} and { 1, 2 } that a .NET
                // parser can silently treat as literal text.
                int end = expression.IndexOf('}', i + 1);
                if (end < 0 || !char.IsAsciiDigit(next))
                    throw new NotSupportedException(Syntax);
                var bounds = expression.AsSpan(i + 1, end - i - 1);
                if (bounds.ContainsAnyExcept(BoundCharacters) || bounds.Count(',') > 1)
                    throw new NotSupportedException(Syntax);
            }
            else if (newline != ReOptionNames.Lf && current == '$')
                throw new NotSupportedException(Syntax);
            else if (current == '.' && newline != ReOptionNames.Lf)
            {
                if (newline != ReOptionNames.Any) throw new NotSupportedException(Syntax);
                Append(unicode ? AnyUnicodeDot : AnyByteDot, i + 1);
                continue;
            }
            else if (unicode && current == '.')
            {
                Append(ScalarDot, i + 1);
                continue;
            }
            else if (char.IsHighSurrogate(current))
            {
                Append(OpenGroup + expression.Substring(i, 2) + ')', i + 2);
                i++;
                continue;
            }

            Append(current.ToString(), i + 1);
        }
        if (inClass)
            return (null, Failure(UnfinishedClass, ByteIndex(expression.Length)));

        try
        {
            var options = RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;
            var regex = new Regex(source.ToString(), options, TimeSpan.FromMilliseconds(DeadlineMilliseconds));

            return (new ManagedFilenamePattern(regex, unicode), null);
        }
        catch (RegexParseException error)
        {
            var message = error.Error switch
            {
                RegexParseError.InsufficientClosingParentheses => MissingClosing,
                RegexParseError.InsufficientOpeningParentheses => UnmatchedClosing,
                RegexParseError.UnterminatedBracket => UnfinishedClass,
                RegexParseError.ReversedCharacterRange => ReversedClass,
                RegexParseError.ReversedQuantifierRange => ReversedBound,
                RegexParseError.QuantifierAfterNothing or RegexParseError.NestedQuantifiersNotParenthesized => Repetition,
                _ => throw new NotSupportedException(Syntax)
            };
            // PCRE reports a reversed bound at the closing brace, before it is consumed.
            int position = offsets[error.Offset] - (error.Error == RegexParseError.ReversedQuantifierRange ? 1 : 0);

            return (null, Failure(message, ByteIndex(position)));
        }
        catch (NotSupportedException error)
        {
            throw new NotSupportedException(Syntax, error);
        }
    }
}

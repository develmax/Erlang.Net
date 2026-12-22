namespace Erlang;

// OTP's lazy grapheme state machine. The undecoded source tail is retained at breaks.
internal static class UnicodeUtilGraphemes
{
    private enum State
    {
        Extend,
        Pictograph,
        PictographZwj,
        Indic,
        HangulL,
        HangulV,
        HangulT
    }
    private static UnicodeUtilData Data => UnicodeUtilData.Instance;

    internal static async ValueTask<Term> Gc(ProcessContext context, Term input)
    {
        while (true)
        {
            if (input is Nil) return input;
            if (input is Cons cell)
            {
                if (cell.Tail is Nil && UnicodeUtilTraversal.Codepoint(cell.Head, out _)) return input;
                if (cell.Head.Equals(Term.I('\r')))
                {
                    Term next = await UnicodeUtilTraversal.ReadAt(
                        context,
                        cell.Tail,
                        UnicodeUtilNames.FunctionGc,
                        1,
                        UnicodeUtilSourceLines.GcCrRead
                    );

                    return next is Cons lf && lf.Head.Equals(Term.I('\n'))
                        ? new Cons(Term.List(Term.I('\r'), Term.I('\n')), lf.Tail) : input;
                }
                if (UnicodeUtilTraversal.Codepoint(cell.Head, out int cp))
                {
                    if (cp <= UnicodeUtilNames.Latin1Maximum)
                    {
                        if (cell.Tail is Cons following && Latin1(following.Head)) return input;
                        Term next = await UnicodeUtilTraversal.Cp(context, cell.Tail, noBinary: true);
                        if (next is Cons plain && Latin1(plain.Head)) return new Cons(cell.Head, next);

                        return await Run(context, next is Atom ? cell.Tail : next, cp);
                    }

                    return await Run(context, cell.Tail, cp);
                }
            }
            if (input is BitString { IsBinary: true } binary)
            {
                if (binary.BitLength == 0) return Nil.Value;
                if (UnicodeUtilTraversal.Decode(binary, out Term first, out Term remaining))
                {
                    int cp = (int)((Integer)first).Value;
                    if (cp <= UnicodeUtilNames.Latin1Maximum && cp != '\r'
                        && UnicodeUtilTraversal.Decode((BitString)remaining, out Term following, out _) && Latin1(following))
                        return new Cons(first, remaining);

                    return await Run(context, remaining, cp);
                }
            }
            Term decoded = await UnicodeUtilTraversal.ReadAt(
                context,
                input,
                UnicodeUtilNames.FunctionGc,
                1,
                UnicodeUtilSourceLines.GcRead
            );
            if (decoded is TupleTerm) return decoded;
            input = decoded;
        }
    }

    private static async ValueTask<Term> Run(ProcessContext context, Term rest, int first)
    {
        var sources = new Stack<IDisposable>();
        try
        {
            var prepends = new List<Term>();
            int work = 0;
            while (Data.Contains(UnicodeUtilNames.PrependProperty, first))
            {
                prepends.Add(Term.I(first));
                Term next = await UnicodeUtilTraversal.ReadAt(
                    context,
                    rest,
                    UnicodeUtilNames.FunctionGcPrepend,
                    2,
                    UnicodeUtilSourceLines.PrependRead
                );
                if (next is Nil) return Pack(prepends, Nil.Value);
                if (next is TupleTerm error) return Pack(prepends, error.Items[1]);
                var cell = (Cons)next;
                if (Control(cell.Head)) return Pack(prepends, rest);
                sources.Push(UnicodeUtilSource.Scope(
                    context,
                    UnicodeUtilNames.FunctionGcPrepend,
                    2,
                    UnicodeUtilSourceLines.PrependRecurse
                ));
                first = Scalar(cell.Head);
                rest = cell.Tail;
                if (++work % UnicodeUtilNames.WorkSlice == 0) await context.BumpReductionsAsync(UnicodeUtilNames.WorkSlice);
            }
            var cluster = new List<Term>(prepends) { Term.I(first) };
            if (first == '\r')
            {
                Term next = await UnicodeUtilTraversal.ReadAt(
                    context,
                    rest,
                    UnicodeUtilNames.FunctionGc1,
                    2,
                    UnicodeUtilSourceLines.FirstCrRead
                );
                if (next is Cons lf && lf.Head.Equals(Term.I('\n')))
                {
                    cluster.Add(lf.Head);

                    return Pack(cluster, lf.Tail);
                }

                return Pack(cluster, rest);
            }
            if (Data.Contains(UnicodeUtilNames.ControlProperty, first)) return Pack(cluster, rest);
            State state = Data.Contains(UnicodeUtilNames.HangulLProperty, first) ? State.HangulL
                : Data.Contains(UnicodeUtilNames.HangulVProperty, first) ? State.HangulV
                : Data.Contains(UnicodeUtilNames.HangulTProperty, first) ? State.HangulT
                : IsHangul(first) ? (first - UnicodeUtilNames.HangulFirst) % UnicodeUtilNames.HangulTrailCount == 0 ? State.HangulV : State.HangulT
                : Data.Contains(UnicodeUtilNames.PictographProperty, first) ? State.Pictograph
                : Data.Contains(UnicodeUtilNames.IndicConsonantProperty, first) ? State.Indic : State.Extend;
            string cpFunction = state == State.HangulL ? UnicodeUtilNames.FunctionGcHL : state == State.HangulV ? UnicodeUtilNames.FunctionGcHV : state == State.HangulT ? UnicodeUtilNames.FunctionGcHT
                : state == State.Pictograph ? UnicodeUtilNames.FunctionGcExtPict : UnicodeUtilNames.FunctionGc1;
            int cpArity = 2;
            int cpLine = state == State.HangulL ? UnicodeUtilSourceLines.HangulLRead : state == State.HangulV ? UnicodeUtilSourceLines.HangulVRead : state == State.HangulT ? UnicodeUtilSourceLines.HangulTRead
                : state == State.Pictograph ? UnicodeUtilSourceLines.PictographRead : state == State.Indic ? UnicodeUtilSourceLines.IndicInitialRead : first <= UnicodeUtilNames.Latin1Maximum ? UnicodeUtilSourceLines.Latin1Read
                : first >= UnicodeUtilNames.HangulDispatchFirst && first <= UnicodeUtilNames.HangulDispatchLast ? UnicodeUtilSourceLines.HangulSyllableRead : UnicodeUtilSourceLines.ExtendInitialRead;
            if (cpLine == UnicodeUtilSourceLines.HangulSyllableRead)
            {
                cpFunction = UnicodeUtilNames.FunctionGcHLvLvt;
                cpArity = 3;
            }
            bool fetchedLinker = false;
            Term? pending = null;
            if (first >= UnicodeUtilNames.RegionalFirst && first <= UnicodeUtilNames.RegionalLast)
            {
                pending = await UnicodeUtilTraversal.ReadAt(
                    context,
                    rest,
                    UnicodeUtilNames.FunctionGcRegional,
                    2,
                    UnicodeUtilSourceLines.RegionalRead
                );
                if (pending is Cons regional && UnicodeUtilTraversal.Codepoint(regional.Head, out int cp)
                    && cp >= UnicodeUtilNames.RegionalFirst && cp <= UnicodeUtilNames.RegionalLast)
                {
                    cluster.Add(regional.Head);
                    rest = regional.Tail;
                    pending = null;
                    cpFunction = UnicodeUtilNames.FunctionGcRegional;
                    cpArity = 2;
                    cpLine = UnicodeUtilSourceLines.RegionalExtendRead;
                }
            }
            while (true)
            {
                if (++work % UnicodeUtilNames.WorkSlice == 0) await context.BumpReductionsAsync(UnicodeUtilNames.WorkSlice);
                Term next = pending ?? await UnicodeUtilTraversal.ReadAt(
                    context,
                    rest,
                    cpFunction,
                    cpArity,
                    cpLine
                );
                pending = null;
                if (next is Nil) return Pack(cluster, rest);
                if (next is TupleTerm error)
                {
                    if (state is State.Indic or State.Pictograph or State.PictographZwj) return Pack(cluster, error.Items[1]);

                    return cluster.Count - prepends.Count == 1 ? Pack(cluster, error.Items[1]) : Pack(cluster, Term.List(error.Items[1]));
                }
                var cell = (Cons)next;
                bool valid = UnicodeUtilTraversal.Codepoint(cell.Head, out int cp);
                State before = state;
                bool consume = false;
                switch (state)
                {
                    case State.HangulL:
                        if (valid && Data.Contains(UnicodeUtilNames.HangulLProperty, cp)) consume = true;
                        else if (valid && Data.Contains(UnicodeUtilNames.HangulVProperty, cp))
                        {
                            state = State.HangulV;
                            consume = true;
                        }
                        else if (valid && IsHangul(cp))
                        {
                            state = (cp - UnicodeUtilNames.HangulFirst) % UnicodeUtilNames.HangulTrailCount == 0 ? State.HangulV : State.HangulT;
                            consume = true;
                        }
                        else
                        {
                            state = State.Extend;
                            pending = next;
                        }
                        break;
                    case State.HangulV:
                        if (valid && Data.Contains(UnicodeUtilNames.HangulVProperty, cp)) consume = true;
                        else if (valid && Data.Contains(UnicodeUtilNames.HangulTProperty, cp))
                        {
                            state = State.HangulT;
                            consume = true;
                        }
                        else
                        {
                            state = State.Extend;
                            pending = next;
                        }
                        break;
                    case State.HangulT:
                        if (valid && Data.Contains(UnicodeUtilNames.HangulTProperty, cp)) consume = true;
                        else
                        {
                            state = State.Extend;
                            pending = next;
                        }
                        break;
                    case State.Pictograph:
                        if (valid && cp == UnicodeUtilNames.Zwj)
                        {
                            state = State.PictographZwj;
                            consume = true;
                        }
                        else if (valid && Data.Contains(UnicodeUtilNames.ExtendProperty, cp))
                        {
                            consume = true;
                            if (IsSpacingMark(cp)) state = State.Extend;
                        }
                        break;
                    case State.PictographZwj:
                        consume = valid && Data.Contains(UnicodeUtilNames.PictographProperty, cp);
                        if (consume) state = State.Pictograph;
                        else if (valid && (cp == UnicodeUtilNames.Zwj || Data.Contains(UnicodeUtilNames.ExtendProperty, cp)))
                        {
                            state = State.Extend;
                            consume = true;
                        }
                        break;
                    case State.Indic:
                        if (valid && Data.Contains(UnicodeUtilNames.IndicLinkerProperty, cp))
                        {
                            fetchedLinker = true;
                            consume = true;
                        }
                        else if (valid && (cp == UnicodeUtilNames.Zwj || Data.Contains(UnicodeUtilNames.ExtendProperty, cp)))
                        {
                            consume = true;
                            if (cp != UnicodeUtilNames.Zwj && (cp == 0x200C || IsSpacingMark(cp))) state = State.Extend;
                        }
                        else if (fetchedLinker && valid && Data.Contains(UnicodeUtilNames.IndicConsonantProperty, cp))
                        {
                            fetchedLinker = false;
                            consume = true;
                        }
                        break;
                    default:
                        consume = valid && (cp == UnicodeUtilNames.Zwj || Data.Contains(UnicodeUtilNames.ExtendProperty, cp));
                        break;
                }
                if (pending is not null) continue;
                if (!consume) return Pack(cluster, rest);
                int previousCount = cluster.Count - prepends.Count;
                cluster.Add(cell.Head);
                rest = cell.Tail;
                if (state == State.Extend && before is State.Pictograph or State.PictographZwj or State.Indic)
                {
                    cpArity = before == State.Indic ? 4 : 3;
                    cpFunction = before == State.Indic ? UnicodeUtilNames.FunctionGcIndic : before == State.Pictograph ? UnicodeUtilNames.FunctionGcExtPict : UnicodeUtilNames.FunctionGcExtPictZwj;
                    cpLine = before == State.Indic ? 2524 : before == State.Pictograph ? 1158 : 1174;
                }
                else if (state is State.HangulL or State.HangulV or State.HangulT)
                {
                    cpFunction = state == State.HangulL ? UnicodeUtilNames.FunctionGcHL : state == State.HangulV ? UnicodeUtilNames.FunctionGcHV : UnicodeUtilNames.FunctionGcHT;
                    cpArity = 2;
                    cpLine = state == State.HangulL ? UnicodeUtilSourceLines.HangulLRead : state == State.HangulV ? UnicodeUtilSourceLines.HangulVRead : UnicodeUtilSourceLines.HangulTRead;
                }
                else if (state == State.Indic)
                {
                    cpFunction = UnicodeUtilNames.FunctionGcIndic;
                    cpArity = 4;
                    cpLine = Data.Contains(UnicodeUtilNames.IndicLinkerProperty, cp) ? UnicodeUtilSourceLines.IndicLinkerRead : cp == UnicodeUtilNames.Zwj ? 2517 : Data.Contains(UnicodeUtilNames.ExtendProperty, cp) ? UnicodeUtilSourceLines.IndicExtendRead : UnicodeUtilSourceLines.IndicConsonantRead;
                }
                else if (state == State.PictographZwj)
                {
                    cpFunction = UnicodeUtilNames.FunctionGcExtPict;
                    cpArity = 3;
                    cpLine = UnicodeUtilSourceLines.PictographZwjRead;
                }
                else if (state == State.Pictograph)
                {
                    cpFunction = UnicodeUtilNames.FunctionGcExtPict;
                    cpArity = 2;
                    cpLine = UnicodeUtilSourceLines.PictographRead;
                }
                else
                {
                    cpFunction = previousCount == 1 ? UnicodeUtilNames.FunctionGcExtend : UnicodeUtilNames.FunctionGcExtend2;
                    cpArity = 3;
                    cpLine = previousCount == 1 ? UnicodeUtilSourceLines.ExtendRead : UnicodeUtilSourceLines.ExtendMoreRead;
                }
            }
        }
        finally
        {
            while (sources.TryPop(out var source)) source.Dispose();
        }
    }

    // OTP unicode_util.erl, GB9a exceptions to the Mc category.
    private static bool IsSpacingMark(int cp) => cp switch
    {
        3635 => true,
        3763 => true,
        2494 => false,
        2519 => false,
        2878 => false,
        2903 => false,
        3006 => false,
        3031 => false,
        3264 => false,
        3266 => false,
        3271 => false,
        3272 => false,
        3274 => false,
        3275 => false,
        3285 => false,
        3286 => false,
        3390 => false,
        3415 => false,
        3535 => false,
        3551 => false,
        5909 => false,
        5940 => false,
        6965 => false,
        6971 => false,
        6973 => false,
        6979 => false,
        6980 => false,
        7082 => false,
        7154 => false,
        7155 => false,
        12334 => false,
        12335 => false,
        43347 => false,
        43456 => false,
        70080 => false,
        70197 => false,
        70462 => false,
        70477 => false,
        70487 => false,
        70584 => false,
        70594 => false,
        70597 => false,
        70607 => false,
        70832 => false,
        70845 => false,
        71087 => false,
        71350 => false,
        71984 => false,
        71997 => false,
        73537 => false,
        94192 => false,
        94193 => false,
        119141 => false,
        119142 => false,
        >= 70599 and <= 70601 => false,
        >= 119149 and <= 119154 => false,
        _ => Data.Category(cp).Equals(Term.Tuple(Term.A("mark"), Term.A("spacing_combining")))
    };

    private static bool Latin1(Term value) => UnicodeUtilTraversal.Codepoint(value, out int cp) && cp <= UnicodeUtilNames.Latin1Maximum;

    private static int Scalar(Term value) => (int)((Integer)value).Value;

    private static bool Control(Term value) => UnicodeUtilTraversal.Codepoint(value, out int cp) && Data.Contains(UnicodeUtilNames.ControlProperty, cp);

    private static bool IsHangul(int cp) => cp >= UnicodeUtilNames.HangulFirst && cp <= UnicodeUtilNames.HangulLast;

    private static Term Pack(List<Term> cluster, Term tail) => new Cons(cluster.Count == 1 ? cluster[0] : Cons.From(cluster), tail);
}

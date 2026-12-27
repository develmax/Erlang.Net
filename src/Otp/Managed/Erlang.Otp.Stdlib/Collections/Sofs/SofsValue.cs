// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2001-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/sofs.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.SofsNames;

namespace Erlang;

// The ordered record stores its complete type. The unordered record stores
// only the element type, with the outer singleton list restored by type/1.
internal readonly record struct SofsValue(Term Data, Term Kind, bool Ordered = false)
{
    internal Term Type => Ordered ? Kind : Term.List(Kind);
    internal bool Untyped => !Ordered && Kind is Atom { Name: AnyType };
    internal bool IsEmpty => !Ordered && Data is Nil;
    internal IEnumerable<Term> Items => Cons.Items(Data);
    internal static SofsValue Empty => new(Nil.Value, Term.A(AnyType));

    internal TupleTerm Export() => Term.Tuple(Term.A(Ordered ? OrderedTag : SetTag), Data, Kind);

    internal static bool TryRead(Term value, out SofsValue set)
    {
        if (value is TupleTerm { Items.Count: RecordArity } tuple && tuple.Items[0] is Atom { Name: SetTag or OrderedTag } tag)
        {
            set = new SofsValue(tuple.Items[1], tuple.Items[2], tag.Name == OrderedTag);

            return true;
        }

        set = default;

        return false;
    }

    internal static SofsValue Wrap(Term data, Term type)
        => type is Cons { Tail: Nil } list ? new SofsValue(data, list.Head) : new SofsValue(data, type, true);

    internal static SofsValue Unique(IEnumerable<Term> data, Term kind)
        => new(SofsTypes.Unique(data), kind);
}

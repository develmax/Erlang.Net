namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    // OTP beam_types.hrl, TUPLE_ELEMENT_LIMIT.
    private const int MaximumTrackedTupleElements = 12;

    private static bool HasNonnumericLiteralType(Term literal)
    {
        if (literal is Atom or Nil or BitString)
        {
            return true;
        }

        if (literal is not (TupleTerm or Cons or MapTerm))
        {
            return false;
        }

        var pending = new Stack<Term>();
        pending.Push(literal);
        while (pending.TryPop(out Term? term))
        {
            switch (term)
            {
                case Atom or Nil or BitString or MapTerm { Entries.Count: 0 }:
                    break;
                case TupleTerm tuple when tuple.Items.Count <= MaximumTrackedTupleElements:
                    foreach (Term element in tuple.Items)
                    {
                        pending.Push(element);
                    }
                    break;
                case Cons list:
                    // Mixed compound list heads may lose complete field facts when
                    // OTP joins their types. A single head keeps its literal type.
                    Term tail = list.Tail;
                    if (tail is not Cons)
                    {
                        pending.Push(list.Head);
                        pending.Push(tail);
                        break;
                    }

                    for (Term cursor = list; cursor is Cons cell; cursor = cell.Tail)
                    {
                        if (cell.Head is not (Atom or Nil or BitString))
                        {
                            return false;
                        }

                        if (cell.Tail is not Cons)
                        {
                            pending.Push(cell.Tail);
                        }
                    }
                    break;
                default:
                    return false;
            }
        }

        return true;
    }
}

namespace Erlang;

// Snapshot both children of a cons or a tuple pair before iteration.
// The other shapes retain their materialized children and original order.
internal readonly struct NativeTermChildren
{
    private readonly Term? head;
    private readonly Term? tail;
    private readonly Term[]? other;
    private readonly int count;

    internal NativeTermChildren(Term head, Term tail)
    {
        this.head = head;
        this.tail = tail;
        other = null;
        count = 2;
    }

    internal NativeTermChildren(Term[] other)
    {
        head = null;
        tail = null;
        this.other = other;
        count = other.Length;
    }

    public Enumerator GetEnumerator() => new(
        head,
        tail,
        other,
        count
    );

    public struct Enumerator
    {
        private readonly Term? head;
        private readonly Term? tail;
        private readonly Term[]? other;
        private readonly int count;
        private int index;

        internal Enumerator(
            Term? head,
            Term? tail,
            Term[]? other,
            int count
        )
        {
            this.head = head;
            this.tail = tail;
            this.other = other;
            this.count = count;
            index = -1;
        }

        public bool MoveNext() => ++index < count;

        public Term Current => other is not null ? other[index] : index == 0 ? head! : tail!;
    }
}

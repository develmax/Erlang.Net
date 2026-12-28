namespace Erlang;

internal sealed partial class ProcessTermFrame
{
    // Logical root-slot identifiers, not physical heap/stack capacity.
    internal int IssuedRootSlotIds507
    {
        get
        {
            lock (owner.Gate) return nextSlot;
        }
    }

    internal Term SetLocalGraph507(int slot, Term value)
    {
        lock (owner.Gate) ValidateSlot(slot);
        if (TryPublishImmediate157(
            slot,
            value,
            detachedCopy: false,
            requireOutsideHeap: false
        )) return value;
        value = owner.CanonicalizeEmptyTuple803(value);
        using ModuleLiteralRoots? literalRoots = ModuleLiteralRoots.Capture801(owner, value);
        lock (owner.Gate)
        {
            using var literalAdmission = owner.EnterLiteralAdmission801(literalRoots);
            ValidateSlot(slot);
            owner.ValidateGuestGraph507(value);
            PublishRoot512(slot, value);

            return value;
        }
    }

    internal Term RetainLocalGraph507(Term value) => SetLocalGraph507(Reserve(), value);

    internal Term CreateBeamLocation(int slot, BeamLineRecipe recipe)
    {
        lock (owner.Gate)
        {
            ValidateSlot(slot);
            var location = owner.MaterializeLocation(recipe);
            PublishRoot512(slot, location);

            return location;
        }
    }

    internal Term CreateTupleInto507(int slot, IReadOnlyList<Term> children)
        => CreatePairOrTuple(slot, children, false);

    internal Term CreateDictionaryPair(int slot, Term key, Term value)
        => CreatePairOrTuple(slot, new Term[] { key, value }, true);

    internal Term CreateSnapshotTuple(int slot, Term[] children, ProcessTermSlab? fragment)
        => CreatePairOrTuple(
            slot,
            children,
            false,
            fragment
        );

    private Term CreatePairOrTuple(
        int slot,
        IReadOnlyList<Term> children,
        bool dictionaryPair,
        ProcessTermSlab? fragment = null
    )
    {
        if (children is not Term[] input)
            throw new ArgumentException(OwnedBoundaryNames.ArraySnapshotRequired, nameof(children));
        Term[] copied = (Term[])input.Clone();
        lock (owner.Gate) ValidateSlot(slot);
        using ModuleLiteralRoots? literalRoots = ModuleLiteralRoots.Capture801(owner, new TupleTerm(copied));
        lock (owner.Gate)
        {
            using var literalAdmission = owner.EnterLiteralAdmission801(literalRoots);
            ValidateSlot(slot);
            // make_tuple can repeat a large boxed child millions of times.
            // Under the heap lock a run of the same reference needs one walk.
            // Equal terms with distinct storage still need independent checks.
            for (int i = 0; i < copied.Length; i++)
            {
                if (i == 0 || !ReferenceEquals(copied[i], copied[i - 1]))
                    owner.ValidateGuestGraph507(copied[i]);
            }

            Term value = dictionaryPair ? owner.CreatePrivateDictionaryPair(copied) : owner.CreateTupleOn(copied, fragment);
            PublishRoot512(slot, value);

            return value;
        }
    }

    internal Term CreateConsInto507(int slot, Term head, Term tail)
        => CreateSnapshotCons(
            slot,
            head,
            tail,
            null
        );

    internal Term CreateSnapshotCons(
        int slot,
        Term head,
        Term tail,
        ProcessTermSlab? fragment
    )
    {
        lock (owner.Gate) ValidateSlot(slot);
        using ModuleLiteralRoots? literalRoots = ModuleLiteralRoots.Capture801(owner, new TupleTerm([head, tail]));
        lock (owner.Gate)
        {
            using var literalAdmission = owner.EnterLiteralAdmission801(literalRoots);
            ValidateSlot(slot);
            owner.ValidateGuestGraph507(head);
            owner.ValidateGuestGraph507(tail);
            Term value = owner.CreateConsOn(head, tail, fragment);
            PublishRoot512(slot, value);

            return value;
        }
    }

    internal Term AdoptGuestInto507(int slot, Term value)
        => AdoptInto(slot, value, false);

    internal Term AdoptSourceLocation(int slot, Term value)
        => AdoptInto(slot, value, true);

    internal Term AdoptFormatter(int slot, MapTerm value, ProcessTermSlab? fragment)
        => AdoptInto(
            slot,
            value,
            false,
            fragment
        );

    private Term AdoptInto(
        int slot,
        Term value,
        bool sourceLocation,
        ProcessTermSlab? formatterFragment = null
    )
    {
        lock (owner.Gate) ValidateSlot(slot);
        value = owner.CanonicalizeEmptyTuple803(value);
        using ModuleLiteralRoots? literalRoots = ModuleLiteralRoots.Capture801(owner, value);
        ProcessTermFrame construction;
        ProcessTermConstruction custody;
        lock (owner.Gate)
        {
            using var literalAdmission = owner.EnterLiteralAdmission801(literalRoots);
            ValidateSlot(slot);
            owner.ValidateGuestGraph507(value);
            if (owner.IsAuthenticatedLiteral801(value) || value is Pid or PortTerm && !owner.CanOwnExternalIdentifier(value)
                || owner.IsOwnedLocal(value) || owner.IsLoaderMapKeys565(value) || owner.IsLiteralFloat556(value)
                || owner.IsLiteralInteger559(value) || ProcessTermHeap.IsImmediateInteger559(value)
                || value is BitString candidate && !owner.IsNativeResourceBinary577(candidate) && !owner.CanOwnHeapBitString(candidate) && !owner.CanOwnOrdinaryBinary(candidate)
                || value is ReferenceTerm && !owner.IsLocalPidReference775(value) && !owner.IsOrdinaryLocalReference562(value) && !owner.IsNativeMagicReference576(value) && !owner.CanOwnExternalIdentifier(value)
                || value is not (TupleTerm or Cons or MapTerm or FloatTerm or Integer or ReferenceTerm or BitString or FunctionTerm or Pid or PortTerm or NativeRecordTerm or HamtBitmapTerm)
                || value is TupleTerm { Items.Count: 0 } || value is MapTerm { Entries.Count: 0 })
            {
                PublishRoot512(slot, value);

                return value;
            }
            construction = owner.Enter();
            try
            {
                custody = construction.BeginGuestAdoptionConstruction145(value);
            }
            catch
            {
                construction.Dispose();
                throw;
            }
        }
        using (construction)
        using (PreparedMapGraph maps = owner.PrepareMapGraph517(value, true))
        using (PreparedMapGraphUse admitted = maps.AdmitBuilds517())
        {
            Term adopted;
            lock (owner.Gate)
            {
                using var literalAdmission = owner.EnterLiteralAdmission801(literalRoots);
                ValidateSlot(slot);
                adopted = formatterFragment is not null
                    ? owner.AdoptFormatter(
                        value,
                        custody,
                        maps,
                        admitted,
                        formatterFragment
                    )
                    : sourceLocation
                    ? owner.AdoptSourceLocation(
                        value,
                        custody,
                        maps,
                        admitted
                    )
                    : owner.AdoptGuest507(
                        value,
                        custody,
                        maps,
                        admitted
                    );
                if (adopted is not FunctionTerm || owner.IsOwnedLocal(adopted))
                {
                    PublishRoot512(slot, adopted);

                    return adopted;
                }
            }
            // Portable function environments need actual copied target children
            // before private recipe/opaque rebinding, outside H.
            using PreparedHeapImport imported = owner.PrepareHeapImport(this, adopted);
            SetLocalGraph507(slot, imported.Value);

            return imported.Value;
        }
    }

    internal void ClearAllRoots507()
    {
        lock (owner.Gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            values.Clear();
            ClearLiteralRoots801();
            binaryRoots512?.ClearAll512();
        }
    }

    // Only the permanent dictionary frame uses this reset. It exports no slot
    // handles; pending reads use independent registered borrow frames.
    internal void ResetDictionaryRoots507()
    {
        lock (owner.Gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            values.Clear();
            ClearLiteralRoots801();
            binaryRoots512?.ClearAll512();
            nextSlot = 0;
        }
    }
}

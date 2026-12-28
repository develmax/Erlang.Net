namespace Erlang;

// The heap is the actual literal storage used by language getters. It is not a
// process heap, is never swept, and is retired only after all explicit holders
// and in-progress immutable reads release their real ownership interests.
internal sealed partial class ModuleLiteralDomain
{
    private readonly object gate = new();
    private readonly ProcessRuntime runtime;
    private readonly ModuleRegistry registry;
    private readonly ProcessTermHeap heap;
    private readonly ProcessTermFrame roots;
    private readonly HashSet<ModuleLiteralLease> holders = new(ReferenceEqualityComparer.Instance);
    private readonly TaskCompletionSource retired = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource readersDrained = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private HashSet<ProcessTermSequence>? sealedBlocks;
    private ModuleCodeImage? image;
    private IReadOnlyList<Term> literals = Array.Empty<Term>();
    private bool codeOwnerOpen = true;
    private bool preparing = true;
    private bool retiring;
    private int readers;
    private volatile bool sealed800;

    private ModuleLiteralDomain(ModuleRegistry registry, ProcessRuntime runtime)
    {
        this.registry = registry;
        this.runtime = runtime;
        heap = ProcessTermHeap.CreateModuleLiteral800(runtime, this);
        roots = heap.Enter();
    }

    internal bool IsSealed800 => sealed800;
    internal ProcessRuntime Runtime800 => runtime;
    internal IReadOnlyList<Term> Literals800 => literals;
    internal Task Retirement800 => retired.Task;

    internal static ModuleLiteralDomain Prepare800(ModuleRegistry registry, ProcessRuntime runtime, IReadOnlyList<Term> source)
        => PrepareBeam800(
            registry,
            runtime,
            source,
            null
        );

    internal static ModuleLiteralDomain PrepareBeam800(
        ModuleRegistry registry,
        ProcessRuntime runtime,
        IReadOnlyList<Term> source,
        BeamLinkedCode? code
    )
    {
        var domain = new ModuleLiteralDomain(registry, runtime);
        try
        {
            registry.OwnModuleLiteral800(domain);
            domain.Build800(source, code);

            return domain;
        }
        catch
        {
            _ = domain.CloseCodeOwner800();
            throw;
        }
        finally
        {
            domain.EndPreparation800();
        }
    }

    private void Build800(IReadOnlyList<Term> source, BeamLinkedCode? code)
    {
        Term[] input = source.ToArray();
        RequireSupported800(input);
        // A CLR-only preparation view groups roots for one source transaction;
        // it is never imported and contributes no invented native tuple words.
        Term preparationView = new TupleTerm(input);
        using PreparedMapGraph maps = heap.PrepareMapGraph517(preparationView, false);
        if (maps.Fallbacks.Count != 0)
            throw new NotSupportedException(ModuleLiteralNames.Unsupported);
        using PreparedMapGraphUse admitted = maps.AdmitBuilds517();
        using ProcessTermFrame construction = heap.Enter();
        ProcessTermConstruction custody = construction.BeginConstruction514(preparationView);
        var copies = new Dictionary<Term, Term>(ReferenceEqualityComparer.Instance);
        var actual = new Term[input.Length];
        lock (heap.Gate)
        {
            for (int index = 0; index < input.Length; index++)
            {
                actual[index] = heap.AdoptModuleLiteral800(
                    input[index],
                    custody,
                    maps,
                    admitted,
                    copies
                );
                roots.RetainLocalGraph507(actual[index]);
            }
            if (code is not null) BuildBeamFunctions(code, custody);
            sealedBlocks = heap.CaptureModuleLiteralBlocks800(this);
        }
        // Disposal of the construction frame drops the old CLR preparation
        // graph. Only actual arena terms remain rooted in the persistent frame.
        literals = Array.AsReadOnly(actual);
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(!codeOwnerOpen || retiring, this);
            sealed800 = true;
        }
    }

    private void RequireSupported800(Term[] input)
    {
        var pending = new Stack<Term>(input);
        var seen = new HashSet<Term>(ReferenceEqualityComparer.Instance);
        while (pending.TryPop(out Term? term))
        {
            if (!seen.Add(term)) continue;
            if (ProcessTermHeap.Storage(term) is not null)
                throw new InvalidOperationException(ModuleLiteralNames.Invalid);
            bool supported = term is Atom or Nil or Integer or FloatTerm or Cons
                or TupleTerm or MapTerm
                || heap.CanOwnExternalIdentifier(term)
                || term is BitString bits && (heap.CanOwnHeapBitString(bits) || heap.CanOwnModuleImmutableOrdinary805(bits))
                || term is FunctionTerm { ExternalIdentity: not null } && runtime.IsSharingLiteral425(term);
            if (!supported)
                throw new NotSupportedException(ModuleLiteralNames.Unsupported);
            foreach (Term child in NativeMapOwnedRoots.Children(term)) pending.Push(child);
        }
    }

    internal bool IsPreparedLiteral800(Term value)
    {
        lock (gate)
            return codeOwnerOpen && !retiring && image is null && vmConstantOwner357 is null && sealed800
                && (runtime.IsEmptyTuple803(value)
                    || ProcessTermHeap.Storage(value) is ProcessTermSequence block && ContainsBlock800(block));
    }

    internal void BindImage800(ModuleRegistry owner, ModuleCodeImage codeImage)
    {
        lock (gate)
        {
            if (!ReferenceEquals(owner, registry) || !sealed800 || !codeOwnerOpen || image is not null || vmConstantOwner357 is not null)
                throw new InvalidOperationException(ModuleLiteralNames.Invalid);
            codeImage.BindLiteralDomain819(this);
            image = codeImage;
        }
    }

    // Called only by successful real source-code admission. The image is not
    // discovered from a bare Term; consumers derive from this admitted lease.
    internal ModuleLiteralLease AcquireForImage800(ModuleCodeImage codeImage)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(!codeOwnerOpen || retiring, this);
            if (!sealed800 || !ReferenceEquals(image, codeImage))
                throw new InvalidOperationException(ModuleLiteralNames.Invalid);

            return AddHolder800();
        }
    }

    private ModuleLiteralLease AddHolder800()
    {
        var lease = new ModuleLiteralLease(this);
        holders.Add(lease);

        return lease;
    }

    internal bool TryFork800(ModuleLiteralLease source, Term root, out ModuleLiteralLease? lease)
    {
        lock (gate)
        {
            lease = null;
            if (source.IsDisposed || !holders.Contains(source) || retiring
                || ProcessTermHeap.Storage(root) is not ProcessTermSequence block
                || !ContainsBlock800(block)) return false;
            lease = AddHolder800();

            return true;
        }
    }

    internal bool OwnsBlock800(ProcessTermSequence block, ModuleLiteralLease lease)
    {
        lock (gate)
            return !retiring && !lease.IsDisposed && holders.Contains(lease) && ContainsBlock800(block);
    }

    private bool ContainsBlock800(ProcessTermSequence block)
        => sealed800 && ReferenceEquals(block.Owner, heap) && sealedBlocks!.Contains(block);

    internal ModuleLiteralRead EnterRead800(ProcessTermSequence block)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(retiring, this);
            if (!ContainsBlock800(block)) throw new InvalidOperationException(ModuleLiteralNames.Invalid);
            int next = checked(readers + 1);
            var read = new ModuleLiteralRead(this);
            readers = next;

            return read;
        }
    }

    internal Term ReadCell800(ProcessTermSequence block, int index)
    {
        using ModuleLiteralRead read = EnterRead800(block);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, block.Count);

        return block.Slab.Cells[block.Offset + index]!;
    }

    internal void ReleaseReader800()
    {
        lock (gate)
        {
            if (readers <= 0) throw new InvalidOperationException(ModuleLiteralNames.Invalid);
            if (--readers == 0 && retiring) readersDrained.TrySetResult();
        }
    }

    internal void Release800(ModuleLiteralLease lease)
    {
        lock (gate)
        {
            if (!holders.Remove(lease)) return;
            StartRetirement800();
        }
    }

    internal Task CloseCodeOwner800()
    {
        lock (gate)
        {
            codeOwnerOpen = false;
            StartRetirement800();

            return retired.Task;
        }
    }

    private void EndPreparation800()
    {
        lock (gate)
        {
            preparing = false;
            StartRetirement800();
        }
    }

    private void StartRetirement800()
    {
        if (codeOwnerOpen || preparing || holders.Count != 0 || retiring) return;
        retiring = true;
        if (readers == 0) readersDrained.TrySetResult();
        try
        {
            _ = Task.Run(NifImageInitializationFlow.IsolateActor(NifRetirementFlow.IsolateActor(Retire800Async)));
        }
        catch (Exception failure)
        {
            retired.TrySetException(failure);
        }
    }

    private async Task Retire800Async()
    {
        // Close/purge/last-holder disposal can run under process or module
        // metadata gates. Never release native cells on that caller's stack.
        try
        {
            await readersDrained.Task.ConfigureAwait(false);
            roots.Dispose();
            await heap.RetireAsync().ConfigureAwait(false);
            ReleaseBeamFunctions();
            // Native completion must not require acquiring M: a documented
            // dormant direct shutdown may still retain that metadata gate.
            retired.TrySetResult();
            registry.ModuleLiteralRetired800(this);
        }
        catch (Exception failure)
        {
            retired.TrySetException(failure);
        }
    }
}

namespace Erlang;

// Acquire/dispose this outside every target heap gate. A plan may close while
// an admitted build finishes; its real index reader cannot retire prematurely.
internal sealed class PreparedMapGraphUse : IDisposable
{
    private readonly Dictionary<PreparedOwnedMap, PreparedOwnedMapUse> uses = new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<PreparedHamtBitmap, PreparedHamtBitmapUse> bitmapUses785 = new(ReferenceEqualityComparer.Instance);

    internal static PreparedMapGraphUse Capture(IEnumerable<PreparedOwnedMap> plans,
        IEnumerable<PreparedHamtBitmap>? bitmaps = null)
    {
        var result = new PreparedMapGraphUse();
        try
        {
            foreach (var plan in plans)
            {
                var use = plan.EnterUse517();
                try
                {
                    result.uses.Add(plan, use);
                }
                catch (Exception original)
                {
                    try
                    {
                        use.Dispose();
                    }
                    catch (Exception cleanup)
                    {
                        throw new AggregateException(original, cleanup);
                    }
                    throw;
                }
            }

            foreach (var bitmap in bitmaps ?? [])
            {
                var use = bitmap.Enter();
                try
                {
                    result.bitmapUses785.Add(bitmap, use);
                }
                catch
                {
                    use.Dispose();
                    throw;
                }
            }

            return result;
        }
        catch (Exception original)
        {
            try
            {
                result.Dispose();
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(original, cleanup);
            }
            throw;
        }
    }

    internal PreparedOwnedMapUse For(PreparedOwnedMap plan) => uses.TryGetValue(plan, out var use)
        ? use : throw new InvalidOperationException(OwnedMapPayloadNames.PreparationRequired);

    internal PreparedHamtBitmapUse For(PreparedHamtBitmap plan) => bitmapUses785.TryGetValue(plan, out var use)
        ? use : throw new InvalidOperationException(OwnedMapPayloadNames.PreparationRequired);

    public void Dispose()
    {
        List<Exception>? errors = null;
        foreach (var use in uses.Values)
            try
            {
                use.Dispose();
            }
            catch (Exception error)
            {
                (errors ??= new()).Add(error);
            }
        foreach (var use in bitmapUses785.Values)
            try
            {
                use.Dispose();
            }
            catch (Exception error)
            {
                (errors ??= new()).Add(error);
            }
        bitmapUses785.Clear();
        uses.Clear();
        if (errors is not null)
            throw new AggregateException(errors);
    }
}

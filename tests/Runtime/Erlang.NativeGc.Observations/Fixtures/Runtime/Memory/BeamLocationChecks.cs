using System.Collections;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;

namespace Erlang.Tests;

internal static class BeamLocationChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly Assembly Core = typeof(ProcessRuntime).Assembly;

    internal static async Task Run()
    {
        await Check(Location(BeamLocationNames.FileA, BeamLocationNames.LineA));
        Type recipe = Core.GetType(BeamLocationNames.RecipeType, true)!;
        Term decoded = (Term)CallStatic(
            recipe,
            BeamLocationNames.DecodeMethod,
            BeamLocationNames.UnicodeFile,
            BeamLocationNames.LineA
        )!;
        Term equal = Location(BeamLocationNames.UnicodeFile, BeamLocationNames.LineA);
        Require(decoded.Equals(equal));
        Require(CallStatic(recipe, BeamLocationNames.FindMethod, decoded) is not null);
        Require(CallStatic(recipe, BeamLocationNames.FindMethod, equal) is null);
        await Check(decoded);
        await Check(equal);
        await Check(decoded, instruction: true);
    }

    private static async Task Check(Term a, bool instruction = false)
    {
        await using var runtime = OwnedGuestRuntimeFactory.Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await using var other = new RuntimeNodeFoundationHostActor(runtime);
        Term b = Location(BeamLocationNames.FileB, BeamLocationNames.LineB);
        Term? foreign = null;
        IDisposable? foreignFrame = null;
        try
        {
            await other.InvokeAsync(context =>
 {
     object heap = Get(context, BeamLocationNames.HeapProperty);
     foreignFrame = (IDisposable)Call(heap, BeamLocationNames.EnterMethod)!;
     int slot = (int)Call(foreignFrame, BeamLocationNames.ReserveMethod)!;
     foreign = (Term)Call(
         foreignFrame,
         BeamLocationNames.AdoptMethod,
         slot,
         a
     )!;

     return Task.FromResult<Term>(Nil.Value);
 });
            await actor.InvokeAsync(context =>
 {
     object heap = Get(context, BeamLocationNames.HeapProperty);
     object target = Activator.CreateInstance(
         typeof(BeamFile).Assembly.GetType(BeamLocationNames.LinkedFunctionType, true)!,
         Members,
         null,
         new object[] { BeamLocationNames.Module, BeamLocationNames.Function, BeamLocationNames.TargetArity, BeamLocationNames.InfoLabel, BeamLocationNames.EntryLabel, BeamLocationNames.FirstInstruction, BeamLocationNames.EndInstruction },
         null
     )!;
     var scope = (IDisposable)Activator.CreateInstance(
         typeof(BeamRegisterState).Assembly.GetType(BeamLocationNames.FunctionScopeType, true)!,
         Members,
         null,
         new object[] { context, target, Array.Empty<Term>() },
         null
     )!;
     Term? actualA = null;
     Term? detachedTrace = null;
     try
     {
         if (instruction)
             CheckInstruction(
                 context,
                 scope,
                 heap,
                 a
             );
         Call(scope, BeamLocationNames.SetLocationMethod, a);
         object frame = Field(scope, BeamLocationNames.FrameField)!;
         var slots = (IDictionary)Field(scope, BeamLocationNames.SlotsField)!;
         Require(slots.Count == BeamLocationNames.OneEntry);
         actualA = (Term)Call(frame, BeamLocationNames.ReadMethod, slots[a]!)!;
         Require(!ReferenceEquals(actualA, a) && actualA.Equals(a));
         Require(ReferenceEquals(Get(Call(context, BeamLocationNames.ExecutionChainMethod)!, BeamLocationNames.SourceLocationProperty), actualA));
         using (var inner = (IDisposable)Activator.CreateInstance(
             typeof(BeamRegisterState).Assembly.GetType(BeamLocationNames.FunctionScopeType, true)!,
             Members,
             null,
             new object[] { context, target, Array.Empty<Term>() },
             null
         )!)
         {
             Call(inner, BeamLocationNames.SetLocationMethod, a);
             Require(ReferenceEquals(Field(inner, BeamLocationNames.FrameField), frame));
             Require(ReferenceEquals(Field(inner, BeamLocationNames.SlotsField), slots));
             Require(ReferenceEquals(Get(Call(context, BeamLocationNames.ExecutionChainMethod)!, BeamLocationNames.SourceLocationProperty), actualA));
             Call(
                 heap,
                 BeamLocationNames.CollectMethod,
                 true,
                 BeamLocationNames.MajorGeneration
             );
             Require(actualA.Equals(a) && slots.Count == BeamLocationNames.OneEntry);
         }
         Call(
             heap,
             BeamLocationNames.CollectMethod,
             true,
             BeamLocationNames.MajorGeneration
         );
         Require(actualA.Equals(a));
         Require(ReferenceEquals(Get(Call(context, BeamLocationNames.ExecutionChainMethod)!, BeamLocationNames.SourceLocationProperty), actualA));
         Call(scope, BeamLocationNames.SetLocationMethod, b);
         Require(slots.Count == BeamLocationNames.TwoEntries);
         Call(
             heap,
             BeamLocationNames.CollectMethod,
             true,
             BeamLocationNames.MajorGeneration
         );
         Require(actualA.Equals(a));
         Call(scope, BeamLocationNames.SetLocationMethod, a);
         Require(slots.Count == BeamLocationNames.TwoEntries && ReferenceEquals(Call(frame, BeamLocationNames.ReadMethod, slots[a]!), actualA));
         Require(ReferenceEquals(Get(Call(context, BeamLocationNames.ExecutionChainMethod)!, BeamLocationNames.SourceLocationProperty), actualA));
         // The original incoming-reference short circuit must not create another entry.
         Call(scope, BeamLocationNames.SetLocationMethod, a);
         Require(slots.Count == BeamLocationNames.TwoEntries);
         bool rejected = false;
         try
         {
             Call(scope, BeamLocationNames.SetLocationMethod, foreign!);
         }
         catch (InvalidOperationException foreignError) when (foreignError.Message == ModuleLiteral801Names.Foreign)
         {
             rejected = true;
         }
         Require(rejected && slots.Count == BeamLocationNames.TwoEntries);
         Call(scope, BeamLocationNames.SetLocationMethod, a);
         Require(ReferenceEquals(Get(Call(context, BeamLocationNames.ExecutionChainMethod)!, BeamLocationNames.SourceLocationProperty), actualA));
         var error = new ErlangException(Term.A(BeamLocationNames.Reason));
         object chain = Call(context, BeamLocationNames.ExecutionChainMethod)!;
         var captured = (ErlangException)CallStatic(
             Core.GetType(BeamLocationNames.ExceptionCaptureType)!,
             BeamLocationNames.CaptureSourceMethod,
             context,
             error,
             chain,
             null,
             false
         )!;
         Require(ReferenceEquals(captured.Reason, error.Reason));
         detachedTrace = (Term)Call(
             heap,
             BeamLocationNames.ExportMethod,
             frame,
             captured.StackTraceTerm
         )!;
         Term expected = Term.List(Term.Tuple(
             Term.A(BeamLocationNames.Module),
             Term.A(BeamLocationNames.Function),
             Term.I(BeamLocationNames.TraceArity),
             a
         ));
         Require(detachedTrace.Equals(expected));
     }
     finally
     {
         scope.Dispose();
     }
     Call(
         heap,
         BeamLocationNames.CollectMethod,
         true,
         BeamLocationNames.MajorGeneration
     );
     Require(Field(context, BeamLocationNames.ContextCacheField) is null);
     bool stale = false;
     try
     {
         _ = Cons.Items(actualA!).ToArray();
     }
     catch (ObjectDisposedException)
     {
         stale = true;
     }
     Require(stale);
     Require(detachedTrace!.Equals(Term.List(Term.Tuple(
         Term.A(BeamLocationNames.Module),
         Term.A(BeamLocationNames.Function),
         Term.I(BeamLocationNames.TraceArity),
         a
     ))));

     return Task.FromResult<Term>(Nil.Value);
 });
        }
        finally
        {
            foreignFrame?.Dispose();
        }
        await using var plainRuntime = OwnedGuestRuntimeFactory.Create(false);
        await using var plainActor = new RuntimeNodeFoundationHostActor(plainRuntime);
        await plainActor.InvokeAsync(context =>
 {
     object target = Activator.CreateInstance(
         typeof(BeamFile).Assembly.GetType(BeamLocationNames.LinkedFunctionType, true)!,
         Members,
         null,
         new object[] { BeamLocationNames.Module, BeamLocationNames.Function, BeamLocationNames.TargetArity, BeamLocationNames.InfoLabel, BeamLocationNames.EntryLabel, BeamLocationNames.FirstInstruction, BeamLocationNames.EndInstruction },
         null
     )!;
     using var scope = (IDisposable)Activator.CreateInstance(
         typeof(BeamRegisterState).Assembly.GetType(BeamLocationNames.FunctionScopeType, true)!,
         Members,
         null,
         new object[] { context, target, Array.Empty<Term>() },
         null
     )!;
     Call(scope, BeamLocationNames.SetLocationMethod, a);
     Require(Field(scope, BeamLocationNames.FrameField) is null && Field(scope, BeamLocationNames.SlotsField) is null);
     Require(ReferenceEquals(Get(Call(context, BeamLocationNames.ExecutionChainMethod)!, BeamLocationNames.SourceLocationProperty), a));

     return Task.FromResult<Term>(Nil.Value);
 });
    }

    private static void CheckInstruction(
        ProcessContext context,
        object scope,
        object heap,
        Term decoded
    )
    {
        object frame = Field(scope, BeamLocationNames.FrameField)!;
        var slots = (IDictionary)Field(scope, BeamLocationNames.SlotsField)!;
        Call(scope, BeamLocationNames.InstructionMethod, decoded);
        object chain = Call(context, BeamLocationNames.ExecutionChainMethod)!;
        Require(ReferenceEquals(Get(chain, BeamLocationNames.SourceLocationProperty), decoded));
        Require(slots.Count == 0);
        Call(
            heap,
            BeamLocationNames.CollectMethod,
            true,
            BeamLocationNames.MajorGeneration
        );
        Require(slots.Count == 0);
        Require(ReferenceEquals(Get(Call(context, BeamLocationNames.ExecutionChainMethod)!, BeamLocationNames.SourceLocationProperty), decoded));

        Term Capture()
        {
            var saved = (ErlangException)CallStatic(
                Core.GetType(BeamLocationNames.ExceptionCaptureType)!,
                BeamLocationNames.CaptureSourceMethod,
                context,
                new ErlangException(Term.A(BeamLocationNames.Reason)),
                chain,
                null,
                false
            )!;
            var entry = (TupleTerm)Cons.Items(saved.StackTraceTerm).Single();

            return entry.Items[BeamLocationNames.LocationIndex];
        }

        Term first = Capture();
        Require(slots.Count == BeamLocationNames.OneEntry);
        Require(ReferenceEquals(Call(frame, BeamLocationNames.ReadMethod, slots[decoded]!), first));
        Require(!ReferenceEquals(decoded, first) && decoded.Equals(first));
        Call(
            heap,
            BeamLocationNames.CollectMethod,
            true,
            BeamLocationNames.MajorGeneration
        );
        Require(ReferenceEquals(Capture(), first) && first.Equals(decoded));
        Require(ReferenceEquals(Get(chain, BeamLocationNames.SourceLocationProperty), decoded));
        Require(slots.Count == BeamLocationNames.OneEntry);
    }

    private static Term Location(string file, int line) => Term.List(
        Term.Tuple(Term.A(BeamLocationNames.FileAtom), Cons.From(file.EnumerateRunes().Select(character => Term.I(character.Value)))),
        Term.Tuple(Term.A(BeamLocationNames.LineAtom), Term.I(line))
    );

    private static object Get(object value, string name) => value.GetType().GetProperty(name, Members)!.GetValue(value)!;

    private static object? Field(object value, string name) => value.GetType().GetField(name, Members)!.GetValue(value);

    private static object? Call(object value, string name, params object?[] arguments) => Invoke(
        value.GetType(),
        value,
        name,
        arguments
    );

    private static object? CallStatic(Type type, string name, params object?[] arguments) => Invoke(
        type,
        null,
        name,
        arguments
    );

    private static object? Invoke(
        Type type,
        object? value,
        string name,
        object?[] arguments
    )
    {
        try
        {
            return type.GetMethods(Members).Single(method => method.Name == name && method.GetParameters().Length == arguments.Length).Invoke(value, arguments);
        }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            throw;
        }
    }

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException(BeamLocationNames.Failure);
    }
}

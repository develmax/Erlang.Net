# Receive a greeting and stop

Run a mailbox loop with direct Erlang syntax and deterministic shutdown.

## Run

Use the [pinned SDK](../../../global.json) from the repository root.

```sh
dotnet build examples/Embedding/DirectReceive -m:1
dotnet run --no-build --project examples/Embedding/DirectReceive
```

Expected standard output

```text
Hello World
```

## Walkthrough

Open [Program.cs](Program.cs) and [DirectReceive.csproj](DirectReceive.csproj) side by side.

1. Spawn a worker in a managed runtime. The `receive` inside the loop suspends until a matching message arrives.
2. Send a two-element tuple from C#. [GreetingProtocol.cs](GreetingProtocol.cs) defines the two atoms. `GreetingProtocol.Hello` supplies the tag and `Term.String("World")` supplies the name.
3. The first clause binds `Name`. `~s` prints the name and `~n` ends the line. The worker signals `printed` only after the call returns.
4. The host waits for that signal before sending `{stop}`. `Term.Tuple(GreetingProtocol.Stop)` constructs the one-element tuple required by the pattern.
5. The second clause returns the atom `stop`. C# leaves the loop by returning `ok`. The host checks that the worker exited normally. Both host waits have timeouts.

## Try a change

Change `World` in the outgoing message to `Ada` and expect `Hello Ada`. Keep the tuple shape so the receive clause still matches. Rebuild before running again and undo the edit before running the shared checks.

See [Add Erlang to an existing project](../README.md#add-erlang-to-an-existing-project) for setup outside this repository.

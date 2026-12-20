# Typed lists in Pure

Run from examples/Interop with the local SDK settings.

```powershell
dotnet run --project Pure -c Release -p:BuildInParallel=false
dotnet run --project Pure -c Release --no-build -- bench 154
dotnet run --project Pure -c Release --no-build -- invoices 154
```

See [measurements and limitations](../../../docs/validation/part-2608/results.md). Use [verify.ps1](../verify.ps1) for both positive and negative builds.

## Example

With the [Order class](Order.cs), the following [orders.erl](orders.erl) function filters existing objects and returns calculated amounts.

```erlang
amounts(Orders, Minimum) ->
    [Q * P || #{paid := true, quantity := Q, price := P} <- Orders,
              Q >= Minimum, P > 0].
```

The [partial class](Orders.cs) declares the CLR types. Its method body is generated. Call it directly with an existing list. Revenue in the same module uses lists:filter, lists:map and lists:foldl.

```csharp
List<Order> rows = [
    new Order { Paid = true, Quantity = 3, Price = 120, Region = "EU" },
    new Order { Paid = false, Quantity = 8, Price = 10, Region = "US" }
];
List<long> amounts = Orders.Amounts(rows, 2); // [360]
long total = Orders.Revenue(rows, 2, 10L);   // 370
List<Order> copy = Orders.Identity(rows);   // same object references
```

## Create C# objects and call local functions

See [invoices.erl](invoices.erl), [typed signatures](Invoices.cs) and [InvoiceLine](InvoiceLine.cs). Given the rows above, these calls produce two different objects with amounts 720 and 1440. Both rates match the paid EU row.

```csharp
List<InvoiceLine> lines = Invoices.Lines(rows, [("EU", 2), ("US", 3), ("EU", 4)]);
long totalDue = Invoices.Total(lines); // 2160
```

```erlang
lines(Orders, Rates) ->
    [line(Region, Q, P, Rate)
     || #{paid := true, region := Region, quantity := Q, price := P} <- Orders,
        Q > 0, P > 0,
        {Currency, Rate} <- Rates, Currency =:= Region, Rate > 0].

line(Region, Q, P, Rate) ->
    #{region => Region, amount => amount(Q, P) * Rate}.

amount(Q, P) -> Q * P.
total(Lines) -> sum(Lines, 0).
sum([], A) -> A;
sum([#{amount := Value} | Rest], A) -> sum(Rest, A + Value).
```

- Calls resolve by local Erlang name and arity. Add a private static partial C# signature for each non-exported helper. Local references such as `fun twice/1` also work in lists:map/filter/foldl/foldr. No dynamic method lookup.
- Use `#{atom => Expression}` for object initializers. The target is the declared return type or the element type of the returned list. For a different intermediate type use a typed helper. C# checks accessible parameterless construction, required members, assignability and property names. Use trusted, side-effect-free constructors and accessors.
- Multiple non-strict list generators enumerate from left to right. A filter applies immediately at its position. Later generators can read earlier bindings, as in `[X || Group <- Groups, X <- Group]`. Rebinding shadows the prior name. The [original comparison](../../../docs/validation/part-2609/results.md) predates automatic indexing.
- Ordinary local functions can use multiple clauses, guards, scalar or mutual recursion, and prefix patterns on the first List parameter. Direct self calls in tail position update arguments simultaneously in a loop. Passing the matched tail as the next first argument advances an index. Explicitly using a tail elsewhere can materialize a copy. The common `[twice(H) | double_all(T)]` shape appends directly into one result list. Other recursion, including calls inside a case, uses the CLR stack with an execution-stack check. Ensure termination. There is no reduction budget or cancellation.

## Automatic equality joins

[KeyJoin](../Generator/KeyJoin.cs) looks at the first two non-strict generators over independent list parameters. The first filter after the second generator must compare one variable from each pattern by exact equality. Either operand order works. The original [invoice example](invoices.erl) uses one key. [Prices](prices.erl) matches a region and a tier together.

```erlang
composite(L, R) ->
    [{Id, P} || {A, B, Id} <- L, {X, Y, P} <- R, {A, B} =:= {X, Y}].
```

```csharp
var matches = Prices.Composite(
    [("EU", 2, 101), ("US", 2, 102), ("EU", 2, 103)],
    [("EU", 1, 5), ("EU", 2, 7), ("EU", 2, 9)]);
// [(101,7), (101,9), (103,7), (103,9)]
```

The same key can be written as `X =:= A, B =:= Y` or `A =:= X andalso Y =:= B`. The index uses a value tuple of the typed components. Each corresponding pair must have the same known CLR type (string, int, long or bool). Plain variables, tuple and statically resolved property/field patterns are recognized. Only complete adjacent filters are consumed. For example `A =:= X, B =:= Y andalso P > 0` indexes A/X and evaluates the entire following filter for matching rows. Dependent sources, repeated variables in a pattern, mixed key types or unrecognized expressions without an eligible prefix keep their scans.

### Choosing a plan

By default the generator emits both loops for an eligible query. [JoinPolicy](../Generator/JoinPolicy.cs) selects once per invocation using the original outer count N and inner count M, before filtering. Empty inputs scan. For positive counts the following comparisons use Int64 arithmetic.

| Key | Build an index when | First indexed inner size at N = 18 |
|---|---|---:|
| Single | N × M ≥ 6 × M + 3 × N | 5 |
| Composite | N × M ≥ 9 × M + 7 × N | 14 |

The left side estimates scanned pairs. The right side estimates index construction and probes. The [calibration and independent validation](../../../docs/validation/part-2611/results.md) optimize elapsed time on string and (string, int) keys. The composite rule is reused for wider keys. It does not estimate skew, memory pressure, filter selectivity or getter costs. The scan branch allocates no index. Build with `-p:PureIndexJoins=false` for a forced scan or `-p:PureIndexJoins=true` for a forced index on eligible joins. Omit the property to restore automatic selection.

The index is built on the first qualifying outer row, once per invocation. A dictionary points to chains of original inner positions. Reverse construction preserves original order and duplicates for each outer row. A right fold reverses both traversals. Null string components match null under Pure equality. LINQ Join skips a null scalar key, but value-tuple keys containing null remain comparable. Use stable lists and nonthrowing, side-effect-free getters. Expected index time is O(N + M + candidate pairs), with O(M) temporary storage. Duplicate keys can still produce a Cartesian product.

From examples/Interop after building the Release solution:

```powershell
py -3 measure-plans.py calibrate
py -3 measure-plans.py validate
dotnet run --project Pure -c Release --no-build -- joins 154
```

The runner checks generated code, saves trials in Pure/obj/plans and restores the automatic build. The fit prints suggested coefficients without editing source. The earlier `compare-joins.py` compares forced plans for the [original invoice workload](../../../docs/validation/part-2610/results.md).

## Add a module

1. Use the analyzer project reference from [Pure.csproj](Pure.csproj), including Private=false and ReferenceOutputAssembly=false. Add the source as an AdditionalFiles item. All .erl additional files in the consumer participate.
2. Declare a public static partial class in the global namespace matching the module. Use PascalCase for snake_case module, function and property names. Each exported Erlang function needs one public static partial method with that name and parameter count. Use ordinary identifiers and reserve the double underscore prefix for generated locals. For a list pipeline the first parameter must be List<T>. Additional arguments capture thresholds, exclusions or seeds. Return List<U> for a projection or a compatible accumulator for a fold.
3. Build. For inspection use `dotnet build Pure -t:Rebuild -p:EmitCompilerGeneratedFiles=true -c Release -m:1`. Inspect Pure/obj/Release/net10.0/generated/Generator/ListGenerator. PURE001 marks parser or lowering failures. For lowering the function name identifies the failing export and the parser position can be at end of file. C# diagnostics report missing properties and type mismatches in generated code. No dynamic evaluation or runtime fallback.

## Semantics

- The compiler supplies the module AST. Pipeline functions use one clause with distinct variable parameters and support multiple list generators, multiple boolean filters, nested lists:filter/2 and map/2, and terminal foldl/3 or foldr/3 with anonymous functions. Fold arguments are element then accumulator. Empty inputs keep the seed. Ordinary functions may take scalar arguments.
- Generic methods such as Identity<T> and Without<T> work for opaque elements. A projected property requires a concrete statically visible member. Atom-keyed map patterns read public C# members, including nested properties, without creating dictionaries or terms. Null fails a property pattern. Tuple patterns and construction use CLR tuples. Repeated variables test equality, underscore discards. Nonmatching generator patterns skip elements. Anonymous fun and case select the first matching guarded arm. Missing arms throw InvalidOperationException with function_clause or case_clause.
- Use signed int and long for checked integer arithmetic, bool for predicates and strings for text. Numeric promotions follow C#. Erlang text literals map to CLR strings. Exact equality uses EqualityComparer<T>.Default after C# inference, including custom equality. This differs from general Erlang term ordering and arbitrary precision. Supported operators include +, -, *, div, rem, >, >=, <, =<, =:=, =/=, not, andalso and orelse. Arithmetic exceptions in ordinary numeric guards fail the guard. Guard lambdas for arithmetic can allocate. Errors in mapped values or fold bodies propagate. Constant errors can fail C# compilation.
- Results preserve order and duplicates. Fixed-size projections allocate a list with the input capacity. Filtered outputs grow a temporary ArrayPool buffer, copy once into a sized list and release buffers in finally, clearing references. Pool memory may be retained. Folds accumulate directly. Inputs must be non-null, stable and have side-effect-free getters and operators. Fusion interleaves stages per element and foldr traverses backwards, so exception order can differ from eager Erlang lists.
- Unsupported forms include named recursive anonymous fun, remote user modules, arbitrary BIFs, processes, strict or zipped generators, general list pattern matching in case and fun, dynamic maps, unconstrained member lookup, arbitrary atoms and positional CLR constructors. This is a compiler-backed typed subset for trusted .erl inputs. Use Host for runtime semantics.

-module(iterator_options).
-export([make/2, plain/2, measured/2]).
make(a,Options) ->
    Handle = {a,initialize()},
    [done = update_key(Handle,K,V) || K := V <- Options],
    {ready,Handle};
make(b,Options) ->
    Handle = {b,initialize()},
    [done = update_key(Handle,K,V) || K := V <- Options],
    {ready,Handle}.
initialize() -> put(created,yes), handle.
update_key(H,K,V) -> put(setting,{H,K,V}), V.
plain(Data,Options) when is_map(Options) ->
    {ready,H} = make(a,Options),
    try plain(Data,H) after release(H) end;
plain(Data,{a,H}) ->
    dispatch(fun left/3,H,convert(Data)).
measured(Data,Options) when is_map(Options) ->
    {ready,H} = make(b,Options),
    try measured(Data,H) after release(H) end;
measured(Data,{b,H}) ->
    Values = case convert(Data) of
        [] -> [empty];
        Original -> Original
    end,
    done = accept(H,count_values(Values)),
    dispatch(fun right/3,H,Values).
release(H) ->
    put(released,H),
    case get(fail_release) of true -> erlang:error(release_failed); _ -> done end.
convert(invalid) -> erlang:error(input_error);
convert(V) -> V.
count_values(V) -> length(V).
accept(H,N) -> put(size_check,{H,N}), get(answer).
dispatch(F,H,V) -> F(H,V,done).
left(H,V,Tag) -> {l,H,V,Tag}.
right(H,V,Tag) -> {r,H,V,Tag}.

-module(p2bench).
-export([run/2, loop/3]).

loop(_, _, 0) -> ok;
loop(M, Expected, N) ->
    Expected = M:value(),
    loop(M, Expected, N-1).

run(M, N) ->
    {Load, {module,M}} = measure(code, load_abs, [atom_to_list(M)]),
    {Cold, V} = measure(M, value, []),
    loop(M, V, 500),
    {Hot, ok} = measure(?MODULE, loop, [M,V,N]),
    MFA = {?MODULE,loop,3},
    1 = erlang:trace(self(), true, [call]),
    1 = erlang:trace_pattern(MFA, true, [call_memory]),
    ok = ?MODULE:loop(M, V, N),
    {call_memory, Stats} = erlang:trace_info(MFA, call_memory),
    {_,Calls,Words} = lists:keyfind(self(), 1, Stats),
    io:format("~s ~B ~B ~B ~B ~B ~B~n",
              [base64:encode(term_to_binary(V)),Load,Cold,Hot,Calls,Words,erlang:system_info(wordsize)]).

measure(M,F,A) ->
    Start = os:perf_counter(nanosecond),
    Result = apply(M,F,A),
    {os:perf_counter(nanosecond)-Start, Result}.

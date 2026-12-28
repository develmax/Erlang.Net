%% Diagnostic only. Keep both the first source frame and the calling frame.
-module(seq_sites).
-export([run/1, check/1]).

run(sites) ->
    Args = [[4,2],[a,1],[1.0,2.0],[1,3,0],[a,a,0],[1,3,-1],[4,2,1]],
    [{direct(X), dynamic(X)} || X <- Args];
run(calls) ->
    [{direct2(N),direct3(N),zero(N)} || N <- [0,1,2,3,4,5,6,7,8,9,10,11,12]].

direct([A,B]) ->
    try lists:seq(A,B) of V -> {unexpected,V} catch C:R:T -> summarize(C,R,T) end;
direct([A,B,S]) ->
    try lists:seq(A,B,S) of V -> {unexpected,V} catch C:R:T -> summarize(C,R,T) end.

dynamic(Args) ->
    try apply(lists,seq,Args) of V -> {unexpected,V} catch C:R:T -> summarize(C,R,T) end.

summarize(C,R,[First,Second|_]) -> {C,R,First,Second};
summarize(C,R,Fewer) -> {short,C,R,Fewer}.

direct2(N) ->
    {reductions,R0}=process_info(self(),reductions),
    V=lists:seq(1,N),
    {reductions,R1}=process_info(self(),reductions),
    {N,length(V),R1-R0}.

direct3(N) ->
    {reductions,R0}=process_info(self(),reductions),
    V=lists:seq(N,1,-1),
    {reductions,R1}=process_info(self(),reductions),
    {N,length(V),R1-R0}.

zero(N) ->
    {reductions,R0}=process_info(self(),reductions),
    V=lists:seq(N,N,0),
    {reductions,R1}=process_info(self(),reductions),
    {N,length(V),R1-R0}.

check([_|_]) -> ok.

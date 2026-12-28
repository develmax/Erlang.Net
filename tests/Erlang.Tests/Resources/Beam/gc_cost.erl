-module(gc_cost).
-export([run/1,start/3]).

run({Op,N}) ->
    {P,M}=spawn_monitor(?MODULE,start,[self(),Op,N]),
    receive
        {P,V} -> receive {'DOWN',M,process,P,normal} -> V after 10000 -> exit(no_down) end;
        {'DOWN',M,process,P,R} -> exit(R)
    after 10000 -> exit(expired)
    end.

start(P,Op,N) ->
    true=garbage_collect(),
    {reductions,A}=process_info(self(),reductions),
    L=build(N,[]),
    {reductions,B}=process_info(self(),reductions),
    true=collect(Op),
    {reductions,C}=process_info(self(),reductions),
    true=collect(Op),
    {reductions,D}=process_info(self(),reductions),
    true=collect(Op),
    {reductions,E}=process_info(self(),reductions),
    P ! {self(),{B-A,C-B,D-C,E-D,length(L)}}.

build(0,L) -> L;
build(N,L) -> build(N-1,[{N,N}|L]).

collect(major) -> garbage_collect();
collect(minor) -> garbage_collect(self(),[{type,minor}]);
collect(self) -> garbage_collect(self()).

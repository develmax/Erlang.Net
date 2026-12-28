#!/usr/bin/env escript
-mode(compile).

main(["code",Image,Count]) ->
    N=list_to_integer(Count),
    {beam_file,proc_queue,_,_,_,Fns}=beam_disasm:file(Image),
    [{allocate,N,1}]=allocations(Fns,wake),
    {beam_file,proc_lib,_,_,_,Proc}=beam_disasm:file(code:which(proc_lib)),
    [{allocate,2,3}|_]=allocations(Proc,wake_up),
    io:format("ok worker allocate=~B~n",[N]);
main([Expected,Actual,Label,Count]) ->
    {ok,Reference}=file:read_file(Expected),
    {ok,Observed}=file:read_file(Actual),
    Rows=binary_to_term(Reference),
    Rows=binary_to_term(Observed),
    192=length(Rows),
    192=length(lists:usort([Key || {Key,_}<-Rows])),
    [ok=check(Row,list_to_integer(Count)) || Row<-Rows],
    io:format("ok ~s exact=192~n",[Label]).

allocations(Fns,Name) ->
    [I || {function,F,_,_,Code}<-Fns,F=:=Name,I={allocate,_,_}<-Code].

snapshot([{garbage_collection,C},{heap_size,H},{total_heap_size,T},{messages,M}]) ->
    {proplists:get_value(minor_gcs,C),H,T,M}.

check({{F,D,S,_,H,Threshold,_},{Before,Asleep,Resumed}},Locals) ->
    {Minor,H,Total,[]}=snapshot(Before),
    Msgs=[wake,sentinel],
    case D of
        queued ->
            direct=Asleep,
            {Minor,H,Total,Msgs}=snapshot(Resumed);
        later ->
            Base=case F of erlang->7;proc_lib->13 end,
            Size=case S of none->Base;keep->Base+6 end,
            {Minor,Size,Size,[]}=snapshot(Asleep),
            case {F,Locals,Minor>=Threshold} of
                {erlang,0,_} -> {Minor,Size,Size,Msgs}=snapshot(Resumed);
                {_,_,true} -> {0,H,H,Msgs}=snapshot(Resumed);
                _ ->
                    Old=case Size of 19->51;_->12 end,
                    Next=Minor+1,
                    Capacity=H+Old,
                    {Next,H,Capacity,Msgs}=snapshot(Resumed)
            end
    end,
    ok.

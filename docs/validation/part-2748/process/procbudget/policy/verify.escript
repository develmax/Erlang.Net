#!/usr/bin/env escript
-mode(compile).

main(["code",Image,_]) ->
    {beam_file,proc_budget,_,_,_,Fns}=beam_disasm:file(Image),
    [{allocate,0,1}]=[I||{function,wake,_,_,Code}<-Fns,I={allocate,_,_}<-Code],
    io:format("ok worker allocate=0~n");
main([Expected,Actual,Label,_]) ->
    {ok,E}=file:read_file(Expected),
    {ok,A}=file:read_file(Actual),
    Rows=binary_to_term(E),
    Rows=binary_to_term(A),
    288=length(Rows),
    288=length(lists:usort([K||{K,_}<-Rows])),
    [ok=check(Key,Observation)||{Key,Observation}<-Rows],
    io:format("ok ~s exact=288~n",[Label]).

check({Module,H,Limit,F,Kill,Shared,B},Observation) ->
    Max=#{size=>Limit,kill=>Kill,error_logger=>false,include_shared_binaries=>Shared},
    Snap=fun(Young,Total,Minor) ->
        {Young,Total,[{max_heap_size,Max},{min_bin_vheap_size,46422},{min_heap_size,H},
                      {fullsweep_after,F},{minor_gcs,Minor}]}
    end,
    Bytes=case B of 0 -> 0;512 -> 11 end,
    case Module of
        erlang ->
            N=7+Bytes,
            Same=Snap(N,N,0),
            {Same,Same,normal,{0,0},{0,0}}=Observation;
        proc_lib ->
            N=13+Bytes,
            Sleep=Snap(N,N,0),
            {Peak,Old,Count}=case {F,B,Shared} of
                {0,0,_}->{H+13,0,0};
                {24,0,_}->{H+20,12,1};
                {24,512,false}->{H+70,51,1};
                {24,512,true}->{H+70+64,51,1}
            end,
            case Kill andalso Limit < Peak of
                true -> {Sleep,killed,{0,0},{0,0}}=Observation;
                false ->
                    Active=Snap(H,H+Old,Count),
                    {Sleep,Active,normal,{0,0},{1,6}}=Observation
            end
    end,
    ok.

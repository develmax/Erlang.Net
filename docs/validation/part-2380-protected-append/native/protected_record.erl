-module(protected_record).
-export([pairs/1,rows/1,notice/4]).
-record(output,{input,converted}).
pairs(Entries) ->
    lists:foldl(fun({_Kind,N},Acc) ->
                        try
                            Values = lists:duplicate(N,item),
                            [#output{input=N,converted=Values}|Acc]
                        catch _:_ -> Acc
                        end
                end,[],Entries).
rows(Entries) ->
    lists:foldl(fun({row,N,ready},Acc) ->
                        try
                            Values = lists:duplicate(N,item),
                            [#output{input=N,converted=Values}|Acc]
                        catch _:_ -> Acc
                        end;
                   (Skipped,Acc) ->
                        case lists:member(enabled,[enabled]) of
                            true -> erlang:apply(?MODULE,notice,[location,level|["test",[element(1,Skipped)]]]);
                            false -> ok
                        end,
                        Acc
                end,[],Entries).
notice(_,_,_,[Type]) -> put(last,Type).

-module(list_slots).
-export([filter/2, walk/3, open/3]).
filter(Input,Ex) -> scan(Input,Ex,[]).
scan([],_,Out) -> Out;
scan([{K,V}|Next],Ex,Out) ->
    case lists:member(K,Ex) of
        true -> scan(Next,Ex,Out);
        false -> scan(Next,Ex,[{K,V}|Out])
    end.
walk([],_,_) -> done;
walk([{K,_}|Next],Op,Data) ->
    case choose(K,Op,Data) of
        {halt,_}=Result -> Result;
        _ -> walk(Next,Op,Data)
    end.
choose(stop,_,Value) -> {halt,Value};
choose(_,_,_) -> go.
open([],_,V) -> V;
open([{K,V}|Next],F,Acc) ->
    case F(K) of true -> open(Next,F,[V|Acc]); false -> open(Next,F,Acc) end.

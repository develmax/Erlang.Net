-module(protected_values).
-on_load(boot/0).
-export([invoke/1,changed/1,strict/1]).
boot() -> ok.
invoke(X) ->
    Data = [start,X],
    try perform(call,Data) of
        {ok,_}=Pair -> Pair;
        Other -> Other
    catch error:Reason -> {failed,{reason,Reason}} end.
changed(X) ->
    Data = [start,X],
    try perform(call,Data) of
        {ok,V} -> V;
        Other -> Other
    catch error:Reason -> {failed,{reason,Reason}} end.
strict(X) ->
    Data = [start,X],
    try perform(call,Data) of
        {ok,_}=Pair -> Pair
    catch error:Reason -> {failed,{reason,Reason}} end.
perform(call,[_,boom]) -> error(oops);
perform(call,[_,raised]) -> throw(raised);
perform(call,[_,no]) -> no;
perform(call,[_,V]) -> {ok,V}.

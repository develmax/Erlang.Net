-module(field_inputs).
-export([go/2]).
go(Reason,{A,B,L}=State) ->
    _=[Pid ! {Tag,done} || {Tag,Pid} <- L],
    pass(A,State),
    consume(B),
    exit(Reason).
pass(A,S) -> put(first,{A,S}).
consume(B) -> put(second,B).

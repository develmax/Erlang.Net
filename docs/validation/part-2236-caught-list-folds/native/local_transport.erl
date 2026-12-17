-module(local_transport).
-export([encode_action_reply/3,encode_transaction/3]).
encode_action_reply(_,_,other) -> unexpected;
encode_action_reply(_,_,bad) -> {ok,bad};
encode_action_reply(_,_,failure) -> {error,reason};
encode_action_reply(_,_,error) -> {error,not_implemented};
encode_action_reply(_,_,X) -> {ok,X}.
encode_transaction(_,_,{transactionReply,Reply}) -> {ok,Reply}.

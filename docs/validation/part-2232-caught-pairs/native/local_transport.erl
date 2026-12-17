-module(local_transport).
-export([encode_action_requests/3,encode_message/3,encode_transaction/3]).
encode_action_requests(_,_,X) -> X.
encode_message(_,_,_) -> get(reply).
encode_transaction(_,_,{transactionRequest,{'TransactionRequest',_,X}}) -> X.

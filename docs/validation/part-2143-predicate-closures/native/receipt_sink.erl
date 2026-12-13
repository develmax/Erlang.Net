-module(receipt_sink).
-export([init/1,handle_begin/3,handle_end/3,handle_cancel/3,terminate/2]).
init(Opts)->proplists:get_value(owner,Opts).
handle_begin(_,_,P)->P.
handle_end(_,_,P)->P.
handle_cancel(_,_,P)->P.
terminate(Result,P)->P!Result.

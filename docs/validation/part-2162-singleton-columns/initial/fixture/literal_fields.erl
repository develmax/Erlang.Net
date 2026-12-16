-module(literal_fields).
-export([edit/2,props/1,msg/2,send/1]).
-record(box,{item}).
edit(L,R) when is_list(L) -> lists:foldl(fun edit/2,R,L);
edit({item,V},R) -> R#box{item=V}.
props(fields) -> [item];
props(size) -> 2;
props({index,item}) -> 2.
msg(13,turn) -> left;
msg(13,stop) -> right;
msg(_,_) -> wait.
send(aa) -> erlang:atom_to_list(aa);
send(bb) -> erlang:atom_to_list(bb);
send(cc) -> erlang:atom_to_list(cc);
send(_) -> erlang:error(no_key).

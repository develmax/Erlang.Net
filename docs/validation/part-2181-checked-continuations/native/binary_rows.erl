-module(binary_rows).
-export([compare/2, change/2, padded/1, sparse/1, unpack/1, add_ref/1, drop_ref/1]).
-record(cell,{id,role,notes}).
-record(packet,{data,length}).

compare(#cell{id=A},#cell{id=B}) -> A =:= B.
change(C=#cell{},K) when is_atom(K) -> C#cell{role=K}.

padded(N) when N > 10 -> #packet{data= <<0:(N*8)>>,length=N};
padded(N) -> #packet{data= <<0:((10+1)*8)>>,length=N}.
unpack(#packet{data=B,length=N}) when N > 10 -> B;
unpack(#packet{data=B,length=N}) ->
    <<Part:N/binary,_/binary>> = B,
    Part.

add_ref(#packet{}=P) ->
    case get(P) of
        I when is_integer(I) -> put(P,I+2);
        undefined -> put(P,2)
    end,
    done;
add_ref(B) when is_binary(B) ->
    case byte_size(B) > 3 of
        true -> ok;
        false -> erlang:error(undersized)
    end,
    add_ref(#packet{data=B,length=byte_size(B)}).

drop_ref(#packet{}=P) ->
    case erase(P) of
        undefined -> done;
        2 -> done;
        I -> put(P,I-2),done
    end;
drop_ref(B) when is_binary(B) ->
    drop_ref(#packet{data=B,length=byte_size(B)}).

sparse(N) when N > 70 -> #packet{data= <<0:(N*8)>>,length=N};
sparse(N) -> #packet{data= <<0:((70+1)*8)>>,length=N}.

-module(chunk_scan).
-export([read/7,chunk/3,release/1,update/2]).
read(F,G,SoFar,Handle,Name,Rest,S) ->
    case ?MODULE:chunk(Handle,Name,SoFar) of
        {part,Bin} ->
            split(list_to_binary([SoFar,Bin]),F,G,Handle,Name,Rest,S);
        finished ->
            ok=?MODULE:release(Handle),
            Next=?MODULE:update([{Name,finished}|Rest],S),
            F(binary_to_list(SoFar),Next);
        Error -> exit(Error)
    end.
split(B,F,G,H,N,R,S) when is_binary(B) ->
    search(byte_size(B)-1,B,F,G,H,N,R,S).
search(0,B,F,G,H,N,R,S) ->
    read(F,G,B,H,N,R,S);
search(Size,B,F,G,H,N,R,S) ->
    case B of
        <<_Skipped:Size/binary, X/integer, Tail/binary>> when X==44; X==59; X==32 ->
            {Part,_}=split_binary(B,Size+1),
            Next=?MODULE:update([{Tail,N,H}|R],S),
            F(binary_to_list(Part),Next);
        _ -> search(Size-1,B,F,G,H,N,R,S)
    end.
chunk(H,_,_) ->
    case get(H) of
        [V|T] -> put(H,T),V;
        _ -> finished
    end.
release(fail) -> bad;
release(_) -> ok.
update(Items,S) -> {Items,S}.

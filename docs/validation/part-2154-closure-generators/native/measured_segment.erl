-module(measured_segment).
-export([scan/2]).
scan(Input,Mode) ->
    maybe
        {yes, <<"AB",Tag:2/bytes,N:16/little>>} ?= read(Input,6),
        {yes, <<Body:N/bytes>>} ?= read(Input,N),
        try check(Body,Mode) of
            <<X:2/bytes,_/bits>> -> {result,X,Tag};
            <<_/bits>> -> short
        catch
            error:_ -> caught
        end
    else
        {yes, <<_/bits>>} -> invalid;
        done -> short;
        {fail,_}=E -> E
    end.
read({H,_},6) -> H;
read({_,B},_) -> B.
check(_,raise_it) -> erlang:error(badarg);
check(B,pass) -> B.

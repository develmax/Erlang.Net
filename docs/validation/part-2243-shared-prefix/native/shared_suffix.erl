-module(shared_suffix).
-export([run/1]).
-record(packet,{kind,body}).
run(Input) ->
    case classify(Input) of
        {error,_}=Failure -> Failure;
        Binary -> decode(Binary)
    end.
classify(B) when is_binary(B) -> B;
classify(_) -> {error,not_binary}.
decode(B) ->
    Size=byte_size(B)-1,
    case B of
        <<Raw:Size/binary,0:8>> -> decode(Raw);
        <<Raw:Size/binary,Type:8>> when Type =:= 7 orelse Type =:= 5 orelse Type =:= 9 ->
            case byte_size(Raw) > 3 of
                true -> {failed,{overflow,byte_size(Raw)}};
                false -> #packet{kind=Type,body=Raw}
            end;
        _ -> empty
    end.

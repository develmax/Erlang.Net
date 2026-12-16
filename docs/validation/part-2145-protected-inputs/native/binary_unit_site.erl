-module(binary_unit_site).
-export([take/1]).
-record(span, {width, bytes, marker}).

take(#span{bytes = Bin} = State) when is_binary(Bin) ->
    N = State#span.width,
    if
        byte_size(Bin) >= N ->
            <<Head:N/binary, Tail/binary>> = Bin,
            Next = State#span{bytes = Tail},
            {chunk, Head, Next};
        byte_size(Bin) < N ->
            {end_of_input, Bin, State#span.marker}
    end;
take(Old) ->
    Upgraded = convert(Old),
    take(Upgraded).

convert({old, Bytes, N}) ->
    #span{width = N, bytes = Bytes, marker = converted}.

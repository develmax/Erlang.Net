-module(stream_rows).
-export([step/2, finish_rows/2, drain/1, vector/1]).
vector([raise]) -> error(short);
vector([odd]) -> wrong;
vector(X) -> X.

step(C,D) when is_list(D) ->
    try ?MODULE:vector(D) of
        [] -> step(C,<<>>);
        [H] -> step(C,H);
        [H|T] ->
            case step(C,H) of
                {go,R,V} -> {go,[R|T],V};
                {go,V} -> {go,T,V}
            end
    catch _:_ -> error(badarg) end;
step({alpha,R},D) -> left_edge(R,D,read);
step({beta,R},D) -> right_edge(R,D,read).

left_edge(_,split,read) -> {go,<<"c">>,<<"a">>};
left_edge(_,invalid,read) -> bad;
left_edge(_,D,read) -> {go,D};
left_edge(_,_,pull) ->
    [H|T] = get(events),
    put(events,T), H;
left_edge(_,<<"a">>,last) -> {go,<<"b">>,1};
left_edge(_,<<"b">>,last) -> {again,2};
left_edge(_,<<>>,last) -> {end_row,3};
left_edge(_,<<"!">>,last) -> {other,4};
left_edge(_,D,last) -> {end_row,D}.
right_edge(R,D,Op) -> left_edge(R,D,Op).
reset_row(C) -> put(reset,C).

drain({alpha,R}=C) ->
    case left_edge(R,<<>>,pull) of
        {go,_}=Y -> Y;
        {end_row,D} -> {go,D};
        {again,H} ->
            {go,T} = drain(C),
            {go,iolist_to_binary([H,T])}
    end;
drain(C={beta,_}) -> error({reject,{context,C}}).

finish_rows({alpha,R},D) when is_binary(D) ->
    walk(fun left_edge/3,R,D);
finish_rows({beta,R}=C,D) when is_binary(D) ->
    Y = walk(fun right_edge/3,R,D), reset_row(C), Y;
finish_rows(C,[]) -> finish_rows(C,<<>>);
finish_rows(C,[H]) when is_binary(H) -> finish_rows(C,H);
finish_rows(C,D) ->
    case step(C,D) of
        {go,R,V} ->
            case finish_rows(C,R) of {closed,T} -> {closed,[V|T]} end;
        {go,V} ->
            case finish_rows(C,<<>>) of {closed,T} -> {closed,[V|T]} end
    end.

walk(F,R,D) when is_binary(D) ->
    case F(R,D,last) of
        {go,Next,H} ->
            case walk(F,R,Next) of {closed,T} -> {closed,[H|T]} end;
        {again,H} ->
            case walk(F,R,<<>>) of {closed,T} -> {closed,[H|T]} end;
        {end_row,H} -> {closed,[H]}
    end.

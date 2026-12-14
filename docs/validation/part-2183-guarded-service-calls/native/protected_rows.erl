-module(protected_rows).
-export([route/2, load_rows/1, parse_rows/1, unsafe_input/2]).
route(L=[H|_],Mode) when is_tuple(H) -> run_rows(L,Mode);
route(Source,Mode) ->
    try ?MODULE:load_rows(Source) of
        {loaded,[L]} -> run_rows(L,Mode)
    catch
        exit:_ -> throw({failed,{source,Source}})
    end.

load_rows(stop) -> exit(stopped);
load_rows(bad) -> error(raised);
load_rows(other) -> throw(outside);
load_rows(short) -> {loaded,[]};
load_rows(long) -> {loaded,[a,b]};
load_rows(L) -> {loaded,[L]}.

parse_rows(ignored) -> throw(skipped);
parse_rows(L) -> {parsed,L}.

run_rows(L,M) ->
    case catch ?MODULE:parse_rows(L) of
        {parsed,C} ->
            A = proplists:get_value(first,C,a),
            B = proplists:get_value(second,C,1),
            D = proplists:get_value(third,C,d),
            case select_row(A,B,D,M) of
                yes ->
                    Y = perform(C,A,B,D),
                    cleanup(A,B,D), Y;
                R -> R
            end;
        R -> R
    end.

select_row(A,B,D,pass) when is_integer(B) -> accept(A,B,D,pass);
select_row(A,B,D,deny) when is_integer(B) -> accept(A,B,D,deny).
accept(A,B,D,M) when is_integer(B) andalso is_atom(M) ->
    Name = identify(A,B,D),
    case whereis(Name) of
        P when is_pid(P) -> permit(P,M);
        _ -> missing
    end.
identify(_,_,_) -> init.
permit(_,pass) -> yes;
permit(_,deny) -> no.
perform(_,fail,_,_) -> error(operation);
perform(C,A,B,D) -> {C,D,B,A}.
cleanup(A,B,D) -> put(cleaned,{A,B,D}).

unsafe_input(A,M) -> check(A,M).
check(A,M) when is_integer(A) andalso is_atom(M) -> {M,A}.

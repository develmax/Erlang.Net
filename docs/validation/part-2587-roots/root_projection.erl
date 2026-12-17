-module(root_projection).
-export([build/3, wrap/1, collect/3, run/1]).
build(A,B,C) ->
    V = ?MODULE:wrap(A),
    case V of
        {ok,_} ->
            O = ?MODULE:collect([fun() -> V end],B,C),
            T = ?MODULE:wrap(O),
            case T of
                {ok,_} -> ?MODULE:collect([fun() -> T end],B,C);
                Error -> Error
            end;
        Error -> Error
    end.
wrap(no) -> failed;
wrap(A) -> {ok,A}.
collect([F],B,C) -> {F(),B,C}.
run(X) -> build(X,second,third).

%% Local hibernation and register-transfer controls.
%% Compiled with OTP 29.2.1 erlc +deterministic.
-module(hibernate_frames).
-export([start/1, apply_start/1, raise_start/0, direct/2, tail/0, dynamic/3, dispatch/3]).

start(Shape) ->
    Parent = self(),
    Token = make_ref(),
    spawn_opt(fun() ->
        Invoke = fun(Who) ->
            case Shape of
                tail ->
                    Who ! ready,
                    ok = tail();
                last ->
                    ok = direct(Who, ready);
                dynamic ->
                    ok = dynamic(Who, ready, hibernate);
                held ->
                    Who ! hold,
                    receive start -> ok end,
                    ok = erlang:hibernate();
                _ ->
                    Who ! ready,
                    ok = erlang:hibernate()
            end,
            receive wake -> ok end,
            Token
        end,
        Token = dispatch(Shape, Invoke, Parent),
        Parent ! done
    end, [monitor]).

dispatch(minimal, F, P) -> F(P);
dispatch(deep, F, P) -> recurse(512, F, P);
dispatch(data, F, P) -> data(0, F, P);
dispatch(both, F, P) -> data(512, F, P);
dispatch(_, F, P) -> F(P).

recurse(0, F, P) -> F(P);
recurse(N, F, P) ->
    Value = recurse(N-1, F, P),
    true = is_reference(Value),
    Value.

data(Depth, F, P) ->
    Live = lists:seq(1,1024),
    Result = recurse(Depth, F, P),
    Live = lists:seq(1,1024),
    Result.

tail() -> erlang:hibernate().

direct(P, Notice) ->
    P ! Notice,
    erlang:hibernate().

dynamic(P, Notice, Function) ->
    P ! Notice,
    apply(erlang, Function, []).

apply_start(Minimum) ->
    P = self(),
    spawn_opt(fun() ->
        P ! ready,
        erlang:hibernate(erlang, apply, [fun resumed/1, [P]])
    end, [monitor, {min_heap_size, Minimum}]).

resumed(P) ->
    receive wake -> P ! process_info(self(), heap_size) end.

raise_start() ->
    Parent = self(),
    Token = make_ref(),
    spawn_opt(fun() ->
        F = fun(Who) ->
            Who ! ready,
            ok = erlang:hibernate(),
            receive wake -> throw({resumed, Token}) end
        end,
        try dispatch(minimal, F, Parent) of
            _ -> error(unexpected_return)
        catch
            throw:{resumed,Token} -> Parent ! done
        end
    end, [monitor]).

-module(protected_bind).
-export([go/2,unsafe/2]).
go(skip,P) -> bind(none,P);
go(use,P) -> bind(sample_name,P).
bind(none=Name,P) -> finish(Name,P);
bind(Name,P) ->
    try register(Name,self()) of
        true -> finish(Name,P)
    catch
        _:_ ->
            P ! {self(),failed},
            exit(unavailable)
    end.
finish(Name,P) -> {Name,P}.
unsafe(Name,P) ->
    try register(Name,self()) of
        true -> finish(Name,P)
    catch
        error:badarg -> P ! {self(),bad}
    end.

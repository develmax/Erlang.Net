-module(ref_queue).
-export([work/1,untrusted/2]).
-record(st,{items=[],count=0}).
work(Mode) ->
    A = make_ref(),
    B = make_ref(),
    S = push(B,push(A,#st{})),
    case Mode of
        hit -> remove(A,S);
        head -> remove(B,S);
        miss -> remove(not_a_ref,S)
    end.
push(Value,#st{items=L,count=N}=S) ->
    S#st{items=[Value|L],count=N+1}.
remove(V,#st{items=L,count=N}=Old) ->
    try
        Result = delete(V,L),
        New = Old#st{items=Result,count=N-1},
        done(New)
    catch
        throw:missing -> Old
    end.
done(S) -> S.
delete(_,[]) -> throw(missing);
delete(V,[V|T]) -> T;
delete(V,[H|T]) -> [H|delete(V,T)].
untrusted(_,[]) -> throw(missing);
untrusted(V,[V|T]) -> T;
untrusted(V,[H|T]) -> [H|untrusted(V,T)].

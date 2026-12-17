-module(guarded_products).
-export([run/2,handle/4,track/4,act/2]).
-record(cfg,{limit,handler,ref,id}).
-record(entry,{id,part}).
run(#cfg{}=C,R) -> choose(C,R).
choose(#cfg{limit=Max}=C,R) ->
    #entry{part=Field}=R,
    case Field of
        {parts,L} when is_list(L) andalso length(L) >= 1 ->
            case measure(C,L) of
                {N,A} when N =< (Max-5) ->
                    guarded_products:track(3,group,small,[mark,C|[N,Max]]),
                    V={parts,A},
                    P=R#entry{part=V},
                    Q=convert(C,P),
                    Out={result,Q},
                    finish(C,Out);
                {N,A} ->
                    guarded_products:track(3,group,big,[mark,C|[N,Max]]),
                    split(C,R,A)
            end;
        _ ->
            Q=convert(C,R),
            Out={result,Q},
            finish(C,Out)
    end.
measure(_,L) -> {length(L),lists:reverse(L)}.
split(_,_,A) -> {big,A}.
convert(_,X) -> X.
finish(_,Out) -> Out.
track(_,_,Label,Values) -> put(log,{Label,Values}).
handle(C,F,X,Extra) ->
    #cfg{handler=M,ref=H}=C,
    guarded_products:track(3,group,beginning,[mark,C|[{data,X},{method,F}]]),
    Args=[H,X|Extra],
    case catch apply(M,F,Args) of
        good -> {done,X};
        {skip,Why} ->
            guarded_products:track(3,group,skipped,[mark,C|[{data,X},{skip,Why}]]),
            {bad,{skipped,Why}};
        {wrong,Why} ->
            mark(C#cfg.id),
            guarded_products:track(3,group,fault,[mark,C|[{data,X},{wrong,Why}]]),
            describe(one,[F,H,Why]),
            {bad,{failed,Why}};
        {'EXIT',Why}=All ->
            mark(C#cfg.id),
            guarded_products:track(3,group,fault,[mark,C|[{data,X},{exit,Why}]]),
            describe(two,[F,H,Why]),
            {bad,{failed,All}};
        Other ->
            mark(C#cfg.id),
            guarded_products:track(3,group,fault,[mark,C|[{data,X},{other,Other}]]),
            describe(three,[F,H,Other]),
            {bad,{failed,Other}}
    end.
act(_,Value) -> Value.
mark(Id) -> put(id,Id).
describe(Key,Values) -> put(info,{Key,Values}).

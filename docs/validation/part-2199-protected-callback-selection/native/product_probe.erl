-module(product_probe).
-export([qp_route/4]).
-record(qp_msg,{who,name,kind}).
-record(qp_info,{label,value,available}).
-record(qp_env,{info}).
qp_prepare(B,_) -> B.
qp_pick(_,V,_) -> V.
qp_set(X,Y,U,K,B) -> {X,Y,U,K,B}.
qp_first({X,_,_,_,_}) -> {first,X}.
qp_second({_,Y,_,_,_}) -> {second,Y}.
qp_pair(X,Y) -> {X,Y}.
qp_note(_,throw_note,_) -> throw(qp_note_failed);
qp_note(_,_,_) -> ok.
qp_error(_,X,_,_,_,B) -> {X,B}.
qp_answer(_,Y) -> Y.
qp_route(run, M = #qp_msg{who=U,name=N,kind=K}, State = {base,one}, B) ->
    E = qp_prepare(B,U),
    #qp_env{info=I} = E,
    case {N,I#qp_info.label,K} of
        {"xy","z",fast} ->
            case qp_pick(M,I#qp_info.value,I) of
                {drop,_,{A,V}} ->
                    R = qp_pair(A,E#qp_env{info=V}),
                    {keep,R};
                {add,U,{A,V}} ->
                    R = qp_set(A,V,U,K,E),
                    {done,R,[qp_first(R),qp_second(R),fixed]}
            end;
        {"xy","z",K} ->
            case lists:member(K,I#qp_info.available) of
                true ->
                    case qp_pick(M,I#qp_info.value,I) of
                        {add,U,{A,V}} ->
                            R = qp_set(A,V,U,K,E),
                            {done,R,[qp_first(R),qp_second(R),fixed]};
                        {drop,{U,Why},{A,V}} when K == 1 ->
                            qp_note(U,Why,E),
                            R = qp_pair(A,E#qp_env{info=V}),
                            {changed,later,R};
                        {drop,{U,Why},{A,V}} ->
                            qp_note(U,Why,E),
                            R = qp_pair(A,E#qp_env{info=V}),
                            {keep,R}
                    end;
                false ->
                    {again,[{run,M#qp_msg{kind=fast}}]}
            end;
        {N,_,_} when N =/= "xy" ->
            {Msg,R} = qp_error(5,qp_pair(why,[N]),code,2,State,E),
            {stop,Msg,R}
    end;
qp_route(run,{envelope,_} = M,{a,one},E) ->
    case qp_answer(M,E#qp_env.info) of
        {add,U,{A,V}} ->
            R = qp_set(A,V,U,slow,E),
            {done,R,[qp_first(R),qp_second(R),fixed]};
        {drop,{U,Why},{A,V}} ->
            qp_note(U,Why,E),
            R = qp_pair(A,E#qp_env{info=V}),
            {keep,R};
        {memo,_,{A,V}} ->
            R = qp_pair(A,E#qp_env{info=V}),
            {saved,R}
    end;
qp_route(run,{envelope,_} = M,{b,one},E) ->
    {add,U,{A,V}} = qp_answer({wrapped,M},E#qp_env.info),
    R = qp_set(A,V,U,slow,E),
    {done,R,[qp_first(R),qp_second(R),fixed]};
qp_route(T,M,S,E) -> qp_fallback(T,M,S,E).
qp_fallback(T,M,S,E) -> {fallback,T,M,S,E}.

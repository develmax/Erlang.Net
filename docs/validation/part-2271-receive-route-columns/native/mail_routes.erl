-module(mail_routes).
-export([loop/1]).
-record(ctx,{off,other}).
loop(S) ->
    receive
        {sent, quick, _} -> finish(quick(S));
        {sent, Ref, _} -> finish(resolve(Ref,S));
        {ask, Sender, _} when S#ctx.off -> Sender ! {self(),closed};
        {ask, Sender, Q} -> route(Sender,Q,S);
        {notice,{ready,Key,_}} ->
            case wanted(Key,S) of
                true -> finish(add(self(),Key,S));
                false -> finish(S)
            end
    end.
quick(S) -> {fast,S}.
resolve(R,S) -> {R,S}.
route(P,Q,S) -> {P,Q,S}.
wanted(K,_) -> put(checked,K),K =:= hit.
add(P,K,S) -> {P,K,S}.
finish(X) -> {finished,X}.

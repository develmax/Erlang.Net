-module(ticket_flow).
-export([submit/5,prepare/5,start/2,finish/4,clean/2]).
submit(Owner,Manager,Flag,Payload,Mode) ->
    Ticket = make_ref(),
    Params = ?MODULE:prepare(options,[{caller,self()}],Mode,test,5),
    case ?MODULE:start(Manager,#{token=>Ticket,task=>{run,[Owner,Ticket,Payload,Params]},flag=>Flag}) of
        {started,_} ->
            try
                receive
                    {ready,Ticket,Client} -> ?MODULE:finish(Client,Owner,Payload,Params)
                after 50 -> error(expired)
                end
            catch
                error:{badmatch,{failed,Reason}} -> {failed,Reason};
                error:expired ->
                    ?MODULE:clean(Manager,Ticket),
                    {failed,late}
            end;
        Other -> Other
    end.
prepare(options,[{caller,P}],X,test,5) when P =:= self() -> X.
start(reject,_) -> denied;
start(slow,_) -> {started,slow};
start(P,#{token:=T,task:={run,[owner,T,msg,_]},flag:=true}) ->
    self() ! {ready,T,P},
    {started,P}.
finish(_,_,_,fail) -> error({badmatch,{failed,no}});
finish(_,_,_,panic) -> error(unexpected);
finish(_,_,_,cancel) -> throw(stop);
finish(Client,O,V,M) -> {Client,O,V,M}.
clean(M,T) when is_reference(T) -> put(cleaned,M).

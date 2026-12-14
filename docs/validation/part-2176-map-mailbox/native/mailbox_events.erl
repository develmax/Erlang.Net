-module(mailbox_events).
-export([ticket/1, wait_ticket/1, run/1, change/2, noop/0]).
-record(slot,{handle,cmd = [],flags = [],hook}).
noop() -> ok.
ticket(Tag) ->
    P = spawn(?MODULE,noop,[]),
    self() ! {Tag,P},
    reply_ticket(P).
reply_ticket(Peer) ->
    receive
        {yes,Peer}=Whole -> Whole;
        {none,Peer} -> missing;
        {Why,Peer} -> {unknown,Why}
    end.
wait_ticket(Key) ->
    receive
        {Key,{ack,[8]}} -> ready;
        {done,Key,again} -> wait_ticket(Key);
        {done,Key,Reason} -> {failed,Reason}
    end.
setup() -> put(log,[]).
acquire() -> get(choice).
finish(Parent,S) -> {Parent,S}.
run(Caller) -> begin_slot(Caller,ctx).
begin_slot(To,Parent) ->
    setup(),
    case catch acquire() of
        {found,Ref} ->
            To ! {created,self()},
            finish(Parent,#slot{handle=Ref});
        absent -> To ! {absent,self()};
        denied -> To ! {denied,self()}
    end.
change(To,Handle) -> replace(To,ctx,#slot{handle=Handle,cmd=sync}).
retire(K) -> put(log,[K]).
send_step(K,Command) -> put(log,[{K,Command}|get(log)]).
replace(To,Parent,#slot{handle=Old}=S) ->
    setup(),
    case catch acquire() of
        {found,New} ->
            _ = retire(Old),
            receive
                {ready,Old,_Info} ->
                    _ = send_step(New,S#slot.cmd),
                    To ! {swapped,ok},
                    finish(Parent,S#slot{handle=New})
            after 2 ->
                _ = send_step(New,S#slot.cmd),
                To ! {swapped,late},
                finish(Parent,S#slot{handle=New})
            end;
        absent -> To ! {swapped,absent}, finish(Parent,S);
        denied -> To ! {swapped,denied}, finish(Parent,S)
    end.
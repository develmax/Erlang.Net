-module(snmp_ex2_manager).
-export([start_link/1,agent/2,sync_get_next/2,sync_get/2,stop/0,oid_to_name/1]).
start_link([{mibs,[]}]) -> put(calls,0), {ok,self()}.
agent(test,[]) -> ok.
sync_get_next(test,[_]) ->
    put(calls,get(calls)+1),
    {ok,{noError,0,[{varbind,[1,0],'OCTET STRING',"value",1}]},none}.
sync_get(test,[[sysDescr,0]]) -> sync_get_next(test,[[sysDescr,0]]);
sync_get(test,[_]) ->
    put(calls,get(calls)+1),
    {ok,{noError,0,[{varbind,[1,3,6,1,2,1,1,1],'OCTET STRING',noSuchInstance,1}]},none}.
oid_to_name([1]) -> {ok,sysDescr}.
stop() -> {done,get(calls)}.

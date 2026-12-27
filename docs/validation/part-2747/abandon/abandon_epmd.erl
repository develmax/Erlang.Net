-module(abandon_epmd).
-export([listen_port_please/2,register_node/3,address_please/3,port_please/2]).

listen_port_please(_,_) -> {ok,0}.

register_node(_,Port,inet) ->
    persistent_term:put({?MODULE,port},Port),
    {ok,1}.

address_please(Name,"127.0.0.1",inet) ->
    case Name =:= os:getenv("TEST_PEER") of
        true ->
            {ok,{127,0,0,1},list_to_integer(os:getenv("TEST_PORT")),6};
        false -> {error,nxdomain}
    end;
address_please(_,_,_) -> {error,nxdomain}.

port_please(Name,{127,0,0,1}) ->
    {ok,_,Port,Version} = address_please(Name,"127.0.0.1",inet),
    {port,Port,Version}.

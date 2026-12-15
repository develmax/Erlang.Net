{module, packet_fields}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{open,3},{pick,4},{write,3}]}.

{attributes, []}.

{labels, 20}.


{function, write, 3, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2359/packet_fields.erl",4}]}.
    {func_info,{atom,packet_fields},{atom,write},3}.
  {label,2}.
    {test,is_tagged_tuple,{f,1},[{x,0},3,{atom,packet}]}.
    {get_tuple_element,{x,0},1,{x,3}}.
    {test,is_eq_exact,{f,3},[{x,3},{atom,ready}]}.
    {line,[{location,"artifacts/beam-local/part-2359/packet_fields.erl",5}]}.
    {bs_create_bin,{f,0},
                   0,3,8,
                   {x,1},
                   {list,[{atom,string},
                          0,8,nil,
                          {string,<<"*">>},
                          {integer,1},
                          {atom,integer},
                          2,1,nil,
                          {x,1},
                          {integer,16},
                          {atom,integer},
                          3,1,nil,
                          {x,2},
                          {integer,32}]}}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {call_only,2,{f,15}}. % send/2
  {label,3}.
    {move,{literal,{error,closed}},{x,0}}.
    return.


{function, pick, 4, 5}.
  {label,4}.
    {line,[{location,"artifacts/beam-local/part-2359/packet_fields.erl",7}]}.
    {func_info,{atom,packet_fields},{atom,pick},4}.
  {label,5}.
    {test,is_tagged_tuple,{f,4},[{x,0},3,{atom,packet}]}.
    {get_tuple_element,{x,0},1,{x,4}}.
    {test,is_eq_exact,{f,10},[{x,4},{atom,ready}]}.
    {line,[{location,"artifacts/beam-local/part-2359/packet_fields.erl",8}]}.
    {bs_create_bin,{f,0},
                   0,4,8,
                   {x,1},
                   {list,[{atom,string},
                          0,8,nil,
                          {string,<<"\t">>},
                          {integer,1},
                          {atom,integer},
                          2,1,nil,
                          {x,1},
                          {integer,16},
                          {atom,integer},
                          3,1,nil,
                          {x,2},
                          {integer,16}]}}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {select_val,{x,3},
                {f,9},
                {list,[{atom,large},
                       {f,8},
                       {atom,medium},
                       {f,7},
                       {atom,small},
                       {f,6}]}}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2359/packet_fields.erl",10}]}.
    {bs_create_bin,{f,0},
                   0,2,8,
                   {x,1},
                   {list,[{atom,append},
                          1,8,nil,
                          {tr,{x,1},{t_bitstring,8,false}},
                          {atom,all},
                          {atom,string},
                          0,8,nil,
                          {string,<<0,1>>},
                          {integer,2}]}}.
    {call_only,2,{f,15}}. % send/2
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2359/packet_fields.erl",12}]}.
    {bs_create_bin,{f,0},
                   0,2,8,
                   {x,1},
                   {list,[{atom,append},
                          1,8,nil,
                          {tr,{x,1},{t_bitstring,8,false}},
                          {atom,all},
                          {atom,string},
                          0,8,nil,
                          {string,<<0,3>>},
                          {integer,2}]}}.
    {call_only,2,{f,15}}. % send/2
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2359/packet_fields.erl",11}]}.
    {bs_create_bin,{f,0},
                   0,2,8,
                   {x,1},
                   {list,[{atom,append},
                          1,8,nil,
                          {tr,{x,1},{t_bitstring,8,false}},
                          {atom,all},
                          {atom,string},
                          0,8,nil,
                          {string,<<0,2>>},
                          {integer,2}]}}.
    {call_only,2,{f,15}}. % send/2
  {label,9}.
    {move,{atom,unknown},{x,0}}.
    return.
  {label,10}.
    {move,{literal,{error,closed}},{x,0}}.
    return.


{function, open, 3, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2359/packet_fields.erl",16}]}.
    {func_info,{atom,packet_fields},{atom,open},3}.
  {label,12}.
    {test,is_tagged_tuple,{f,13},[{x,0},3,{atom,packet}]}.
    {get_tuple_element,{x,0},1,{x,3}}.
    {test,is_eq_exact,{f,13},[{x,3},{atom,ready}]}.
    {bs_create_bin,{f,0},
                   0,3,8,
                   {x,1},
                   {list,[{atom,string},
                          0,8,nil,
                          {string,<<"*">>},
                          {integer,1},
                          {atom,integer},
                          2,1,nil,
                          {x,1},
                          {integer,16},
                          {atom,integer},
                          3,1,nil,
                          {x,2},
                          {integer,32}]}}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {call_only,2,{f,15}}. % send/2
  {label,13}.
    {move,{atom,unknown},{x,0}}.
    return.


{function, send, 2, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2359/packet_fields.erl",18}]}.
    {func_info,{atom,packet_fields},{atom,send},2}.
  {label,15}.
    {'%',{var_info,{x,1},[{type,{t_bitstring,8,false}}]}}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, module_info, 0, 17}.
  {label,16}.
    {line,[]}.
    {func_info,{atom,packet_fields},{atom,module_info},0}.
  {label,17}.
    {move,{atom,packet_fields},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 19}.
  {label,18}.
    {line,[]}.
    {func_info,{atom,packet_fields},{atom,module_info},1}.
  {label,19}.
    {move,{x,0},{x,1}}.
    {move,{atom,packet_fields},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.

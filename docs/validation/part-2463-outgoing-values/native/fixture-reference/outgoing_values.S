{module, outgoing_values}.  %% version = 0

{exports, [{collect,5},
           {decode,3},
           {forward,2},
           {module_info,0},
           {module_info,1},
           {run,4},
           {setup,1},
           {unknown,2}]}.

{attributes, []}.

{labels, 30}.


{function, run, 4, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2463/next-probe/outgoing_values.erl",
                     5}]}.
    {func_info,{atom,outgoing_values},{atom,run},4}.
  {label,2}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},4}.
    {make_fun3,{f,4},0,0,{x,4},{list,[]}}.
    {'%',{var_info,{x,4},[{fun_type,{t_atom,[ready]}}]}}.
    {swap,{x,3},{x,4}}.
    {swap,{x,2},{x,3}}.
    {call_ext_only,5,{extfunc,outgoing_values,collect,5}}.


{function, result, 0, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2463/next-probe/outgoing_values.erl",
                     6}]}.
    {func_info,{atom,outgoing_values},{atom,result},0}.
  {label,4}.
    {move,{atom,ready},{x,0}}.
    return.


{function, setup, 1, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2463/next-probe/outgoing_values.erl",
                     7}]}.
    {func_info,{atom,outgoing_values},{atom,setup},1}.
  {label,6}.
    {test_heap,5,1}.
    {bif,self,{f,0},[],{x,1}}.
    {put_tuple2,{x,1},
                {list,[{atom,opts},{x,1},{literal,[start]},{integer,3}]}}.
    {call_only,2,{f,8}}. % deliver/2


{function, deliver, 2, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2463/next-probe/outgoing_values.erl",
                     8}]}.
    {func_info,{atom,outgoing_values},{atom,deliver},2}.
  {label,8}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,4,true,
                                   #{1 => {t_atom,[opts]},
                                     2 => pid,
                                     3 => {t_cons,{t_atom,[start]},nil},
                                     4 => {t_integer,{3,3}}}}}]}}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, forward, 2, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2463/next-probe/outgoing_values.erl",
                     9}]}.
    {func_info,{atom,outgoing_values},{atom,forward},2}.
  {label,10}.
    {test_heap,6,2}.
    {put_tuple2,{x,1},
                {list,[{atom,item},
                       {atom,undefined},
                       {x,1},
                       {x,0},
                       {atom,undefined}]}}.
    {call_only,2,{f,12}}. % send_fields/2


{function, send_fields, 2, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2463/next-probe/outgoing_values.erl",
                     10}]}.
    {func_info,{atom,outgoing_values},{atom,send_fields},2}.
  {label,12}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,5,true,
                                   #{1 => {t_atom,[item]},
                                     2 => {t_atom,[undefined]},
                                     5 => {t_atom,[undefined]}}}}]}}.
    {get_tuple_element,{x,1},2,{x,2}}.
    {get_tuple_element,{x,1},3,{x,3}}.
    {swap,{x,3},{x,2}}.
    {swap,{x,1},{x,3}}.
    {call_only,4,{f,21}}. % assemble/4


{function, decode, 3, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2463/next-probe/outgoing_values.erl",
                     11}]}.
    {func_info,{atom,outgoing_values},{atom,decode},3}.
  {label,14}.
    {test_heap,6,3}.
    {put_tuple2,{x,1},{list,[{atom,item},{x,1},{x,0},{x,2},{x,1}]}}.
    {call_only,3,{f,16}}. % unpack/3


{function, unpack, 3, 16}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2463/next-probe/outgoing_values.erl",
                     12}]}.
    {func_info,{atom,outgoing_values},{atom,unpack},3}.
  {label,16}.
    {'%',{var_info,{x,1},[{type,{t_tuple,5,true,#{1 => {t_atom,[item]}}}}]}}.
    {get_tuple_element,{x,1},2,{x,3}}.
    {get_tuple_element,{x,1},3,{x,4}}.
    {get_tuple_element,{x,1},4,{x,1}}.
    {call_only,5,{f,23}}. % assemble/5


{function, unknown, 2, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2463/next-probe/outgoing_values.erl",
                     13}]}.
    {func_info,{atom,outgoing_values},{atom,unknown},2}.
  {label,18}.
    {test,is_tagged_tuple,{f,19},[{x,1},5,{atom,item}]}.
    {get_tuple_element,{x,1},2,{x,2}}.
    {get_tuple_element,{x,1},3,{x,3}}.
    {swap,{x,3},{x,2}}.
    {swap,{x,1},{x,3}}.
    {call_only,4,{f,21}}. % assemble/4
  {label,19}.
    {badmatch,{x,1}}.


{function, assemble, 4, 21}.
  {label,20}.
    {line,[{location,"artifacts/beam-local/part-2463/next-probe/outgoing_values.erl",
                     14}]}.
    {func_info,{atom,outgoing_values},{atom,assemble},4}.
  {label,21}.
    {'%',{var_info,{x,3},[{type,{t_tuple,5,true,#{1 => {t_atom,[item]}}}}]}}.
    {test_heap,5,4}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2},{x,3}]}}.
    return.


{function, assemble, 5, 23}.
  {label,22}.
    {line,[{location,"artifacts/beam-local/part-2463/next-probe/outgoing_values.erl",
                     15}]}.
    {func_info,{atom,outgoing_values},{atom,assemble},5}.
  {label,23}.
    {test_heap,6,5}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2},{x,3},{x,4}]}}.
    return.


{function, collect, 5, 25}.
  {label,24}.
    {line,[{location,"artifacts/beam-local/part-2463/next-probe/outgoing_values.erl",
                     16}]}.
    {func_info,{atom,outgoing_values},{atom,collect},5}.
  {label,25}.
    {allocate,4,5}.
    {move,{x,4},{y,0}}.
    {move,{x,3},{y,1}}.
    {move,{x,1},{y,2}}.
    {move,{x,0},{y,3}}.
    {move,{x,2},{x,0}}.
    {call_fun,0}.
    {test_heap,6,1}.
    {put_tuple2,{x,0},{list,[{y,3},{y,2},{x,0},{y,1},{y,0}]}}.
    {deallocate,4}.
    return.


{function, module_info, 0, 27}.
  {label,26}.
    {line,[]}.
    {func_info,{atom,outgoing_values},{atom,module_info},0}.
  {label,27}.
    {move,{atom,outgoing_values},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 29}.
  {label,28}.
    {line,[]}.
    {func_info,{atom,outgoing_values},{atom,module_info},1}.
  {label,29}.
    {move,{x,0},{x,1}}.
    {move,{atom,outgoing_values},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.

{module, column_cases}.  %% version = 0

{exports, [{begin_call,1},
           {module_info,0},
           {module_info,1},
           {open,1},
           {route,5},
           {show,1}]}.

{attributes, []}.

{labels, 32}.


{function, route, 5, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2355/column_cases.erl",4}]}.
    {func_info,{atom,column_cases},{atom,route},5}.
  {label,2}.
    {test,is_eq_exact,{f,4},[{x,1},{atom,raw}]}.
    {test,is_eq_exact,{f,3},[{x,2},{atom,short}]}.
    {allocate,0,4}.
    {move,{x,3},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2355/column_cases.erl",5}]}.
    {call,1,{f,8}}. % id/1
    {'%',{var_info,{x,0},[{type,{t_integer,{0,134217727}}}]}}.
    {call,1,{f,6}}. % wrap/1
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_atom,[wrapped]},
                                     2 => {t_integer,{0,134217727}}}}}]}}.
    {test_heap,2,1}.
    {put_list,{x,0},nil,{x,1}}.
    {move,{literal,"~p"},{x,0}}.
    {call_ext_last,2,{extfunc,io_lib,format,2},0}.
  {label,3}.
    {allocate,2,5}.
    {move,{x,4},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,3},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2355/column_cases.erl",7}]}.
    {call,1,{f,8}}. % id/1
    {'%',{var_info,{x,0},[{type,{t_integer,{0,134217727}}}]}}.
    {test_heap,6,1}.
    {put_list,{y,0},nil,{x,1}}.
    {put_list,{y,1},{x,1},{x,1}}.
    {put_list,{x,0},{x,1},{x,1}}.
    {move,{literal,"~p~p~p"},{x,0}}.
    {call_ext_last,2,{extfunc,io_lib,format,2},2}.
  {label,4}.
    {allocate,2,5}.
    {move,{x,4},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,3},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2355/column_cases.erl",9}]}.
    {call,1,{f,8}}. % id/1
    {'%',{var_info,{x,0},[{type,{t_integer,{0,134217727}}}]}}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,1}}.
    {trim,2,0}.
    {call,3,{f,10}}. % wrapper/3
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_integer,{0,134217727}}}}}]}}.
    {test_heap,2,1}.
    {put_list,{x,0},nil,{x,1}}.
    {move,{literal,"~p"},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2355/column_cases.erl",10}]}.
    {call_ext_last,2,{extfunc,io_lib,format,2},0}.


{function, wrap, 1, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2355/column_cases.erl",11}]}.
    {func_info,{atom,column_cases},{atom,wrap},1}.
  {label,6}.
    {'%',{var_info,{x,0},[{type,{t_integer,{0,134217727}}}]}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,wrapped},{x,0}]}}.
    return.


{function, id, 1, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2355/column_cases.erl",12}]}.
    {func_info,{atom,column_cases},{atom,id},1}.
  {label,8}.
    {call_ext_only,1,{extfunc,erlang,phash2,1}}.


{function, wrapper, 3, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2355/column_cases.erl",13}]}.
    {func_info,{atom,column_cases},{atom,wrapper},3}.
  {label,10}.
    {'%',{var_info,{x,0},[{type,{t_integer,{0,134217727}}}]}}.
    {test_heap,4,3}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    return.


{function, begin_call, 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2355/column_cases.erl",14}]}.
    {func_info,{atom,column_cases},{atom,begin_call},1}.
  {label,12}.
    {test,is_tagged_tuple,{f,11},[{x,0},3,{atom,pair}]}.
    {call_only,1,{f,14}}. % show_inner/1


{function, show_inner, 1, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2355/column_cases.erl",15}]}.
    {func_info,{atom,column_cases},{atom,show_inner},1}.
  {label,14}.
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{1 => {t_atom,[pair]}}}}]}}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {test,is_eq_exact,{f,16},[{x,1},{atom,none}]}.
    {test,is_tagged_tuple,{f,15},[{x,0},2,{atom,none}]}.
    {move,nil,{x,1}}.
    {move,{literal,"empty"},{x,0}}.
    {call_ext_only,2,{extfunc,io_lib,format,2}}.
  {label,15}.
    {test_heap,2,1}.
    {put_list,{x,0},nil,{x,1}}.
    {move,{literal,"~p"},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2355/column_cases.erl",16}]}.
    {call_ext_only,2,{extfunc,io_lib,format,2}}.
  {label,16}.
    {test,is_tagged_tuple,{f,17},[{x,0},2,{atom,none}]}.
    {test_heap,2,2}.
    {put_list,{x,1},nil,{x,1}}.
    {move,{literal,"~p"},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2355/column_cases.erl",17}]}.
    {call_ext_only,2,{extfunc,io_lib,format,2}}.
  {label,17}.
    {test_heap,4,2}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{x,1},{x,0},{x,1}}.
    {move,{literal,"~p~p"},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2355/column_cases.erl",18}]}.
    {call_ext_only,2,{extfunc,io_lib,format,2}}.


{function, show, 1, 19}.
  {label,18}.
    {line,[{location,"artifacts/beam-local/part-2355/column_cases.erl",19}]}.
    {func_info,{atom,column_cases},{atom,show},1}.
  {label,19}.
    {test,is_tagged_tuple,{f,18},[{x,0},3,{atom,pair}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {test,is_eq_exact,{f,21},[{x,1},{atom,none}]}.
    {test,is_tagged_tuple,{f,20},[{x,0},2,{atom,none}]}.
    {move,nil,{x,1}}.
    {move,{literal,"empty"},{x,0}}.
    {call_ext_only,2,{extfunc,io_lib,format,2}}.
  {label,20}.
    {test_heap,2,1}.
    {put_list,{x,0},nil,{x,1}}.
    {move,{literal,"~p"},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2355/column_cases.erl",20}]}.
    {call_ext_only,2,{extfunc,io_lib,format,2}}.
  {label,21}.
    {test,is_tagged_tuple,{f,22},[{x,0},2,{atom,none}]}.
    {test_heap,2,2}.
    {put_list,{x,1},nil,{x,1}}.
    {move,{literal,"~p"},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2355/column_cases.erl",21}]}.
    {call_ext_only,2,{extfunc,io_lib,format,2}}.
  {label,22}.
    {test_heap,4,2}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{x,1},{x,0},{x,1}}.
    {move,{literal,"~p~p"},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2355/column_cases.erl",22}]}.
    {call_ext_only,2,{extfunc,io_lib,format,2}}.


{function, open, 1, 24}.
  {label,23}.
    {line,[{location,"artifacts/beam-local/part-2355/column_cases.erl",23}]}.
    {func_info,{atom,column_cases},{atom,open},1}.
  {label,24}.
    {test,is_tagged_tuple,{f,27},[{x,0},3,{atom,pair}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {test,is_eq_exact,{f,26},[{x,1},{atom,none}]}.
    {test,is_tagged_tuple,{f,25},[{x,0},2,{atom,none}]}.
    {move,{atom,empty},{x,0}}.
    return.
  {label,25}.
    return.
  {label,26}.
    {test,is_tagged_tuple,{f,27},[{x,0},2,{atom,none}]}.
    {move,{x,1},{x,0}}.
    return.
  {label,27}.
    {move,{atom,other},{x,0}}.
    return.


{function, module_info, 0, 29}.
  {label,28}.
    {line,[]}.
    {func_info,{atom,column_cases},{atom,module_info},0}.
  {label,29}.
    {move,{atom,column_cases},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 31}.
  {label,30}.
    {line,[]}.
    {func_info,{atom,column_cases},{atom,module_info},1}.
  {label,31}.
    {move,{x,0},{x,1}}.
    {move,{atom,column_cases},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.

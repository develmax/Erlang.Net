{module, live_cells}.  %% version = 0

{exports, [{both,1},
           {early,1},
           {module_info,0},
           {module_info,1},
           {pairs,1},
           {walk,1}]}.

{attributes, []}.

{labels, 24}.


{function, walk, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2352/live_cells.erl",3}]}.
    {func_info,{atom,live_cells},{atom,walk},1}.
  {label,2}.
    {allocate,0,1}.
    {line,[{location,"artifacts/beam-local/part-2352/live_cells.erl",4}]}.
    {call,1,{f,21}}. % '-walk/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},[{type,nil}]}}.
    {move,{atom,ok},{x,0}}.
    {deallocate,0}.
    return.


{function, early, 1, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2352/live_cells.erl",6}]}.
    {func_info,{atom,live_cells},{atom,early},1}.
  {label,4}.
    {allocate,0,1}.
    {line,[{location,"artifacts/beam-local/part-2352/live_cells.erl",7}]}.
    {call,1,{f,17}}. % '-early/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},[{type,nil}]}}.
    {move,{atom,ok},{x,0}}.
    {deallocate,0}.
    return.


{function, both, 1, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2352/live_cells.erl",9}]}.
    {func_info,{atom,live_cells},{atom,both},1}.
  {label,6}.
    {test,is_nonempty_list,{f,7},[{x,0}]}.
    {allocate_heap,2,3,1}.
    {get_list,{x,0},{y,1},{y,0}}.
    {put_tuple2,{x,0},{list,[{y,1},{y,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2352/live_cells.erl",10}]}.
    {call_ext,1,{extfunc,erlang,display,1}}.
    {move,{y,1},{x,0}}.
    {move,{y,0},{y,1}}.
    {trim,1,1}.
    {line,[{location,"artifacts/beam-local/part-2352/live_cells.erl",11}]}.
    {call_ext,1,{extfunc,erlang,display,1}}.
    {move,{y,0},{x,0}}.
    {call_last,1,{f,6},1}. % both/1
  {label,7}.
    {test,is_nil,{f,5},[{x,0}]}.
    {move,{atom,ok},{x,0}}.
    return.


{function, pairs, 1, 9}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2352/live_cells.erl",14}]}.
    {func_info,{atom,live_cells},{atom,pairs},1}.
  {label,9}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {move,{x,0},{x,1}}.
    {make_fun3,{f,15},0,0,{x,0},{list,[]}}.
    {line,[{location,"artifacts/beam-local/part-2352/live_cells.erl",15}]}.
    {call_ext_only,2,{extfunc,lists,foreach,2}}.


{function, module_info, 0, 11}.
  {label,10}.
    {line,[]}.
    {func_info,{atom,live_cells},{atom,module_info},0}.
  {label,11}.
    {move,{atom,live_cells},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 13}.
  {label,12}.
    {line,[]}.
    {func_info,{atom,live_cells},{atom,module_info},1}.
  {label,13}.
    {move,{x,0},{x,1}}.
    {move,{atom,live_cells},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-pairs/1-fun-0-', 1, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2352/live_cells.erl",15}]}.
    {func_info,{atom,live_cells},{atom,'-pairs/1-fun-0-'},1}.
  {label,15}.
    {test,is_tuple,{f,14},[{x,0}]}.
    {test,test_arity,{f,14},[{x,0},2]}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {get_tuple_element,{x,0},0,{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2352/live_cells.erl",16}]}.
    {call_ext,1,{extfunc,erlang,atom_to_list,1}}.
    {move,{literal,": "},{x,1}}.
    {call_ext,2,{extfunc,erlang,'++',2}}.
    {test_heap,4,1}.
    {put_list,{integer,32},{x,0},{x,0}}.
    {put_list,{integer,32},{x,0},{x,1}}.
    {move,{atom,stdout},{x,0}}.
    {call_ext,2,{extfunc,erlang,display_string,2}}.
    {get_tuple_element,{y,0},1,{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2352/live_cells.erl",17}]}.
    {call_ext_last,1,{extfunc,erlang,display,1},1}.


{function, '-early/1-lc$^0/1-0-', 1, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2352/live_cells.erl",7}]}.
    {func_info,{atom,live_cells},{atom,'-early/1-lc$^0/1-0-'},1}.
  {label,17}.
    {test,is_nonempty_list,{f,18},[{x,0}]}.
    {allocate,1,1}.
    {get_list,{x,0},{x,0},{y,0}}.
    {call_ext,1,{extfunc,erlang,display,1}}.
    {move,{atom,done},{x,0}}.
    {call_ext,1,{extfunc,erlang,display,1}}.
    {move,{y,0},{x,0}}.
    {call_last,1,{f,17},1}. % '-early/1-lc$^0/1-0-'/1
  {label,18}.
    {test,is_nil,{f,19},[{x,0}]}.
    return.
  {label,19}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-walk/1-lc$^0/1-0-', 1, 21}.
  {label,20}.
    {line,[{location,"artifacts/beam-local/part-2352/live_cells.erl",4}]}.
    {func_info,{atom,live_cells},{atom,'-walk/1-lc$^0/1-0-'},1}.
  {label,21}.
    {test,is_nonempty_list,{f,22},[{x,0}]}.
    {allocate,2,1}.
    {get_list,{x,0},{y,1},{y,0}}.
    {move,{atom,enter},{x,0}}.
    {call_ext,1,{extfunc,erlang,display,1}}.
    {move,{y,1},{x,0}}.
    {move,{y,0},{y,1}}.
    {trim,1,1}.
    {call_ext,1,{extfunc,erlang,display,1}}.
    {move,{y,0},{x,0}}.
    {call_last,1,{f,21},1}. % '-walk/1-lc$^0/1-0-'/1
  {label,22}.
    {test,is_nil,{f,23},[{x,0}]}.
    return.
  {label,23}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.

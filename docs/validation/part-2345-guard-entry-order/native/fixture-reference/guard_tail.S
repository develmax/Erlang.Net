{module, guard_tail}.  %% version = 0

{exports, [{copy,3},
           {entries,0},
           {fallible,0},
           {module_info,0},
           {module_info,1},
           {pack,3},
           {unchecked,1}]}.

{attributes, []}.

{labels, 20}.


{function, entries, 0, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2345/guard_tail.erl",4}]}.
    {func_info,{atom,guard_tail},{atom,entries},0}.
  {label,2}.
    {allocate,0,0}.
    {call_ext,0,{extfunc,erlang,processes,0}}.
    {bif,self,{f,0},[],{x,1}}.
    {move,{integer,0},{x,2}}.
    {call_last,3,{f,4},0}. % count/3


{function, count, 3, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2345/guard_tail.erl",6}]}.
    {func_info,{atom,guard_tail},{atom,count},3}.
  {label,4}.
    {'%',{var_info,{x,1},[{type,pid}]}}.
    {'%',{var_info,{x,2},[{type,{t_integer,{0,0}}}]}}.
    {allocate,0,2}.
    {swap,{x,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2345/guard_tail.erl",7}]}.
    {call_ext,2,{extfunc,lists,member,2}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{x,0},{integer,0}]}}.
    {deallocate,0}.
    return.


{function, fallible, 0, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2345/guard_tail.erl",8}]}.
    {func_info,{atom,guard_tail},{atom,fallible},0}.
  {label,6}.
    {allocate,0,0}.
    {call_ext,0,{extfunc,erlang,processes,0}}.
    {line,[{location,"artifacts/beam-local/part-2345/guard_tail.erl",9}]}.
    {bif,hd,{f,0},[{x,0}],{x,0}}.
    {deallocate,0}.
    return.


{function, copy, 3, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2345/guard_tail.erl",10}]}.
    {func_info,{atom,guard_tail},{atom,copy},3}.
  {label,8}.
    {test,is_tagged_tuple,{f,7},[{x,0},3,{atom,fd}]}.
    {get_tuple_element,{x,0},1,{x,3}}.
    {test,is_eq_exact,{f,7},[{x,3},{atom,m}]}.
    {test,is_tagged_tuple,{f,7},[{x,1},3,{atom,fd}]}.
    {get_tuple_element,{x,1},1,{x,3}}.
    {test,is_eq_exact,{f,7},[{x,3},{atom,m}]}.
    {test,is_integer,{f,9},[{x,2}]}.
    {test,is_ge,{f,10},[{integer,-1},{tr,{x,2},{t_integer,any}}]}.
  {label,9}.
    {test,is_atom,{f,7},[{x,2}]}.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2345/guard_tail.erl",11}]}.
    {call_ext_only,3,{extfunc,guard_tail,pack,3}}.


{function, pack, 3, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2345/guard_tail.erl",12}]}.
    {func_info,{atom,guard_tail},{atom,pack},3}.
  {label,12}.
    {test_heap,6,3}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    {put_list,{x,0},nil,{x,0}}.
    return.


{function, unchecked, 1, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2345/guard_tail.erl",13}]}.
    {func_info,{atom,guard_tail},{atom,unchecked},1}.
  {label,14}.
    {test,is_lt,{f,15},[{x,0},{integer,0}]}.
    {move,{atom,negative},{x,0}}.
    return.
  {label,15}.
    {move,{atom,other},{x,0}}.
    return.


{function, module_info, 0, 17}.
  {label,16}.
    {line,[]}.
    {func_info,{atom,guard_tail},{atom,module_info},0}.
  {label,17}.
    {move,{atom,guard_tail},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 19}.
  {label,18}.
    {line,[]}.
    {func_info,{atom,guard_tail},{atom,module_info},1}.
  {label,19}.
    {move,{x,0},{x,1}}.
    {move,{atom,guard_tail},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.

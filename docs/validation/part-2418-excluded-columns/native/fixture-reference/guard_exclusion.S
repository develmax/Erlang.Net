{module, guard_exclusion}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,5}]}.

{attributes, []}.

{labels, 22}.


{function, run, 5, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2418/next-probe/guard_exclusion.erl",
                     4}]}.
    {func_info,{atom,guard_exclusion},{atom,run},5}.
  {label,2}.
    {test,is_tagged_tuple,{f,1},[{x,1},3,{atom,r}]}.
    {call_only,5,{f,4}}. % route/5


{function, route, 5, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2418/next-probe/guard_exclusion.erl",
                     5}]}.
    {func_info,{atom,guard_exclusion},{atom,route},5}.
  {label,4}.
    {'%',{var_info,{x,1},[{type,{t_tuple,3,true,#{1 => {t_atom,[r]}}}}]}}.
    {allocate,5,5}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {move,{x,2},{y,2}}.
    {move,{x,1},{y,3}}.
    {move,{x,0},{y,4}}.
    {move,{x,4},{x,2}}.
    {move,{x,1},{x,0}}.
    {move,{x,3},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2418/next-probe/guard_exclusion.erl",
                     7}]}.
    {call,3,{f,8}}. % get/3
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{2 => {t_atom,[brief,none]},
                                     3 => {t_atom,[field,other]}}}}]}}.
    {get_tuple_element,{x,0},0,{y,1}}.
    {get_tuple_element,{x,0},2,{y,0}}.
    {select_val,{y,1},{f,6},{list,[{atom,empty},{f,5},{atom,skip},{f,5}]}}.
  {label,5}.
    {move,{atom,ok},{x,0}}.
    {deallocate,5}.
    return.
  {label,6}.
    {get_tuple_element,{y,3},2,{x,0}}.
    {move,{y,4},{x,3}}.
    {move,{atom,verbose},{x,2}}.
    {move,{atom,extra},{x,4}}.
    {move,{y,1},{x,1}}.
    {init_yregs,{list,[{y,4}]}}.
    {line,[{location,"artifacts/beam-local/part-2418/next-probe/guard_exclusion.erl",
                     11}]}.
    {call,5,{f,11}}. % head/5
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,5,true,
                                   #{3 => {t_atom,[verbose]},
                                     5 => {t_atom,[extra]}}}}]}}.
    {move,{y,1},{x,1}}.
    {move,{x,0},{y,4}}.
    {move,{y,3},{x,2}}.
    {move,{x,1},{x,0}}.
    {move,{atom,verbose},{x,1}}.
    {init_yregs,{list,[{y,3}]}}.
    {call,3,{f,13}}. % title/3
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,3,true,
                     #{2 => {t_atom,[verbose]},
                       3 => {t_tuple,3,true,#{1 => {t_atom,[r]}}}}}}]}}.
    {move,{y,1},{x,2}}.
    {move,{x,0},{y,3}}.
    {move,{y,2},{x,1}}.
    {move,{y,0},{y,2}}.
    {trim,2,3}.
    {move,{x,2},{x,0}}.
    {call,2,{f,15}}. % term/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {test_heap,6,1}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{y,1},{x,0},{x,0}}.
    {put_list,{y,2},{x,0},{x,2}}.
    {move,{literal,"~p ~p ~p"},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,3,{f,17},3}. % pack/3


{function, get, 3, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2418/next-probe/guard_exclusion.erl",
                     13}]}.
    {func_info,{atom,guard_exclusion},{atom,get},3}.
  {label,8}.
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{1 => {t_atom,[r]}}}}]}}.
    {allocate,1,3}.
    {move,{x,1},{y,0}}.
    {move,{x,1},{x,0}}.
    {move,{x,2},{x,1}}.
    {call_ext,2,{extfunc,lists,member,2}}.
    {test,is_eq_exact,{f,9},[{x,0},{atom,true}]}.
    {test_heap,4,0}.
    {put_tuple2,{x,0},{list,[{y,0},{atom,brief},{atom,field}]}}.
    {deallocate,1}.
    return.
  {label,9}.
    {move,{literal,{empty,none,other}},{x,0}}.
    {deallocate,1}.
    return.


{function, head, 5, 11}.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2418/next-probe/guard_exclusion.erl",
                     14}]}.
    {func_info,{atom,guard_exclusion},{atom,head},5}.
  {label,11}.
    {'%',{var_info,{x,2},[{type,{t_atom,[verbose]}}]}}.
    {'%',{var_info,{x,4},[{type,{t_atom,[extra]}}]}}.
    {test_heap,6,4}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{atom,verbose},{x,3},{atom,extra}]}}.
    return.


{function, title, 3, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2418/next-probe/guard_exclusion.erl",
                     15}]}.
    {func_info,{atom,guard_exclusion},{atom,title},3}.
  {label,13}.
    {'%',{var_info,{x,1},[{type,{t_atom,[verbose]}}]}}.
    {'%',{var_info,{x,2},[{type,{t_tuple,3,true,#{1 => {t_atom,[r]}}}}]}}.
    {test_heap,4,3}.
    {put_tuple2,{x,0},{list,[{x,0},{atom,verbose},{x,2}]}}.
    return.


{function, term, 2, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2418/next-probe/guard_exclusion.erl",
                     16}]}.
    {func_info,{atom,guard_exclusion},{atom,term},2}.
  {label,15}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, pack, 3, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2418/next-probe/guard_exclusion.erl",
                     17}]}.
    {func_info,{atom,guard_exclusion},{atom,pack},3}.
  {label,17}.
    {'%',{var_info,{x,0},[{type,{t_atom,[field,other]}}]}}.
    {'%',{var_info,{x,1},[{type,{t_cons,{t_integer,{32,126}},nil}}]}}.
    {'%',{var_info,{x,2},[{type,{t_cons,{t_tuple,2,false,#{}},nil}}]}}.
    {test_heap,4,3}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    return.


{function, module_info, 0, 19}.
  {label,18}.
    {line,[]}.
    {func_info,{atom,guard_exclusion},{atom,module_info},0}.
  {label,19}.
    {move,{atom,guard_exclusion},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 21}.
  {label,20}.
    {line,[]}.
    {func_info,{atom,guard_exclusion},{atom,module_info},1}.
  {label,21}.
    {move,{x,0},{x,1}}.
    {move,{atom,guard_exclusion},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.

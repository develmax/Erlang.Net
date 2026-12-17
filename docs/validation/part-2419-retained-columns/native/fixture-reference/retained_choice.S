{module, retained_choice}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,6}]}.

{attributes, []}.

{labels, 26}.


{function, run, 6, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2419/next-probe/retained_choice.erl",
                     5}]}.
    {func_info,{atom,retained_choice},{atom,run},6}.
  {label,2}.
    {test,is_tagged_tuple,{f,1},[{x,0},3,{atom,entry}]}.
    {test,is_tagged_tuple,{f,1},[{x,2},3,{atom,config}]}.
    {call_only,6,{f,4}}. % handle/6


{function, handle, 6, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2419/next-probe/retained_choice.erl",
                     6}]}.
    {func_info,{atom,retained_choice},{atom,handle},6}.
  {label,4}.
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{1 => {t_atom,[entry]}}}}]}}.
    {'%',{var_info,{x,2},[{type,{t_tuple,3,true,#{1 => {t_atom,[config]}}}}]}}.
    {allocate,8,6}.
    {init_yregs,{list,[{y,0},{y,1},{y,2}]}}.
    {move,{x,5},{y,3}}.
    {move,{x,4},{y,4}}.
    {move,{x,3},{y,5}}.
    {move,{x,2},{y,6}}.
    {move,{x,0},{y,7}}.
    {line,[{location,"artifacts/beam-local/part-2419/next-probe/retained_choice.erl",
                     7}]}.
    {call,3,{f,10}}. % query/3
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{2 => {t_atom,[other,primary]}}}}]}}.
    {get_tuple_element,{x,0},0,{y,2}}.
    {move,{x,0},{y,1}}.
    {test,is_ne_exact,{f,5},[{y,2},{atom,ignore}]}.
    {move,{y,2},{x,1}}.
    {move,{y,4},{x,2}}.
    {init_yregs,{list,[{y,4}]}}.
    {move,{y,5},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2419/next-probe/retained_choice.erl",
                     10}]}.
    {call,3,{f,15}}. % convert/3
    {move,{x,0},{y,4}}.
    {test,is_nil,{f,6},[{x,0}]}.
    {get_tuple_element,{y,7},2,{x,0}}.
    {bif,'=:=',{f,0},[{x,0},{atom,left}],{x,1}}.
    {bif,'=:=',{f,0},[{x,0},{atom,right}],{x,0}}.
    {test,is_eq_exact,{f,5},[{tr,{x,1},{t_atom,[false,true]}},{atom,false}]}.
    {test,is_eq_exact,{f,6},[{tr,{x,0},{t_atom,[false,true]}},{atom,true}]}.
  {label,5}.
    {move,{atom,ok},{x,0}}.
    {deallocate,8}.
    return.
  {label,6}.
    {test,is_eq_exact,{f,7},[{y,2},{atom,key}]}.
    {get_tuple_element,{y,1},1,{x,0}}.
    {test,is_eq_exact,
          {f,7},
          [{tr,{x,0},{t_atom,[other,primary]}},{atom,primary}]}.
    {move,{literal,"first"},{y,0}}.
    {jump,{f,8}}.
  {label,7}.
    {move,{literal,"second"},{y,0}}.
  {label,8}.
    {get_tuple_element,{y,6},2,{y,6}}.
    {move,{y,2},{x,1}}.
    {move,{y,3},{x,3}}.
    {move,{y,6},{x,2}}.
    {move,{y,5},{x,0}}.
    {move,{y,0},{y,5}}.
    {move,{y,1},{y,3}}.
    {trim,2,6}.
    {line,[{location,"artifacts/beam-local/part-2419/next-probe/retained_choice.erl",
                     14}]}.
    {call,4,{f,17}}. % header/4
    {'%',{var_info,{x,0},[{type,{t_tuple,4,true,#{}}}]}}.
    {move,{y,0},{x,3}}.
    {move,{y,4},{x,1}}.
    {move,{y,5},{x,2}}.
    {move,{x,0},{y,5}}.
    {move,{y,1},{y,4}}.
    {trim,2,4}.
    {move,{x,3},{x,0}}.
    {call,3,{f,19}}. % title/3
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,3,true,
                     #{3 => {t_tuple,3,true,#{1 => {t_atom,[entry]}}}}}}]}}.
    {test_heap,6,1}.
    {put_list,{y,0},nil,{x,1}}.
    {put_list,{x,0},{x,1},{x,0}}.
    {put_list,{y,3},{x,0},{x,2}}.
    {get_tuple_element,{y,2},2,{x,0}}.
    {move,{y,1},{x,1}}.
    {call_last,3,{f,21},4}. % pack/3


{function, query, 3, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2419/next-probe/retained_choice.erl",
                     17}]}.
    {func_info,{atom,retained_choice},{atom,query},3}.
  {label,10}.
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{1 => {t_atom,[entry]}}}}]}}.
    {'%',{var_info,{x,2},[{type,{t_tuple,3,true,#{1 => {t_atom,[config]}}}}]}}.
    {get_tuple_element,{x,2},1,{x,0}}.
    {test,is_nonempty_list,{f,12},[{x,0}]}.
    {get_list,{x,0},{x,2},{x,0}}.
    {test,is_nil,{f,11},[{x,0}]}.
    {test_heap,4,3}.
    {put_tuple2,{x,0},{list,[{x,1},{atom,primary},{x,2}]}}.
    return.
  {label,11}.
    {test_heap,4,3}.
    {put_tuple2,{x,0},{list,[{x,1},{atom,other},{x,2}]}}.
    return.
  {label,12}.
    {test,is_nil,{f,13},[{x,0}]}.
    {move,{literal,{ignore,primary,none}},{x,0}}.
    return.
  {label,13}.
    {case_end,{x,0}}.


{function, convert, 3, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2419/next-probe/retained_choice.erl",
                     18}]}.
    {func_info,{atom,retained_choice},{atom,convert},3}.
  {label,15}.
    {move,{x,2},{x,0}}.
    return.


{function, header, 4, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2419/next-probe/retained_choice.erl",
                     19}]}.
    {func_info,{atom,retained_choice},{atom,header},4}.
  {label,17}.
    {test_heap,5,4}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2},{x,3}]}}.
    return.


{function, title, 3, 19}.
  {label,18}.
    {line,[{location,"artifacts/beam-local/part-2419/next-probe/retained_choice.erl",
                     20}]}.
    {func_info,{atom,retained_choice},{atom,title},3}.
  {label,19}.
    {'%',{var_info,{x,2},[{type,{t_tuple,3,true,#{1 => {t_atom,[entry]}}}}]}}.
    {test_heap,4,3}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    return.


{function, pack, 3, 21}.
  {label,20}.
    {line,[{location,"artifacts/beam-local/part-2419/next-probe/retained_choice.erl",
                     21}]}.
    {func_info,{atom,retained_choice},{atom,pack},3}.
  {label,21}.
    {'%',{var_info,{x,1},[{type,{t_cons,{t_integer,{99,116}},nil}}]}}.
    {'%',{var_info,{x,2},[{type,{t_cons,any,nil}}]}}.
    {test_heap,4,3}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    return.


{function, module_info, 0, 23}.
  {label,22}.
    {line,[]}.
    {func_info,{atom,retained_choice},{atom,module_info},0}.
  {label,23}.
    {move,{atom,retained_choice},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 25}.
  {label,24}.
    {line,[]}.
    {func_info,{atom,retained_choice},{atom,module_info},1}.
  {label,25}.
    {move,{x,0},{x,1}}.
    {move,{atom,retained_choice},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.

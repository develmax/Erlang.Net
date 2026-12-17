{module, width_cases}.  %% version = 0

{exports, [{fill,2},{left,2},{module_info,0},{module_info,1},{right,1}]}.

{attributes, []}.

{labels, 24}.


{function, left, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2381/next-probe/width_cases.erl",
                     3}]}.
    {func_info,{atom,width_cases},{atom,left},2}.
  {label,2}.
    {select_val,{x,1},{f,1},{list,[{atom,large},{f,4},{atom,small},{f,3}]}}.
  {label,3}.
    {allocate,0,1}.
    {call_ext,1,{extfunc,erlang,integer_to_list,1}}.
    {move,{x,0},{x,1}}.
    {move,{integer,2},{x,0}}.
    {call_last,2,{f,6},0}. % digits/2
  {label,4}.
    {allocate,0,1}.
    {line,[{location,"artifacts/beam-local/part-2381/next-probe/width_cases.erl",
                     4}]}.
    {call_ext,1,{extfunc,erlang,integer_to_list,1}}.
    {move,{x,0},{x,1}}.
    {move,{integer,3},{x,0}}.
    {call_last,2,{f,6},0}. % digits/2


{function, digits, 2, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2381/next-probe/width_cases.erl",
                     5}]}.
    {func_info,{atom,width_cases},{atom,digits},2}.
  {label,6}.
    {'%',{var_info,{x,0},[{type,{t_integer,{2,3}}}]}}.
    {'%',{var_info,{x,1},[{type,{t_cons,any,nil}}]}}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2381/next-probe/width_cases.erl",
                     6}]}.
    {gc_bif,length,{f,0},2,[{tr,{x,1},{t_cons,any,nil}}],{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2381/next-probe/width_cases.erl",
                     7}]}.
    {gc_bif,'-',
            {f,0},
            2,
            [{tr,{x,0},{t_integer,{2,3}}},
             {tr,{x,1},{t_integer,{1,288230376151711743}}}],
            {x,0}}.
    {move,{integer,42},{x,1}}.
    {call_ext,2,{extfunc,lists,duplicate,2}}.
    {move,{y,0},{x,1}}.
    {call_ext_last,2,{extfunc,erlang,'++',2},1}.


{function, right, 1, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2381/next-probe/width_cases.erl",
                     8}]}.
    {func_info,{atom,width_cases},{atom,right},1}.
  {label,8}.
    {move,{x,0},{x,1}}.
    {move,{integer,43},{x,2}}.
    {move,{integer,5},{x,0}}.
    {call_only,3,{f,10}}. % suffix/3


{function, suffix, 3, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2381/next-probe/width_cases.erl",
                     9}]}.
    {func_info,{atom,width_cases},{atom,suffix},3}.
  {label,10}.
    {'%',{var_info,{x,0},[{type,{t_integer,{5,5}}}]}}.
    {'%',{var_info,{x,2},[{type,{t_integer,{43,43}}}]}}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2381/next-probe/width_cases.erl",
                     10}]}.
    {call_ext,1,{extfunc,string,length,1}}.
    {test,is_lt,{f,11},[{x,0},{integer,5}]}.
    {line,[{location,"artifacts/beam-local/part-2381/next-probe/width_cases.erl",
                     11}]}.
    {gc_bif,'-',{f,0},1,[{integer,5},{tr,{x,0},{t_number,{'-inf',5}}}],{x,0}}.
    {move,{integer,43},{x,1}}.
    {call_ext,2,{extfunc,lists,duplicate,2}}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_ext_last,2,{extfunc,erlang,'++',2},1}.
  {label,11}.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.


{function, fill, 2, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2381/next-probe/width_cases.erl",
                     14}]}.
    {func_info,{atom,width_cases},{atom,fill},2}.
  {label,13}.
    {select_val,{x,1},{f,12},{list,[{atom,large},{f,15},{atom,small},{f,14}]}}.
  {label,14}.
    {move,{integer,3},{x,1}}.
    {call_only,2,{f,17}}. % extend/2
  {label,15}.
    {move,{integer,5},{x,1}}.
    {call_only,2,{f,17}}. % extend/2


{function, extend, 2, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2381/next-probe/width_cases.erl",
                     16}]}.
    {func_info,{atom,width_cases},{atom,extend},2}.
  {label,17}.
    {'%',{var_info,{x,1},[{type,{t_integer,{3,5}}}]}}.
    {test,is_integer,{f,18},[{x,0}]}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2381/next-probe/width_cases.erl",
                     17}]}.
    {call_ext,1,{extfunc,erlang,integer_to_list,1}}.
    {move,{y,0},{x,1}}.
    {call_last,2,{f,17},1}. % extend/2
  {label,18}.
    {gc_bif,length,{f,19},2,[{x,0}],{x,2}}.
    {test,is_eq_exact,
          {f,19},
          [{tr,{x,2},{t_integer,{0,288230376151711743}}},
           {tr,{x,1},{t_integer,{3,5}}}]}.
    return.
  {label,19}.
    {test_heap,2,2}.
    {put_list,{integer,43},{x,0},{x,0}}.
    {call_only,2,{f,17}}. % extend/2


{function, module_info, 0, 21}.
  {label,20}.
    {line,[]}.
    {func_info,{atom,width_cases},{atom,module_info},0}.
  {label,21}.
    {move,{atom,width_cases},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 23}.
  {label,22}.
    {line,[]}.
    {func_info,{atom,width_cases},{atom,module_info},1}.
  {label,23}.
    {move,{x,0},{x,1}}.
    {move,{atom,width_cases},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.

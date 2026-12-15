{module, protected_sources}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{read,1},{reduce,1}]}.

{attributes, []}.

{labels, 28}.


{function, read, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2378/next-probe/protected_sources.erl",
                     3}]}.
    {func_info,{atom,protected_sources},{atom,read},1}.
  {label,2}.
    {test,is_list,{f,3},[{x,0}]}.
    {jump,{f,4}}.
  {label,3}.
    {test,is_binary,{f,1},[{x,0}]}.
  {label,4}.
    {allocate,1,1}.
    {'try',{y,0},{f,5}}.
    {line,[{scope,[3]},
           {location,"artifacts/beam-local/part-2378/next-probe/protected_sources.erl",
                     5}]}.
    {call,1,{f,9}}. % fetch/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,
                     {t_atom,[missing]},
                     none,none,
                     [{{2,{t_atom,[got]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[got]},
                             2 =>
                                 {t_union,none,
                                     {t_list,any,any},
                                     none,none,none,
                                     {t_bitstring,8,false}}}}}],
                     none,none}}]}}.
    {test,is_tuple,
        {f,7},
        [{tr,{x,0},
             {t_union,
                 {t_atom,[missing]},
                 none,none,
                 [{{2,{t_atom,[got]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[got]},
                         2 =>
                             {t_union,none,
                                 {t_list,any,any},
                                 none,none,none,
                                 {t_bitstring,8,false}}}}}],
                 none,none}}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {line,[{scope,[3]},
           {location,"artifacts/beam-local/part-2378/next-probe/protected_sources.erl",
                     6}]}.
    {call,1,{f,12}}. % check/1
    {'%',{var_info,{x,0},[{type,{t_atom,[done,rejected]}}]}}.
    {test,is_eq_exact,{f,6},[{tr,{x,0},{t_atom,[done,rejected]}},{atom,done}]}.
    {try_end,{y,0}}.
    {move,{atom,done},{x,0}}.
    {deallocate,1}.
    return.
  {label,5}.
    {try_case,{y,0}}.
    {move,{literal,{ignored,failed}},{x,0}}.
    {deallocate,1}.
    return.
  {label,6}.
    {line,[{scope,[2]},
           {location,"artifacts/beam-local/part-2378/next-probe/protected_sources.erl",
                     6}]}.
    {badmatch,{atom,rejected}}.
  {label,7}.
    {line,[{scope,[2]},
           {location,"artifacts/beam-local/part-2378/next-probe/protected_sources.erl",
                     5}]}.
    {badmatch,{atom,missing}}.


{function, fetch, 1, 9}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2378/next-probe/protected_sources.erl",
                     10}]}.
    {func_info,{atom,protected_sources},{atom,fetch},1}.
  {label,9}.
    {'%',{var_info,{x,0},
                   [{type,{t_union,none,
                                   {t_list,any,any},
                                   none,none,none,
                                   {t_bitstring,8,false}}}]}}.
    {test,is_eq_exact,
          {f,10},
          [{tr,{x,0},
               {t_union,none,
                        {t_list,any,any},
                        none,none,none,
                        {t_bitstring,8,false}}},
           {literal,<<>>}]}.
    {move,{atom,missing},{x,0}}.
    return.
  {label,10}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,got},{x,0}]}}.
    return.


{function, check, 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2378/next-probe/protected_sources.erl",
                     12}]}.
    {func_info,{atom,protected_sources},{atom,check},1}.
  {label,12}.
    {'%',{var_info,{x,0},
                   [{type,{t_union,none,
                                   {t_list,any,any},
                                   none,none,none,
                                   {t_bitstring,8,false}}}]}}.
    {test,is_ne_exact,
          {f,15},
          [{tr,{x,0},
               {t_union,none,
                        {t_list,any,any},
                        none,none,none,
                        {t_bitstring,8,false}}},
           {literal,<<1>>}]}.
    {test,is_nonempty_list,{f,16},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {select_val,{x,1},{f,16},{list,[{integer,1},{f,14},{integer,2},{f,13}]}}.
  {label,13}.
    {test,is_nil,{f,16},[{x,0}]}.
    {move,{atom,rejected},{x,0}}.
    return.
  {label,14}.
    {test,is_nil,{f,16},[{x,0}]}.
  {label,15}.
    {move,{atom,done},{x,0}}.
    return.
  {label,16}.
    {move,{atom,bad},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2378/next-probe/protected_sources.erl",
                     15}]}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, reduce, 1, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2378/next-probe/protected_sources.erl",
                     16}]}.
    {func_info,{atom,protected_sources},{atom,reduce},1}.
  {label,18}.
    {allocate_heap,2,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {init_yregs,{list,[{y,0}]}}.
    {make_fun3,{f,27},0,0,{y,0},{list,[]}}.
    {'%',{var_info,{y,0},[{fun_type,{t_number,any}}]}}.
    {'try',{y,1},{f,19}}.
    {line,[{location,"artifacts/beam-local/part-2378/next-probe/protected_sources.erl",
                     19}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {move,{integer,0},{x,1}}.
    {move,{x,0},{x,2}}.
    {move,{y,0},{x,0}}.
    {init_yregs,{list,[{y,0}]}}.
    {call_ext,3,{extfunc,lists,foldl,3}}.
    {line,[{location,"artifacts/beam-local/part-2378/next-probe/protected_sources.erl",
                     20}]}.
    {call,1,{f,21}}. % wrap/1
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_atom,[sum]},
                                     2 => {t_number,any}}}}]}}.
    {try_end,{y,1}}.
    {deallocate,2}.
    return.
  {label,19}.
    {try_case,{y,1}}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{atom,failed},{x,1}]}}.
    {deallocate,2}.
    return.


{function, wrap, 1, 21}.
  {label,20}.
    {line,[{location,"artifacts/beam-local/part-2378/next-probe/protected_sources.erl",
                     24}]}.
    {func_info,{atom,protected_sources},{atom,wrap},1}.
  {label,21}.
    {'%',{var_info,{x,0},[{type,{t_number,any}}]}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,sum},{x,0}]}}.
    return.


{function, module_info, 0, 23}.
  {label,22}.
    {line,[]}.
    {func_info,{atom,protected_sources},{atom,module_info},0}.
  {label,23}.
    {move,{atom,protected_sources},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 25}.
  {label,24}.
    {line,[]}.
    {func_info,{atom,protected_sources},{atom,module_info},1}.
  {label,25}.
    {move,{x,0},{x,1}}.
    {move,{atom,protected_sources},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-reduce/1-fun-0-', 2, 27}.
  {label,26}.
    {line,[{location,"artifacts/beam-local/part-2378/next-probe/protected_sources.erl",
                     18}]}.
    {func_info,{atom,protected_sources},{atom,'-reduce/1-fun-0-'},2}.
  {label,27}.
    {gc_bif,'+',{f,0},2,[{x,0},{x,1}],{x,0}}.
    return.

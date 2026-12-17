{module, projected_products}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,3}]}.

{attributes, []}.

{labels, 26}.


{function, run, 3, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2460/next-probe/projected_products.erl",
                     3}]}.
    {func_info,{atom,projected_products},{atom,run},3}.
  {label,2}.
    {test,is_tuple,{f,1},[{x,0}]}.
    {select_tuple_arity,{tr,{x,0},{t_tuple,0,false,#{}}},
                        {f,1},
                        {list,[2,{f,11},3,{f,3}]}}.
  {label,3}.
    {get_tuple_element,{x,0},0,{x,3}}.
    {get_tuple_element,{x,0},1,{x,4}}.
    {get_tuple_element,{x,0},2,{x,5}}.
    {select_val,{x,3},
                {f,1},
                {list,[{atom,both},
                       {f,9},
                       {atom,combined},
                       {f,8},
                       {atom,leaf},
                       {f,7},
                       {atom,many},
                       {f,6},
                       {atom,nested},
                       {f,5},
                       {atom,single},
                       {f,4}]}}.
  {label,4}.
    {allocate,0,6}.
    {move,{x,5},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2460/next-probe/projected_products.erl",
                     5}]}.
    {call,3,{f,17}}. % wrap/3
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{}}}]}}.
    {test_heap,5,1}.
    {put_list,{x,0},nil,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,item},{x,0}]}}.
    {deallocate,0}.
    return.
  {label,5}.
    {allocate,0,6}.
    {move,{x,5},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2460/next-probe/projected_products.erl",
                     8}]}.
    {call_ext,1,{extfunc,erlang,integer_to_list,1}}.
    {test_heap,9,1}.
    {put_tuple2,{x,0},{list,[{atom,value},{x,0}]}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,number},{x,0},nil]}}.
    {deallocate,0}.
    return.
  {label,6}.
    {allocate_heap,0,{alloc,[{words,0},{floats,0},{funs,1}]},6}.
    {make_fun3,{f,17},0,0,{x,0},{list,[]}}.
    {'%',{var_info,{x,0},[{fun_type,{t_tuple,3,true,#{}}}]}}.
    {move,{x,2},{x,3}}.
    {move,{x,1},{x,2}}.
    {move,{x,5},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2460/next-probe/projected_products.erl",
                     4}]}.
    {call,4,{f,15}}. % apply_many/4
    {'%',{var_info,{x,0},[{type,{t_list,{t_tuple,3,true,#{}},nil}}]}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,items},{x,0}]}}.
    {deallocate,0}.
    return.
  {label,7}.
    {allocate,0,6}.
    {move,{x,5},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2460/next-probe/projected_products.erl",
                     3}]}.
    {call_ext,1,{extfunc,erlang,atom_to_list,1}}.
    {test_heap,9,1}.
    {put_tuple2,{x,0},{list,[{atom,key},{x,0}]}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,entry},{x,0},nil]}}.
    {deallocate,0}.
    return.
  {label,8}.
    {allocate,3,6}.
    {move,{x,5},{y,0}}.
    {move,{x,2},{y,1}}.
    {move,{x,1},{y,2}}.
    {move,{x,4},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2460/next-probe/projected_products.erl",
                     9}]}.
    {call,3,{f,17}}. % wrap/3
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{}}}]}}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {make_fun3,{f,17},0,0,{x,1},{list,[]}}.
    {'%',{var_info,{x,1},[{fun_type,{t_tuple,3,true,#{}}}]}}.
    {move,{y,0},{x,4}}.
    {move,{y,2},{x,2}}.
    {move,{x,0},{y,2}}.
    {move,{y,1},{x,3}}.
    {move,{x,1},{x,0}}.
    {move,{x,4},{x,1}}.
    {trim,2,1}.
    {call,4,{f,15}}. % apply_many/4
    {'%',{var_info,{x,0},[{type,{t_list,{t_tuple,3,true,#{}},nil}}]}}.
    {test_heap,5,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,combo},{x,0}]}}.
    {deallocate,1}.
    return.
  {label,9}.
    {test,is_tagged_tuple,{f,10},[{x,4},3,{atom,nested}]}.
    {allocate,3,6}.
    {move,{x,5},{y,0}}.
    {move,{x,2},{y,1}}.
    {move,{x,1},{y,2}}.
    {move,{x,4},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2460/next-probe/projected_products.erl",
                     6}]}.
    {call,3,{f,2}}. % run/3
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,3,true,
                     #{1 => {t_atom,[number]},
                       2 =>
                           {t_cons,
                               {t_tuple,2,true,
                                   #{1 => {t_atom,[value]},
                                     2 => {t_cons,any,nil}}},
                               nil},
                       3 => nil}}}]}}.
    {move,{y,0},{x,3}}.
    {move,{y,2},{x,1}}.
    {move,{x,0},{y,2}}.
    {move,{y,1},{x,2}}.
    {trim,2,1}.
    {move,{x,3},{x,0}}.
    {call,3,{f,17}}. % wrap/3
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{}}}]}}.
    {test_heap,7,1}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{y,0},{x,0},{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,result},{x,0}]}}.
    {deallocate,1}.
    return.
  {label,10}.
    {allocate,4,6}.
    {move,{x,4},{y,0}}.
    {move,{x,5},{y,1}}.
    {move,{x,2},{y,2}}.
    {move,{x,1},{y,3}}.
    {move,{x,4},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2460/next-probe/projected_products.erl",
                     7}]}.
    {call,1,{f,13}}. % describe/1
    {move,{y,0},{x,3}}.
    {move,{y,3},{x,1}}.
    {move,{x,0},{y,0}}.
    {move,{y,2},{x,2}}.
    {move,{x,3},{x,0}}.
    {call,3,{f,2}}. % run/3
    {'%',
     {var_info,
      {x,0},
      [{type,
        {t_union,
         {t_atom,[empty]},
         none,none,
         [{{2,{t_atom,[combo]}},
           {t_tuple,2,true,
            #{1 => {t_atom,[combo]},2 => {t_cons,{t_tuple,3,true,#{}},nil}}}},
          {{2,{t_atom,[item]}},
           {t_tuple,2,true,
            #{1 => {t_atom,[item]},2 => {t_cons,{t_tuple,3,true,#{}},nil}}}},
          {{2,{t_atom,[items]}},
           {t_tuple,2,true,
            #{1 => {t_atom,[items]},2 => {t_list,{t_tuple,3,true,#{}},nil}}}},
          {{2,{t_atom,[result]}},
           {t_tuple,2,true,
            #{1 => {t_atom,[result]},2 => {t_cons,{t_tuple,3,true,#{}},nil}}}},
          {{3,{t_atom,[entry]}},
           {t_tuple,3,true,
            #{1 => {t_atom,[entry]},
              2 =>
               {t_cons,
                {t_tuple,2,true,
                 #{1 => {t_atom,[key]},
                   2 => {t_list,{t_integer,{0,1114111}},nil}}},
                nil},
              3 => nil}}},
          {{3,{t_atom,[number]}},
           {t_tuple,3,true,
            #{1 => {t_atom,[number]},
              2 =>
               {t_cons,
                {t_tuple,2,true,
                 #{1 => {t_atom,[value]},2 => {t_cons,any,nil}}},
                nil},
              3 => nil}}},
          {{3,{t_atom,[result]}},
           {t_tuple,3,true,
            #{1 => {t_atom,[result]},
              2 => {t_cons,{t_tuple,2,true,#{1 => {t_atom,[label]}}},nil},
              3 =>
               {t_cons,
                {t_union,
                 {t_atom,[empty]},
                 none,none,
                 {t_tuple,2,false,#{}},
                 none,none},
                nil}}}}],
         none,none}}]}}.
    {move,{y,1},{x,3}}.
    {move,{y,3},{x,1}}.
    {move,{x,0},{y,3}}.
    {move,{y,2},{x,2}}.
    {move,{y,0},{y,2}}.
    {trim,2,2}.
    {move,{x,3},{x,0}}.
    {call,3,{f,17}}. % wrap/3
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{}}}]}}.
    {test_heap,13,1}.
    {put_tuple2,{x,1},{list,[{atom,label},{y,0}]}}.
    {put_list,{x,1},nil,{x,1}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{y,1},{x,0},{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,result},{x,1},{x,0}]}}.
    {deallocate,2}.
    return.
  {label,11}.
    {get_tuple_element,{x,0},0,{x,3}}.
    {test,is_eq_exact,{f,1},[{x,3},{atom,empty}]}.
    {move,{atom,empty},{x,0}}.
    return.


{function, describe, 1, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2460/next-probe/projected_products.erl",
                     11}]}.
    {func_info,{atom,projected_products},{atom,describe},1}.
  {label,13}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {move,{x,0},{x,1}}.
    {move,{atom,observed},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.


{function, apply_many, 4, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2460/next-probe/projected_products.erl",
                     12}]}.
    {func_info,{atom,projected_products},{atom,apply_many},4}.
  {label,15}.
    {'%',{var_info,{x,0},[{type,{t_fun,3,{wrap,3},{t_tuple,3,true,#{}}}}]}}.
    {swap,{x,0},{x,1}}.
    {call_only,4,{f,23}}. % '-apply_many/4-lc$^0/1-0-'/4


{function, wrap, 3, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2460/next-probe/projected_products.erl",
                     13}]}.
    {func_info,{atom,projected_products},{atom,wrap},3}.
  {label,17}.
    {test_heap,4,3}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    return.


{function, module_info, 0, 19}.
  {label,18}.
    {line,[]}.
    {func_info,{atom,projected_products},{atom,module_info},0}.
  {label,19}.
    {move,{atom,projected_products},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 21}.
  {label,20}.
    {line,[]}.
    {func_info,{atom,projected_products},{atom,module_info},1}.
  {label,21}.
    {move,{x,0},{x,1}}.
    {move,{atom,projected_products},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-apply_many/4-lc$^0/1-0-', 4, 23}.
  {label,22}.
    {line,[{location,"artifacts/beam-local/part-2460/next-probe/projected_products.erl",
                     12}]}.
    {func_info,{atom,projected_products},{atom,'-apply_many/4-lc$^0/1-0-'},4}.
  {label,23}.
    {'%',{var_info,{x,1},[{type,{t_fun,3,{wrap,3},{t_tuple,3,true,#{}}}}]}}.
    {test,is_nonempty_list,{f,24},[{x,0}]}.
    {allocate,4,4}.
    {move,{x,3},{y,1}}.
    {move,{x,2},{y,2}}.
    {move,{x,1},{y,3}}.
    {get_list,{x,0},{x,0},{y,0}}.
    {move,{x,2},{x,1}}.
    {move,{x,3},{x,2}}.
    {call,3,{f,17}}. % wrap/3
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{}}}]}}.
    {move,{y,0},{x,4}}.
    {move,{y,2},{x,2}}.
    {move,{y,3},{x,1}}.
    {move,{x,0},{y,3}}.
    {move,{y,1},{x,3}}.
    {trim,3,1}.
    {move,{x,4},{x,0}}.
    {call,4,{f,23}}. % '-apply_many/4-lc$^0/1-0-'/4
    {'%',{var_info,{x,0},[{type,{t_list,{t_tuple,3,true,#{}},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,24}.
    {test,is_nil,{f,25},[{x,0}]}.
    return.
  {label,25}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.

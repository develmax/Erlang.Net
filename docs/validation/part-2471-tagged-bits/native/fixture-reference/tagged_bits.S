{module, tagged_bits}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,1}]}.

{attributes, []}.

{labels, 35}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2471/next-probe/tagged_bits.erl",
                     3}]}.
    {func_info,{atom,tagged_bits},{atom,run},1}.
  {label,2}.
    {test,is_tuple,{f,1},[{x,0}]}.
    {select_tuple_arity,{tr,{x,0},{t_tuple,0,false,#{}}},
                        {f,1},
                        {list,[2,{f,10},3,{f,9},4,{f,8},5,{f,3}]}}.
  {label,3}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_eq_exact,{f,1},[{x,1},{atom,wrap}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {select_val,{x,1},
                {f,13},
                {list,[{atom,a},{f,6},{atom,b},{f,5},{atom,c},{f,4}]}}.
  {label,4}.
    {move,{integer,10},{x,1}}.
    {jump,{f,7}}.
  {label,5}.
    {move,{integer,8},{x,1}}.
    {jump,{f,7}}.
  {label,6}.
    {move,{integer,7},{x,1}}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2471/next-probe/tagged_bits.erl",
                     9}]}.
    {bs_create_bin,{f,0},
                   0,2,8,
                   {x,1},
                   {list,[{atom,integer},
                          1,1,nil,
                          {tr,{x,1},{t_integer,{7,10}}},
                          {integer,8}]}}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {get_tuple_element,{x,0},4,{x,0}}.
    {call,1,{f,26}}. % '-run/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},[{type,{t_list,{t_cons,any,nil},nil}}]}}.
    {test_heap,12,1}.
    {get_tuple_element,{y,1},2,{x,1}}.
    {get_tuple_element,{y,1},3,{x,2}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{integer,2},{x,0},{x,0}}.
    {put_list,{x,2},{x,0},{x,0}}.
    {put_list,{integer,1},{x,0},{x,0}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,2}.
    return.
  {label,8}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},2,{x,2}}.
    {test,is_eq_exact,{f,1},[{x,1},{atom,converted}]}.
    {allocate,1,3}.
    {move,{x,2},{y,0}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2471/next-probe/tagged_bits.erl",
                     15}]}.
    {call,1,{f,15}}. % convert/1
    {'%',{var_info,{x,0},[{type,{t_integer,{0,255}}}]}}.
    {line,[{location,"artifacts/beam-local/part-2471/next-probe/tagged_bits.erl",
                     16}]}.
    {bs_create_bin,{f,0},
                   4,1,16,
                   {x,0},
                   {list,[{atom,string},
                          0,8,nil,
                          {string,<<23>>},
                          {integer,1},
                          {atom,integer},
                          2,1,nil,
                          {tr,{x,0},{t_integer,{0,255}}},
                          {integer,8}]}}.
    {put_list,{y,0},{literal,[1]},{x,1}}.
    {put_list,{x,0},{x,1},{x,0}}.
    {deallocate,1}.
    return.
  {label,9}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_eq_exact,{f,1},[{x,1},{atom,with_tail}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {test,is_ge,{f,1},[{integer,255},{x,1}]}.
    {line,[{location,"artifacts/beam-local/part-2471/next-probe/tagged_bits.erl",
                     11}]}.
    {bs_create_bin,{f,0},
                   4,2,16,
                   {x,1},
                   {list,[{atom,string},
                          0,8,nil,
                          {string,<<"\t">>},
                          {integer,1},
                          {atom,integer},
                          2,1,nil,
                          {tr,{x,1},{t_number,{'-inf',255}}},
                          {integer,8}]}}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{x,1},{x,0},{x,0}}.
    return.
  {label,10}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {select_val,{x,1},{f,1},{list,[{atom,items},{f,12},{atom,number},{f,11}]}}.
  {label,11}.
    {test,is_ge,{f,1},[{integer,255},{x,2}]}.
    {line,[{location,"artifacts/beam-local/part-2471/next-probe/tagged_bits.erl",
                     13}]}.
    {bs_create_bin,{f,0},
                   0,3,16,
                   {x,0},
                   {list,[{atom,string},
                          0,8,nil,
                          {string,<<7>>},
                          {integer,1},
                          {atom,integer},
                          2,1,nil,
                          {tr,{x,2},{t_number,{'-inf',255}}},
                          {integer,8}]}}.
    return.
  {label,12}.
    {allocate,0,3}.
    {move,{x,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2471/next-probe/tagged_bits.erl",
                     18}]}.
    {call,1,{f,31}}. % '-run/1-lc$^1/1-1-'/1
    {'%',{var_info,{x,0},[{type,{t_list,{t_cons,any,nil},nil}}]}}.
    {test_heap,4,1}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{literal,<<"\v">>},{x,0},{x,0}}.
    {deallocate,0}.
    return.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2471/next-probe/tagged_bits.erl",
                     4}]}.
    {case_end,{x,1}}.


{function, convert, 1, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2471/next-probe/tagged_bits.erl",
                     19}]}.
    {func_info,{atom,tagged_bits},{atom,convert},1}.
  {label,15}.
    {select_val,{x,0},
                {f,19},
                {list,[{atom,blue},
                       {f,18},
                       {atom,green},
                       {f,17},
                       {atom,red},
                       {f,16}]}}.
  {label,16}.
    {move,{integer,1},{x,0}}.
    return.
  {label,17}.
    {move,{integer,3},{x,0}}.
    return.
  {label,18}.
    {move,{integer,2},{x,0}}.
    return.
  {label,19}.
    {test,is_integer,{f,20},[{x,0}]}.
    {test,is_ge,{f,20},[{tr,{x,0},{t_integer,any}},{integer,0}]}.
    {test,is_ge,{f,20},[{integer,255},{tr,{x,0},{t_integer,{0,'+inf'}}}]}.
    return.
  {label,20}.
    {line,[{location,"artifacts/beam-local/part-2471/next-probe/tagged_bits.erl",
                     20}]}.
    {case_end,{x,0}}.


{function, module_info, 0, 22}.
  {label,21}.
    {line,[]}.
    {func_info,{atom,tagged_bits},{atom,module_info},0}.
  {label,22}.
    {move,{atom,tagged_bits},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 24}.
  {label,23}.
    {line,[]}.
    {func_info,{atom,tagged_bits},{atom,module_info},1}.
  {label,24}.
    {move,{x,0},{x,1}}.
    {move,{atom,tagged_bits},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-run/1-lc$^0/1-0-', 1, 26}.
  {label,25}.
    {line,[{location,"artifacts/beam-local/part-2471/next-probe/tagged_bits.erl",
                     9}]}.
    {func_info,{atom,tagged_bits},{atom,'-run/1-lc$^0/1-0-'},1}.
  {label,26}.
    {test,is_nonempty_list,{f,28},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,is_tuple,{f,27},[{x,1}]}.
    {test,test_arity,{f,27},[{x,1},2]}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {call,1,{f,26}}. % '-run/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},[{type,{t_list,{t_cons,any,nil},nil}}]}}.
    {test_heap,8,1}.
    {get_tuple_element,{y,0},0,{x,1}}.
    {get_tuple_element,{y,0},1,{x,2}}.
    {put_list,{x,2},nil,{x,2}}.
    {put_list,{integer,1},{x,2},{x,2}}.
    {put_list,{x,1},{x,2},{x,1}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,27}.
    {call_only,1,{f,26}}. % '-run/1-lc$^0/1-0-'/1
  {label,28}.
    {test,is_nil,{f,29},[{x,0}]}.
    return.
  {label,29}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-run/1-lc$^1/1-1-', 1, 31}.
  {label,30}.
    {line,[{location,"artifacts/beam-local/part-2471/next-probe/tagged_bits.erl",
                     18}]}.
    {func_info,{atom,tagged_bits},{atom,'-run/1-lc$^1/1-1-'},1}.
  {label,31}.
    {test,is_nonempty_list,{f,33},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,is_tuple,{f,32},[{x,1}]}.
    {test,test_arity,{f,32},[{x,1},2]}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {call,1,{f,31}}. % '-run/1-lc$^1/1-1-'/1
    {'%',{var_info,{x,0},[{type,{t_list,{t_cons,any,nil},nil}}]}}.
    {test_heap,8,1}.
    {get_tuple_element,{y,0},0,{x,1}}.
    {get_tuple_element,{y,0},1,{x,2}}.
    {put_list,{x,2},nil,{x,2}}.
    {put_list,{integer,1},{x,2},{x,2}}.
    {put_list,{x,1},{x,2},{x,1}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,32}.
    {call_only,1,{f,31}}. % '-run/1-lc$^1/1-1-'/1
  {label,33}.
    {test,is_nil,{f,34},[{x,0}]}.
    return.
  {label,34}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.

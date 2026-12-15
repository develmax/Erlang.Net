{module, ordered_packets}.  %% version = 0

{exports, [{mixed,2},{module_info,0},{module_info,1},{other,2},{read,2}]}.

{attributes, [{on_load,[{start,0}]}]}.

{labels, 31}.


{function, start, 0, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2358/ordered_packets.erl",4}]}.
    {func_info,{atom,ordered_packets},{atom,start},0}.
  {label,2}.
    {move,{atom,ok},{x,0}}.
    return.


{function, read, 2, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2358/ordered_packets.erl",5}]}.
    {func_info,{atom,ordered_packets},{atom,read},2}.
  {label,4}.
    {allocate_heap,1,8,2}.
    {init_yregs,{list,[{y,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,k},{x,0}]}}.
    {put_tuple2,{x,1},{list,[{atom,item},{x,1}]}}.
    {put_list,{x,1},{literal,[one,two,three]},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2358/ordered_packets.erl",7}]}.
    {call,2,{f,6}}. % tag/2
    {'%',
     {var_info,
      {x,0},
      [{type,
        {t_tuple,2,true,
         #{1 => {t_tuple,2,true,#{1 => {t_atom,[k]}}},
           2 =>
            {t_cons,
             {t_union,
              {t_atom,[one,three,two]},
              none,none,
              [{{2,{t_atom,[item]}},{t_tuple,2,true,#{1 => {t_atom,[item]}}}}],
              none,none},
             nil}}}}]}}.
    {move,{x,0},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2358/ordered_packets.erl",8}]}.
    {call,1,{f,8}}. % announce/1
    {move,{integer,256},{x,0}}.
    bs_init_writable.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,10},1}. % collect/2


{function, tag, 2, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2358/ordered_packets.erl",
                     10}]}.
    {func_info,{atom,ordered_packets},{atom,tag},2}.
  {label,6}.
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[k]}}}}]}}.
    {'%',
        {var_info,
            {x,1},
            [{type,
                 {t_cons,
                     {t_union,
                         {t_atom,[one,three,two]},
                         none,none,
                         [{{2,{t_atom,[item]}},
                           {t_tuple,2,true,#{1 => {t_atom,[item]}}}}],
                         none,none},
                     nil}}]}}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, announce, 1, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2358/ordered_packets.erl",
                     11}]}.
    {func_info,{atom,ordered_packets},{atom,announce},1}.
  {label,8}.
    {'%',
     {var_info,
      {x,0},
      [{type,
        {t_tuple,2,true,
         #{1 => {t_tuple,2,true,#{1 => {t_atom,[k]}}},
           2 =>
            {t_cons,
             {t_union,
              {t_atom,[one,three,two]},
              none,none,
              [{{2,{t_atom,[item]}},{t_tuple,2,true,#{1 => {t_atom,[item]}}}}],
              none,none},
             nil}}}}]}}.
    {allocate_heap,0,3,1}.
    {bif,self,{f,0},[],{x,1}}.
    {put_tuple2,{x,0},{list,[{atom,seen},{x,0}]}}.
    {swap,{x,0},{x,1}}.
    send.
    {deallocate,0}.
    return.


{function, collect, 2, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2358/ordered_packets.erl",
                     12}]}.
    {func_info,{atom,ordered_packets},{atom,collect},2}.
  {label,10}.
    {'%',
     {var_info,
      {x,0},
      [{type,
        {t_tuple,2,true,
         #{1 => {t_tuple,2,true,#{1 => {t_atom,[k]}}},
           2 =>
            {t_cons,
             {t_union,
              {t_atom,[one,three,two]},
              none,none,
              [{{2,{t_atom,[item]}},{t_tuple,2,true,#{1 => {t_atom,[item]}}}}],
              none,none},
             nil}}}}]}}.
    {'%',{var_info,{x,1},[{type,{t_bitstring,8,true}}]}}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
  {label,11}.
    {loop_rec,{f,16},{x,0}}.
    {test,is_tuple,{f,15},[{x,0}]}.
    {test,test_arity,{f,15},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_tuple,{f,15},[{x,0}]}.
    {test,test_arity,{f,15},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,2}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {select_val,{x,2},{f,15},{list,[{atom,add},{f,14},{atom,stop},{f,12}]}}.
  {label,12}.
    {test,is_eq_exact,{f,13},[{x,0},{integer,0}]}.
    {test,is_eq_exact,
        {f,15},
        [{x,1},
         {tr,{y,1},
             {t_tuple,2,true,
                 #{1 => {t_tuple,2,true,#{1 => {t_atom,[k]}}},
                   2 =>
                       {t_cons,
                           {t_union,
                               {t_atom,[one,three,two]},
                               none,none,
                               [{{2,{t_atom,[item]}},
                                 {t_tuple,2,true,#{1 => {t_atom,[item]}}}}],
                               none,none},
                           nil}}}}]}.
    {test_heap,3,0}.
    remove_message.
    {put_tuple2,{x,0},{list,[{atom,ok},{y,0}]}}.
    {deallocate,2}.
    return.
  {label,13}.
    {test,is_eq_exact,
        {f,15},
        [{x,1},
         {tr,{y,1},
             {t_tuple,2,true,
                 #{1 => {t_tuple,2,true,#{1 => {t_atom,[k]}}},
                   2 =>
                       {t_cons,
                           {t_union,
                               {t_atom,[one,three,two]},
                               none,none,
                               [{{2,{t_atom,[item]}},
                                 {t_tuple,2,true,#{1 => {t_atom,[item]}}}}],
                               none,none},
                           nil}}}}]}.
    {test_heap,7,1}.
    remove_message.
    {put_tuple2,{x,0},{list,[{atom,code},{x,0},{y,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,failed},{x,0}]}}.
    {deallocate,2}.
    return.
  {label,14}.
    {test,is_eq_exact,
        {f,15},
        [{x,1},
         {tr,{y,1},
             {t_tuple,2,true,
                 #{1 => {t_tuple,2,true,#{1 => {t_atom,[k]}}},
                   2 =>
                       {t_cons,
                           {t_union,
                               {t_atom,[one,three,two]},
                               none,none,
                               [{{2,{t_atom,[item]}},
                                 {t_tuple,2,true,#{1 => {t_atom,[item]}}}}],
                               none,none},
                           nil}}}}]}.
    remove_message.
    {line,[{location,"artifacts/beam-local/part-2358/ordered_packets.erl",
                     14}]}.
    {bs_create_bin,{f,0},
                   0,1,8,
                   {x,1},
                   {list,[{atom,private_append},
                          1,8,nil,
                          {tr,{y,0},{t_bitstring,8,true}},
                          {atom,all},
                          {atom,binary},
                          2,8,nil,
                          {x,0},
                          {atom,all}]}}.
    {'%',{var_info,{x,1},[{type,{t_bitstring,8,true}}]}}.
    {move,{y,1},{x,0}}.
    {call_last,2,{f,10},2}. % collect/2
  {label,15}.
    {loop_rec_end,{f,11}}.
  {label,16}.
    {wait,{f,11}}.


{function, mixed, 2, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2358/ordered_packets.erl",
                     18}]}.
    {func_info,{atom,ordered_packets},{atom,mixed},2}.
  {label,18}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
  {label,19}.
    {loop_rec,{f,24},{x,0}}.
    {test,is_tuple,{f,23},[{x,0}]}.
    {test,test_arity,{f,23},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_tuple,{f,23},[{x,0}]}.
    {test,test_arity,{f,23},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,2}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {select_val,{x,2},{f,23},{list,[{atom,add},{f,22},{atom,stop},{f,20}]}}.
  {label,20}.
    {test,is_eq_exact,{f,21},[{x,0},{integer,0}]}.
    {test,is_eq_exact,{f,23},[{x,1},{y,1}]}.
    {test_heap,3,0}.
    remove_message.
    {put_tuple2,{x,0},{list,[{atom,ok},{y,0}]}}.
    {deallocate,2}.
    return.
  {label,21}.
    {test,is_eq_exact,{f,23},[{x,1},{y,1}]}.
    {test_heap,7,1}.
    remove_message.
    {put_tuple2,{x,0},{list,[{atom,code},{x,0},{y,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,failed},{x,0}]}}.
    {deallocate,2}.
    return.
  {label,22}.
    {test,is_eq_exact,{f,23},[{x,1},{y,1}]}.
    remove_message.
    {line,[{location,"artifacts/beam-local/part-2358/ordered_packets.erl",
                     20}]}.
    {bs_create_bin,{f,0},
                   0,1,8,
                   {x,1},
                   {list,[{atom,append},
                          1,8,nil,
                          {y,0},
                          {atom,all},
                          {atom,binary},
                          2,8,nil,
                          {x,0},
                          {atom,all}]}}.
    {move,{y,1},{x,0}}.
    {call_last,2,{f,18},2}. % mixed/2
  {label,23}.
    {loop_rec_end,{f,19}}.
  {label,24}.
    {wait,{f,19}}.


{function, other, 2, 26}.
  {label,25}.
    {line,[{location,"artifacts/beam-local/part-2358/ordered_packets.erl",
                     24}]}.
    {func_info,{atom,ordered_packets},{atom,other},2}.
  {label,26}.
    {allocate_heap,1,8,2}.
    {init_yregs,{list,[{y,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,k},{x,0}]}}.
    {put_tuple2,{x,1},{list,[{atom,item},{x,1}]}}.
    {put_list,{x,1},{literal,[one,two,three]},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2358/ordered_packets.erl",
                     26}]}.
    {call,2,{f,6}}. % tag/2
    {'%',
     {var_info,
      {x,0},
      [{type,
        {t_tuple,2,true,
         #{1 => {t_tuple,2,true,#{1 => {t_atom,[k]}}},
           2 =>
            {t_cons,
             {t_union,
              {t_atom,[one,three,two]},
              none,none,
              [{{2,{t_atom,[item]}},{t_tuple,2,true,#{1 => {t_atom,[item]}}}}],
              none,none},
             nil}}}}]}}.
    {move,{x,0},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2358/ordered_packets.erl",
                     27}]}.
    {call,1,{f,8}}. % announce/1
    {move,{literal,<<>>},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,18},1}. % mixed/2


{function, module_info, 0, 28}.
  {label,27}.
    {line,[]}.
    {func_info,{atom,ordered_packets},{atom,module_info},0}.
  {label,28}.
    {move,{atom,ordered_packets},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 30}.
  {label,29}.
    {line,[]}.
    {func_info,{atom,ordered_packets},{atom,module_info},1}.
  {label,30}.
    {move,{x,0},{x,1}}.
    {move,{atom,ordered_packets},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.

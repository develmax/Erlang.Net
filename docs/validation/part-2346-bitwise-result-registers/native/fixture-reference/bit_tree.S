{module, bit_tree}.  %% version = 0

{exports, [{branch,2},
           {combine,3},
           {module_info,0},
           {module_info,1},
           {pack,4},
           {repeat,3}]}.

{attributes, []}.

{labels, 14}.


{function, pack, 4, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2346/bit_tree.erl",3}]}.
    {func_info,{atom,bit_tree},{atom,pack},4}.
  {label,2}.
    {gc_bif,'bsl',{f,0},4,[{x,0},{integer,24}],{x,0}}.
    {gc_bif,'bsl',{f,0},4,[{x,1},{integer,16}],{x,1}}.
    {gc_bif,'bor',
            {f,0},
            4,
            [{tr,{x,0},{t_integer,any}},{tr,{x,1},{t_integer,any}}],
            {x,0}}.
    {gc_bif,'bsl',{f,0},4,[{x,2},{integer,8}],{x,1}}.
    {gc_bif,'bor',
            {f,0},
            4,
            [{tr,{x,0},{t_integer,any}},{tr,{x,1},{t_integer,any}}],
            {x,0}}.
    {gc_bif,'bor',{f,0},4,[{tr,{x,0},{t_integer,any}},{x,3}],{x,0}}.
    return.


{function, combine, 3, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2346/bit_tree.erl",4}]}.
    {func_info,{atom,bit_tree},{atom,combine},3}.
  {label,4}.
    {gc_bif,'bsl',{f,0},3,[{x,0},{integer,8}],{x,0}}.
    {gc_bif,'bsl',{f,0},3,[{x,1},{integer,3}],{x,1}}.
    {gc_bif,'bxor',
            {f,0},
            3,
            [{tr,{x,0},{t_integer,any}},{tr,{x,1},{t_integer,any}}],
            {x,0}}.
    {gc_bif,'bxor',{f,0},3,[{tr,{x,0},{t_integer,any}},{x,2}],{x,0}}.
    return.


{function, repeat, 3, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2346/bit_tree.erl",5}]}.
    {func_info,{atom,bit_tree},{atom,repeat},3}.
  {label,6}.
    {gc_bif,'bsl',{f,0},3,[{x,0},{integer,2}],{x,3}}.
    {gc_bif,'bsl',{f,0},4,[{x,1},{integer,1}],{x,1}}.
    {gc_bif,'bor',
            {f,0},
            4,
            [{tr,{x,3},{t_integer,any}},{tr,{x,1},{t_integer,any}}],
            {x,1}}.
    {gc_bif,'band',{f,0},3,[{tr,{x,0},{t_integer,any}},{x,2}],{x,0}}.
    {gc_bif,'bor',
            {f,0},
            2,
            [{tr,{x,1},{t_integer,any}},{tr,{x,0},{t_integer,any}}],
            {x,0}}.
    return.


{function, branch, 2, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2346/bit_tree.erl",6}]}.
    {func_info,{atom,bit_tree},{atom,branch},2}.
  {label,8}.
    {test,is_integer,{f,9},[{x,0}]}.
    {gc_bif,'bsl',{f,0},2,[{tr,{x,0},{t_integer,any}},{integer,1}],{x,0}}.
    {gc_bif,'bor',{f,0},2,[{tr,{x,0},{t_integer,any}},{x,1}],{x,0}}.
    return.
  {label,9}.
    {move,{atom,error},{x,0}}.
    return.


{function, module_info, 0, 11}.
  {label,10}.
    {line,[]}.
    {func_info,{atom,bit_tree},{atom,module_info},0}.
  {label,11}.
    {move,{atom,bit_tree},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 13}.
  {label,12}.
    {line,[]}.
    {func_info,{atom,bit_tree},{atom,module_info},1}.
  {label,13}.
    {move,{x,0},{x,1}}.
    {move,{atom,bit_tree},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.

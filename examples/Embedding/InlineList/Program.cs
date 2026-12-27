List<int> numbers = [1, 2, 3, 4, 5];
var squares = erl { [X * X || X <- @numbers, X rem 2 =:= 0] };
Console.WriteLine(string.Join(", ", squares));

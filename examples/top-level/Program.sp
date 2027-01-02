using System;

Print("Hello, Sharpest!");
Console.WriteLine(args.Length);
if (args.Length > 0) Print(args[0]);
return 0;

static void Print(in string text) => Console.WriteLine(text);

using System.Text.Json;
if (args.Length != 4) throw new ArgumentException("<dll-path> <grow|shrink> <count> <seed>");
string path = Path.GetFullPath(args[0]);
string export = args[1];
int count = int.Parse(args[2]), seed = int.Parse(args[3]);
Console.WriteLine(JsonSerializer.Serialize(HeapObservation.RunBuffer(path, export, count, seed)));

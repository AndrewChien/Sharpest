using System.Text;

using var output=new BinaryWriter(File.Create(args.Single()),Encoding.UTF8);
foreach(var (stored,query) in FastenshteinProbe.Inputs())
{
    var instance=new Fastenshtein.Levenshtein(new string(stored));
    output.Write(stored.Length); foreach(char unit in stored) output.Write((ushort)unit);
    output.Write(query.Length); foreach(char unit in query) output.Write((ushort)unit);
    output.Write(instance.StoredLength);
    for(int round=0;round<3;round++)
    {
        output.Write(instance.DistanceFrom(new string(query)));
        output.Write(instance.DistanceFrom(new string(stored)));
        output.Write(instance.DistanceFrom(""));
    }
}

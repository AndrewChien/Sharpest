static class Program
{
    static int Main()
    {
        char[] first={'k','i','t','t','e','n'},second={'s','i','t','t','i','n','g'};
        if(Fastenshtein.Levenshtein.Distance(first,second)!=3) return 1;
        char[] a={'\ud83d','\ude00'},b={'\ud83d','\ude01'};
        if(Fastenshtein.Levenshtein.Distance(a,b)!=1) return 2;
        char[] empty=new char[0],unpaired={'\ud800','\0','中'};
        if(Fastenshtein.Levenshtein.Distance(empty,unpaired)!=3) return 3;
        return 0;
    }
}

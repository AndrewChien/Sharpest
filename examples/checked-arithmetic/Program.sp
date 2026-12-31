using System;

enum Stage : byte { Ready = 6 }

static class Program
{
    public static int Main()
    {
        int left = 3, right = 4;
        int total = checked(left + right);
        byte count = 6;
        char code = 'A';
        Stage stage = Stage.Ready;
        int? optional = 6;
        checked
        {
            ++count;
            code += (char)1;
            stage += 1;
            optional++;
        }

        int maximum = 2147483647;
        int wrapped = checked(unchecked(maximum + 1) + 1);
        int? absent = null;
        int? skipped = checked(absent + maximum);

        if (total != 7 || count != 7 || code != 'B' || (int)stage != 7 || optional.Value != 7)
            return 1;
        if (wrapped != -2147483647 || skipped.HasValue || checked((byte)total) != 7)
            return 2;
        return 0;
    }
}

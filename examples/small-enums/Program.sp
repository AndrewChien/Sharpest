using System;

enum ParseState : sbyte { Error = -1, Ready = 0, InField = 1, Done = 2 }
enum Delta : short { Min = short.MinValue, Max = short.MaxValue }
enum WireCode : ushort { None = 0, Threshold = 60000 }

static class Program
{
    static bool IsExtended(WireCode code) => code switch
    {
        <= WireCode.Threshold => false,
        > WireCode.Threshold => true
    };

    static int Main()
    {
        ParseState[] states = [ParseState.Ready, ParseState.Error, ParseState.Done];
        int errors = 0;
        foreach (var state in states)
            if (state is < ParseState.Ready) errors++;

        Delta delta = Delta.Min;
        byte step = 7;
        delta += step;
        WireCode code = WireCode.None;
        char rawCode = (char)60001;
        code += rawCode;
        ParseState? current = ParseState.Ready;
        current++;
        ReadOnlySpan<Delta> limits = [Delta.Min, Delta.Max];

        return errors == 1 && (int)delta == -32761 && (int)code == 60001 &&
            IsExtended(code) && current == ParseState.InField &&
            (int)limits[0] == -32768 && (int)limits[1] == 32767 ? 0 : 1;
    }
}

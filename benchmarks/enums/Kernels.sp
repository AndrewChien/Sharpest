enum State { Normal, Quoted, AfterQuote }
enum Mask : byte { None, Low=3, High=128 }

static class EnumKernels
{
    public static int Select(int value)
    {
        State state=(State)value;
        switch(state)
        {
            case State.Normal: return 11;
            case State.Quoted: return 23;
            case State.AfterQuote: return 7;
            default: return value ^ 85;
        }
    }

    public static int Step(int value,int delta)
    {
        Mask state=(Mask)value;
        state+=(byte)delta;
        state^=Mask.High;
        return (int)state;
    }
}

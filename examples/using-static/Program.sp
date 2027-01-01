using static Demo.OtherNumbers;

namespace App
{
    using static Demo.Numbers.Status;

    static class Program
    {
        static int Main()
        {
            Reader read = Read;
            var keep = Keep<int>;
            Status status = Ready;
            int value = Pick(3.Plus(4));
            return keep(value) == read() && Current == Target && (int)status == Target &&
                nameof(Read) == "Read" ? 0 : 1;
        }
    }
}

namespace Demo
{
    public static class Numbers
    {
        public const int Target = 7;
        public static int Current => Target;
        public static int Read() => Target;
        public static T Keep<T>(T value) => value;
        public static int Pick(int value) => value;
        public enum Status { Ready = 7 }
        public delegate int Reader();
    }

    public static class OtherNumbers
    {
        public static int Pick(bool value) => 99;
    }

    public static class Extensions
    {
        public static int Plus(this int value, int other) => value + other;
    }
}

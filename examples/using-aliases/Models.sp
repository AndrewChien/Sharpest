namespace Models
{
    public struct Item
    {
        public Number Value;
    }

    public struct Box<T>
    {
        public T Value;
    }
}

namespace Operations
{
    public static class Numbers
    {
        public static T Keep<T>(T value) => value;
    }
}

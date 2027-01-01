global using Models;
global using Operations;

namespace Models
{
    public struct Box<T>
    {
        public T Value;
    }
}

namespace Operations
{
    public static class Extensions
    {
        public static T Keep<T>(this T value) => value;
    }
}

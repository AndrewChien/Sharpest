// C# value reference only; does not model Sharpest ownership, memory or layout.
namespace Sharpest
{
    public struct Result<T,E>
    {
        private int tag;
        private T value;
        private E error;
        public static Result<T,E> Ok(T value) => new() { tag=1,value=value };
        public static Result<T,E> Err(E error) => new() { tag=2,error=error };
        public bool IsOk => tag==1;
        public bool IsErr => tag==2;
        public T Unwrap() => IsOk ? value : throw new System.InvalidOperationException();
        public E UnwrapErr() => IsErr ? error : throw new System.InvalidOperationException();
    }
}

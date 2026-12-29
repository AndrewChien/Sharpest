using System;

public static class Batch
{
    public static void Forward(int length,int seed,Span<int> output)
    { for(int i=0;i<output.Length;i++) output[i]=Api.Forward(length,seed); }
    public static void Reverse(int length,int seed,Span<int> output)
    { for(int i=0;i<output.Length;i++) output[i]=Api.Reverse(length,seed); }
    public static void Countdown(int length,int seed,Span<int> output)
    { for(int i=0;i<output.Length;i++) output[i]=Api.Countdown(length,seed); }
    public static void SpanReverse(int length,int seed,Span<int> output)
    { for(int i=0;i<output.Length;i++) output[i]=Api.SpanReverse(length,seed); }
    public static void SpanCountdown(int length,int seed,Span<int> output)
    { for(int i=0;i<output.Length;i++) output[i]=Api.SpanCountdown(length,seed); }
    public static void Control(int length,int seed,Span<int> output)
    { for(int i=0;i<output.Length;i++) output[i]=Api.Control(length,seed); }
}

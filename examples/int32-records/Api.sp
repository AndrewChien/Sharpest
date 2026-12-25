using System;

namespace Sharpest.Records
{
    public static class Api
    {
        // part: 0=success, 1=sum, 2=count, 3=first bad record byte offset.
        public static int Summarize(ReadOnlySpan<byte> data,int part)
        {
            int sum,count,error;
            bool ok=Sharpest.Text.Int32Records.TrySum(data,out sum,out count,out error);
            if (part==0) return ok ? 1 : 0;
            if (part==1) return sum;
            if (part==2) return count;
            return error;
        }
    }
}

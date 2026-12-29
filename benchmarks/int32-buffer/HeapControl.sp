static class HeapControl
{
    // Exported only to retain the module's normal allocator imports for IAT calibration.
    public static int Run(int count,int seed)
    {
        int[] data=new int[count];
        if(count==0) return 0;
        data[0]=seed;
        return data[count-1];
    }
}

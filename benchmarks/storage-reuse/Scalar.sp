namespace StorageReuse;

public static class Scalar
{
    public static int Run(int count,int seed)
    {
        int value=seed&65535;
        for(int i=0;i<count;i++) value=(value*17+i)&65535;
        return value;
    }
}

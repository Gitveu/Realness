namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit { }
}

namespace RealnessDesktop
{
internal static class Compat
{
    public static int Clamp(int value, int min, int max) => value < min ? min : (value > max ? max : value);
    public static double Clamp(double value, double min, double max) => value < min ? min : (value > max ? max : value);
    public static float Clamp(float value, float min, float max) => value < min ? min : (value > max ? max : value);

    public static byte[] Slice(byte[] src, int start, int length)
    {
        if (length <= 0 || start >= src.Length) return Array.Empty<byte>();
        int len = Math.Min(length, src.Length - start);
        var dst = new byte[len];
        Buffer.BlockCopy(src, start, dst, 0, len);
        return dst;
    }

    public static byte[] Tail(byte[] src, int start)
    {
        if (start <= 0) return src;
        if (start >= src.Length) return Array.Empty<byte>();
        return Slice(src, start, src.Length - start);
    }

    public static byte[] Last(byte[] src, int count)
    {
        if (src.Length <= count) return src;
        return Slice(src, src.Length - count, count);
    }

    public static bool PrefixEquals(byte[] buf, int offset, byte[] prefix)
    {
        if (offset + prefix.Length > buf.Length) return false;
        for (int i = 0; i < prefix.Length; i++)
            if (buf[offset + i] != prefix[i]) return false;
        return true;
    }

    public static int SingleToInt32Bits(float f) => BitConverter.ToInt32(BitConverter.GetBytes(f), 0);

    public static string CurrentExePath => System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName
        ?? System.Reflection.Assembly.GetExecutingAssembly().Location;
}
}

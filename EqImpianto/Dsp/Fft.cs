namespace EqImpianto.Dsp;

/// <summary>FFT radix-2 in place (lunghezza potenza di 2).</summary>
public static class Fft
{
    public static int NextPow2(int n)
    {
        var m = 1;
        while (m < n) m <<= 1;
        return m;
    }

    public static void Transform(double[] re, double[] im, bool inverse)
    {
        var n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            var bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j)
            {
                (re[i], re[j]) = (re[j], re[i]);
                (im[i], im[j]) = (im[j], im[i]);
            }
        }

        for (var len = 2; len <= n; len <<= 1)
        {
            var ang = (inverse ? 2 : -2) * Math.PI / len;
            double wr = Math.Cos(ang), wi = Math.Sin(ang);
            var half = len >> 1;
            for (var i = 0; i < n; i += len)
            {
                double cr = 1, ci = 0;
                for (var k = 0; k < half; k++)
                {
                    int u = i + k, v = u + half;
                    var xr = re[v] * cr - im[v] * ci;
                    var xi = re[v] * ci + im[v] * cr;
                    re[v] = re[u] - xr;
                    im[v] = im[u] - xi;
                    re[u] += xr;
                    im[u] += xi;
                    var t = cr * wr - ci * wi;
                    ci = cr * wi + ci * wr;
                    cr = t;
                }
            }
        }

        if (!inverse) return;
        for (var i = 0; i < n; i++)
        {
            re[i] /= n;
            im[i] /= n;
        }
    }
}

using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;

namespace Ghiotto.App;

/// <summary>Carica i fotogrammi WebP (con trasparenza) e li tiene in una piccola cache: tutti in memoria sarebbero troppi.</summary>
sealed class Fotogrammi
{
    public sealed record Meta(int fps, int larghezza, int altezza, double[] livelli_bocca, double[] naso_dorme, double scala_bolla,
                              Dictionary<string, int> clip, int tocco_zampa,
                              double[]? bolla_ancora = null, double bolla_px_rmax = 0);
    public Meta Info { get; }
    readonly string dir;
    readonly Dictionary<string, BitmapSource> cache = new();
    readonly LinkedList<string> ordine = new();
    const int MaxCache = 260;   // ~260 MB al massimo

    public Fotogrammi(string cartella)
    {
        dir = cartella;
        Info = JsonSerializer.Deserialize<Meta>(File.ReadAllText(Path.Combine(dir, "gatto.json")))!;
    }

    public int Quanti(string clip) => Info.clip.TryGetValue(clip, out var n) ? n : 0;

    public BitmapSource Prendi(string clip, int i)
    {
        var n = Quanti(clip); i = Math.Clamp(i, 0, n - 1);
        var key = clip + "/" + i;
        if (cache.TryGetValue(key, out var b)) { ordine.Remove(key); ordine.AddFirst(key); return b; }
        b = Decodifica(Path.Combine(dir, clip.Replace('/', Path.DirectorySeparatorChar), $"{i:000}.webp"));
        cache[key] = b; ordine.AddFirst(key);
        while (ordine.Count > MaxCache) { cache.Remove(ordine.Last!.Value); ordine.RemoveLast(); }
        return b;
    }

    /// <summary>Precarica in sottofondo (evita scatti al primo giro).</summary>
    public void Precarica(string clip, int da = 0, int a = int.MaxValue)
    {
        var n = Math.Min(Quanti(clip), a);
        for (int i = da; i < n; i++) Prendi(clip, i);
    }

    static BitmapSource Decodifica(string file)
    {
        using var codec = SKCodec.Create(file) ?? throw new FileNotFoundException(file);
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var bmp = new SKBitmap(info);
        var r = codec.GetPixels(info, bmp.GetPixels());
        if (r != SKCodecResult.Success && r != SKCodecResult.IncompleteInput) throw new InvalidDataException(file + ": " + r);
        var wb = BitmapSource.Create(info.Width, info.Height, 96, 96, PixelFormats.Pbgra32, null, bmp.GetPixels(), bmp.ByteCount, bmp.RowBytes);
        wb.Freeze();
        return wb;
    }
}

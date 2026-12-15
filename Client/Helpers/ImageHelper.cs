using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;

namespace Client.Helpers;

// Same idea as RunStore's ImageHelper, but with the app's shared HttpClient instead of a new one per picture
public static class ImageHelper
{
    public static async Task<Bitmap> FromUrlAsync(HttpClient http, string url, CancellationToken ct = default)
    {
        var data = await http.GetByteArrayAsync(url, ct);
        // Shown 240 px wide: 480 stays sharp on a 2x screen, and a 1280x720 picture no longer keeps 3.7 MB
        return Bitmap.DecodeToWidth(new MemoryStream(data), 480, BitmapInterpolationMode.HighQuality);
    }
}

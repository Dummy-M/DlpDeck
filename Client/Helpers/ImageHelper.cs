using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;

namespace Client.Helpers;

// Same idea as RunStore's ImageHelper, but with the app's shared HttpClient instead of a new one per picture
public static class ImageHelper
{
    public static async Task<Bitmap> FromUrlAsync(HttpClient http, string url)
    {
        var data = await http.GetByteArrayAsync(url);
        return new Bitmap(new MemoryStream(data));
    }
}

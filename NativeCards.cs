using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Caching.Memory;
using SkiaSharp;
using System.Text.Json;

namespace KPAX;

// Native clients fetch images separately, sometimes without the original auth headers.
// Issue a short-lived random capability for one item image only.
public sealed class NativeCards(Gateway gateway, Visibility visibility, Artwork art) : IDisposable
{
    private sealed record Card(Guid User, Guid Item, string Tier, bool TvPanel);
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 4096 });
    public void Dispose() => cache.Dispose();

    private readonly Lazy<byte[]> logo = new(() =>
    {
        using var s = typeof(Plugin).Assembly.GetManifestResourceStream("KPAX.logo.jpg");
        using var buffer = new MemoryStream();
        s.CopyTo(buffer);
        return buffer.ToArray();
    });

    private byte[] Cover() => art.Read() ?? logo.Value;
    private static string CoverTag(byte[] bytes) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))[..32].ToLowerInvariant();

    public void Library(BaseItemDto dto)
    {
        var tag = CoverTag(Cover());
        dto.ImageTags = new() { [ImageType.Primary] = tag, [ImageType.Thumb] = tag };
        dto.BackdropImageTags = [tag];
        dto.PrimaryImageAspectRatio = 16d / 9;
        cache.Set("cover-"+dto.Id,tag,new MemoryCacheEntryOptions().SetSize(1).SetSlidingExpiration(TimeSpan.FromHours(4)));
    }

    public void Apply(BaseItemDto dto,string tier,Guid user,bool detail,bool samsungMoon)
    {
        var card = new Card(user,dto.Id,tier,samsungMoon);
        var tag = cache.GetOrCreate(card,entry =>
        {
            entry.SetSize(1).SetAbsoluteExpiration(TimeSpan.FromSeconds(30));
            var token = Guid.NewGuid().ToString("N");
            cache.Set(token,card,new MemoryCacheEntryOptions().SetSize(1).SetAbsoluteExpiration(TimeSpan.FromMinutes(10)));
            return token;
        });
        dto.ImageTags = dto.ImageTags == null ? new() : new(dto.ImageTags);
        dto.BackdropImageTags = [tag];
        // Smart-TV 3.2 requests untagged posters but includes the tag for focused backdrops.
        if (samsungMoon)
        {
            dto.ImageTags[ImageType.Backdrop] = tag;
            dto.PrimaryImageAspectRatio = 2d / 3;
            return;
        }
        if (!detail || !dto.ImageTags.ContainsKey(ImageType.Primary))
        {
            dto.ImageTags[ImageType.Primary] = tag;
            dto.PrimaryImageAspectRatio = 16d / 9;
        }
        else dto.PrimaryImageAspectRatio = 2d / 3;
        dto.ImageTags[ImageType.Thumb] = tag;
    }

    public async Task<byte[]> Read(Guid id,string tag,CancellationToken ct)
    {
        if (cache.TryGetValue("cover-"+id,out string coverTag) && tag == coverTag)
            return Cover();
        if (!cache.TryGetValue(tag,out Card card) || card.Item != id ||
            !(await visibility.Get(card.User,ct)).Allows(card.Tier)) return null;
        var task = cache.GetOrCreate("image-"+tag,entry =>
        {
            entry.SetSize(4).SetAbsoluteExpiration(TimeSpan.FromSeconds(30));
            return Fetch(card);
        });
        return await task.WaitAsync(ct);
    }

    private async Task<byte[]> Fetch(Card card)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        var r = await gateway.Send(card.User,"preview-"+card.Tier,limit.Token);
        if (r.Status != 200 || r.Data.ValueKind != JsonValueKind.Object ||
            !r.Data.TryGetProperty("image",out var image) || image.ValueKind != JsonValueKind.String ||
            image.GetString().Length > 1400000 || !image.TryGetBytesFromBase64(out var bytes)) return null;
        using var stream = new SKMemoryStream(bytes);
        using var codec = SKCodec.Create(stream);
        if (codec == null || codec.Info.Width > 4096 || codec.Info.Height > 4096) return null;
        using var source = SKBitmap.Decode(codec);
        if (source == null) return null;
        using var frame = new SKBitmap(960,540);
        using var canvas = new SKCanvas(frame);
        canvas.Clear(SKColors.Black);
        float scale = Math.Min(960f/source.Width,540f/source.Height);
        float w=source.Width*scale, h=source.Height*scale;
        canvas.DrawBitmap(source,SKRect.Create((960-w)/2,(540-h)/2,w,h));
        if (r.Data.TryGetProperty("live",out var live) && live.ValueKind == JsonValueKind.True)
        {
            using var paint = new SKPaint { Color = SKColors.Red, IsAntialias = true };
            canvas.DrawRoundRect(24,24,196,50,6,6,paint);
            paint.Color = SKColors.White;
            using var font = new SKFont(SKTypeface.Default,30);
            canvas.DrawText("EM DIRETO",122,60,SKTextAlign.Center,font,paint);
        }
        if (card.TvPanel) return TvBackdrop(frame);
        using var jpeg = frame.Encode(SKEncodedImageFormat.Jpeg,88);
        return jpeg.ToArray();
    }

    private static byte[] TvBackdrop(SKBitmap preview)
    {
        using var screen = new SKBitmap(1920,1080);
        using var canvas = new SKCanvas(screen);
        using var glow = SKShader.CreateRadialGradient(new SKPoint(1370,590),900,
            new[] { new SKColor(28,48,66), new SKColor(7,11,17) }, SKShaderTileMode.Clamp);
        using var background = new SKPaint { Shader = glow };
        canvas.DrawPaint(background);
        // Keep the first 46% and the top 30% clear for the two posters and navigation.
        var bounds = SKRect.Create(890,330,928,522);
        using var edge = new SKPaint { Color = new SKColor(64,84,100), IsAntialias = true };
        canvas.DrawRoundRect(SKRect.Create(888,328,932,526),20,20,edge);
        using var clip = new SKRoundRect(bounds,18,18);
        canvas.ClipRoundRect(clip,SKClipOperation.Intersect,true);
        canvas.DrawBitmap(preview,bounds);
        using var jpeg = screen.Encode(SKEncodedImageFormat.Jpeg,90);
        return jpeg.ToArray();
    }
}

public sealed class NativeImages(NativeCards cards) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext c, ActionExecutionDelegate next)
    {
        var req = c.HttpContext.Request;
        if (req.Method == "GET" && req.Path.StartsWithSegments("/Items") && req.Query.TryGetValue("tag",out var tag) && tag.ToString().Length == 32)
        {
            var parts = req.Path.Value.Trim('/').Split('/');
            if (parts.Length is 4 or 5 && parts[0].Equals("Items",StringComparison.OrdinalIgnoreCase)
                && Guid.TryParse(parts[1],out var id) && parts[2].Equals("Images",StringComparison.OrdinalIgnoreCase)
                && (parts[3].Equals("Primary",StringComparison.OrdinalIgnoreCase) || parts[3].Equals("Thumb",StringComparison.OrdinalIgnoreCase) || parts[3].Equals("Banner",StringComparison.OrdinalIgnoreCase) || parts[3].Equals("Backdrop",StringComparison.OrdinalIgnoreCase))
                && (parts.Length == 4 || parts[4] == "0"))
            {
                try
                {
                    if (await cards.Read(id,tag.ToString(),req.HttpContext.RequestAborted) is byte[] data)
                    {
                        c.HttpContext.Response.Headers.CacheControl = "private, max-age=30";
                        c.Result = new FileContentResult(data,"image/jpeg");
                        return;
                    }
                }
                catch (Exception) when (!req.HttpContext.RequestAborted.IsCancellationRequested)
                { /* Let Jellyfin serve the existing poster on preview failure. */ }
            }
        }
        await next();
    }
}

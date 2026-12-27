using MediaBrowser.Common.Configuration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SkiaSharp;

namespace KPAX;

public sealed class Artwork(IApplicationPaths paths)
{
    private readonly string file = Path.Combine(paths.ConfigurationDirectoryPath,"kpax-library.jpg");
    public bool Custom => File.Exists(file);
    public byte[] Read()
    {
        try { return File.ReadAllBytes(file); }
        catch (FileNotFoundException) { return null; }
    }
    public void Reset() => File.Delete(file);
    public bool Save(byte[] data)
    {
        if (data is not {Length: > 0 and <= 4194304}) return false;
        using var buffer = SKData.CreateCopy(data);
        using var codec = SKCodec.Create(buffer);
        if (codec == null || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp)
            || codec.Info.Width > 4096 || codec.Info.Height > 4096 || (long)codec.Info.Width*codec.Info.Height > 12000000) return false;
        using var src = new SKBitmap(new SKImageInfo(codec.Info.Width,codec.Info.Height,SKColorType.Bgra8888,SKAlphaType.Premul));
        if (codec.GetPixels(src.Info,src.GetPixels()) != SKCodecResult.Success) return false;
        using var dest = new SKBitmap(1280,720);
        using var canvas = new SKCanvas(dest);
        canvas.Clear(SKColors.Black);
        float scale = Math.Max(1280f/src.Width,720f/src.Height);
        float w=src.Width*scale, h=src.Height*scale;
        canvas.DrawBitmap(src,SKRect.Create((1280-w)/2,(720-h)/2,w,h));
        using var encoded = dest.Encode(SKEncodedImageFormat.Jpeg,92);
        var tmp = file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try { File.WriteAllBytes(tmp,encoded.ToArray()); File.Move(tmp,file,true); }
        finally { File.Delete(tmp); }
        return true;
    }
}

[ApiController, Authorize, Route("Kpax")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class ArtworkController(Artwork art): ControllerBase
{
    [HttpGet("library-art")]
    public IActionResult ImageFile() => art.Read() is byte[] data ? File(data,"image/jpeg") : NoContent();

    [HttpGet("logo.jpg"),AllowAnonymous]
    public IActionResult Logo() => File(typeof(Plugin).Assembly.GetManifestResourceStream("KPAX.logo.jpg")!,"image/jpeg");

    [HttpGet("brand.png"),AllowAnonymous]
    public IActionResult Brand() => File(typeof(Plugin).Assembly.GetManifestResourceStream("KPAX.brand.png")!,"image/png");

    public record Selection(byte[] Image, bool Reset=false);

    [HttpPost("admin/library-art"), Authorize(Policy="RequiresElevation"), RequestSizeLimit(5600000)]
    public IActionResult Set(Selection input)
    {
        if (input.Reset && input.Image == null) art.Reset();
        else if (input.Reset || !art.Save(input.Image)) return BadRequest();
        return Ok(new { custom = art.Custom });
    }
}

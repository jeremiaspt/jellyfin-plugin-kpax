using Jellyfin.Api.Models.MediaInfoDtos;
using Microsoft.Extensions.Logging;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using MediaBrowser.Model.Plugins;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Builder;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Jellyfin.Api.Extensions;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Channels;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.MediaInfo;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;

namespace KPAX;

public sealed class Plugin : BasePlugin, IHasWebPages
{
    public IEnumerable<PluginPageInfo> GetPages() => [new PluginPageInfo {
        Name = "KpaxSettings", DisplayName = "KPAX.TV", EmbeddedResourcePath = "KPAX.admin.html"
    }];
    public Plugin(IApplicationPaths paths)
    {
        var asm = typeof(Plugin).Assembly;
        SetAttributes(asm.Location, Path.Combine(paths.PluginsPath, "KPAX.TV"), asm.GetName().Version!);
    }
    public override string Name => "KPAX.TV";
    public override Guid Id => new("aa270bb1-207a-402b-8340-b93738d72d69");
    public override string Description => "FREE e PRO para servidores autorizados.";
}

public sealed class Register : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection services, IServerApplicationHost host)
    {
        services.AddSingleton(new ServerIdentity(host.SystemId));
        services.AddSingleton<Gateway>();
        services.AddSingleton<Artwork>();
        services.AddSingleton<Visibility>();
        services.AddSingleton<NativeCards>();
        services.Configure<MvcOptions>(options => options.Filters.Add<NativeImages>());
        services.AddSingleton<PlaybackNotices>();
        services.AddSingleton(new ExternalTickets(TimeProvider.System));
        services.AddHostedService<ChannelPosters>();
        services.AddSingleton<TracearrSettings>();
        services.AddSingleton<LiveDetails>();
        services.AddHostedService<LiveDetails>(sp => sp.GetRequiredService<LiveDetails>());
        services.Configure<MvcOptions>(options => options.Filters.Add<TracearrSessions>());
        services.Configure<MvcOptions>(options => options.Filters.Add<VisibleItems>());
        services.AddSingleton<IChannel, Channels>();
        services.AddSingleton<IStartupFilter, WebMenu>();
        services.Configure<MvcOptions>(options => options.Filters.Add<Playback>());
    }
}

public record ServerIdentity(string Id);

public sealed class Gateway(IApplicationPaths paths, ServerIdentity server)
{
    private static readonly HttpClient Client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false
    }) { Timeout = TimeSpan.FromSeconds(9) };

    public record Settings(string Endpoint, string Secret);
    private string ConfigFile => Path.Combine(paths.ConfigurationDirectoryPath, "kpax-server.json");
    private static HttpClient PrivateClient(string fingerprint)
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false, UseCookies = false, UseProxy = false,
            ServerCertificateCustomValidationCallback = (_, cert, _, errors) =>
            {
                if (cert == null || (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) != 0 ||
                    !string.Equals(cert.GetCertHashString(HashAlgorithmName.SHA256), fingerprint, StringComparison.OrdinalIgnoreCase))
                    return false;
                using var chain = new X509Chain();
                chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
                chain.ChainPolicy.CustomTrustStore.Add(cert);
                chain.ChainPolicy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.1"));
                chain.ChainPolicy.DisableCertificateDownloads = true;
                chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
                return chain.Build(cert);
            }
        };
        return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(9) };
    }

    public bool Configured => File.Exists(ConfigFile);
    private readonly SemaphoreSlim enrollmentLock = new(1,1);
    private string PendingFile => ConfigFile + ".pending";
    public bool Pending => File.Exists(PendingFile);

    public async Task Forget(CancellationToken ct)
    {
        await enrollmentLock.WaitAsync(ct);
        try { File.Delete(PendingFile); File.Delete(ConfigFile); }
        finally { enrollmentLock.Release(); }
    }

    public async Task<(int Status, JsonElement Data)> Resume(CancellationToken ct)
    {
        await enrollmentLock.WaitAsync(ct);
        try
        {
            if (Configured || !Pending) return (409, default);
            var cfg = JsonSerializer.Deserialize<Settings>(await File.ReadAllTextAsync(PendingFile,ct));
            if (cfg == null) return (400, default);
            return await Send(Guid.Empty, "enroll", ct, candidate:cfg);
        }
        finally { enrollmentLock.Release(); }
    }

    public async Task<(int Status, JsonElement Data)> Enroll(string address, CancellationToken ct)
    {
        var parts = (address ?? "").Trim().Split('#');
        if (parts.Length > 2 || !Uri.TryCreate(parts[0], UriKind.Absolute, out var url)
            || url.Scheme != "https" || url.AbsolutePath != "/v1" || url.UserInfo.Length != 0
            || url.Query.Length != 0 || (parts.Length == 2 && !System.Text.RegularExpressions.Regex.IsMatch(
                parts[1], @"\A[0-9a-fA-F]{64}\z"))) return (400, default);
        await enrollmentLock.WaitAsync(ct);
        try
        {
            if (Configured) return (409, default);
            var suffix = parts.Length == 2 ? "." + parts[1] : "";
            Settings cfg = null;
            if (File.Exists(PendingFile))
            {
                cfg = JsonSerializer.Deserialize<Settings>(await File.ReadAllTextAsync(PendingFile,ct));
                if (cfg == null || cfg.Endpoint != url.AbsoluteUri || cfg.Secret == null || cfg.Secret.Length < 64 || cfg.Secret[64..] != suffix)
                    cfg = null;
            }
            if (cfg == null)
            {
                cfg = new Settings(url.AbsoluteUri, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)) + suffix);
                await Save(cfg, PendingFile, ct);
            }
            return await Send(Guid.Empty, "enroll", ct, candidate:cfg);
        }
        finally { enrollmentLock.Release(); }
    }

    public async Task<int> Complete(CancellationToken ct)
    {
        await enrollmentLock.WaitAsync(ct);
        try
        {
            if (Configured || !Pending) return 404;
            var cfg = JsonSerializer.Deserialize<Settings>(await File.ReadAllTextAsync(PendingFile,ct));
            var status = await ValidateAndSave(cfg,ct);
            if (status == 200) File.Delete(PendingFile);
            return status;
        }
        finally { enrollmentLock.Release(); }
    }

    public async Task<int> Activate(Settings input, CancellationToken ct)
    {
        await enrollmentLock.WaitAsync(ct);
        try
        {
            if (Configured) return 409;
            var status = await ValidateAndSave(input,ct);
            if (status == 200) File.Delete(PendingFile);
            return status;
        }
        finally { enrollmentLock.Release(); }
    }

    private async Task<int> ValidateAndSave(Settings input, CancellationToken ct)
    {
        if (input == null || string.IsNullOrEmpty(input.Endpoint) ||
            !Uri.TryCreate(input.Endpoint, UriKind.Absolute, out var url) ||
            url.UserInfo.Length != 0 || url.Query.Length != 0 || url.Fragment.Length != 0 ||
            url.AbsolutePath != "/v1" || url.Scheme != "https" ||
            !System.Text.RegularExpressions.Regex.IsMatch(input.Secret ?? "", @"\A[A-Za-z0-9_-]{32,160}(?:\.[0-9A-Fa-f]{64})?\z"))
            return 400;
        var check = await Send(Guid.Empty, "check", ct, candidate: input);
        if (check.Status != 200) return check.Status == 403 ? 403 : 503;
        if (check.Data.ValueKind != JsonValueKind.Object || !check.Data.TryGetProperty("approved", out var approved)
            || approved.ValueKind != JsonValueKind.True) return 403;
        await Save(input, ConfigFile, ct);
        return 200;
    }

    private static async Task Save(Settings input, string target, CancellationToken ct)
    {
        var tmp = target + "." + Guid.NewGuid().ToString("N");
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            await using (var stream = new FileStream(tmp, options))
                await JsonSerializer.SerializeAsync(stream, input, cancellationToken: ct);
            File.Move(tmp, target, true);
        }
        finally { File.Delete(tmp); }
    }

    public async Task<(int Status, JsonElement Data)> Send(Guid user, string action,
        CancellationToken ct, string device = "", Settings candidate = null, string origin = "")
    {
        try
        {
            var file = Path.Combine(paths.ConfigurationDirectoryPath, "kpax-server.json");
            var cfg = candidate ?? JsonSerializer.Deserialize<Settings>(await File.ReadAllTextAsync(file, ct));
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.Secret) || cfg.Secret.Length < 32 ||
                !Uri.TryCreate(cfg.Endpoint, UriKind.Absolute, out var url) ||
                !(url.Scheme == "https" || (url.Scheme == "http" && url.Host == "127.0.0.1")))
                return (503, default);
            var body = JsonSerializer.Serialize(new { server = server.Id, uid = user.ToString("N"), action, device, origin });
            using var request = new HttpRequestMessage(HttpMethod.Post, url);
            var parts = cfg.Secret.Split('.');
            if (parts.Length > 2 || (parts.Length == 2 && url.Scheme != "https")) return (400, default);
            using var privateClient = parts.Length == 2 ? PrivateClient(parts[1]) : null;
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", parts[0]);
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            using var response = await (privateClient ?? Client).SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) return ((int)response.StatusCode, default);
            return (200, JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync(ct)));
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or JsonException
            or TaskCanceledException or CryptographicException or UnauthorizedAccessException or FormatException)
        {
            return (503, default);
        }
    }
}

[ApiController, Authorize(Policy = "RequiresElevation"), Route("Kpax/admin")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SettingsController(Gateway gateway, ServerIdentity server) : ControllerBase
{
    public record TracearrOption(bool Enabled);

    [HttpGet("tracearr")]
    public IActionResult GetTracearr([FromServices] TracearrSettings settings)
        => Ok(new { enabled=settings.Enabled });

    [HttpPost("tracearr"), RequestSizeLimit(256)]
    public IActionResult SetTracearr([FromBody] TracearrOption input, [FromServices] TracearrSettings settings)
    {
        settings.Set(input.Enabled);
        return GetTracearr(settings);
    }

    [HttpGet("status")]
    public async Task<IActionResult> State()
    {
        var active = false;
        var unavailable = false;
        if (gateway.Configured)
        {
            var r = await gateway.Send(Guid.Empty, "check", HttpContext.RequestAborted);
            unavailable = r.Status >= 500 || r.Status == 429;
            active = r.Status == 200 && r.Data.ValueKind == JsonValueKind.Object &&
                r.Data.TryGetProperty("approved", out var approved) && approved.ValueKind == JsonValueKind.True;
        }
        return Ok(new { serverId = server.Id, configured = gateway.Configured, active, unavailable, pending = gateway.Pending });
    }

    public record Enrollment(string Address);

    [HttpPost("enroll"), RequestSizeLimit(2048)]
    public async Task<IActionResult> Enroll([FromBody] Enrollment input)
    {
        var r = await gateway.Enroll(input.Address, HttpContext.RequestAborted);
        return EnrollmentResult(r);
    }

    public record Confirmation(bool Confirm);

    [HttpPost("resume"), Consumes("application/json")]
    public async Task<IActionResult> Resume([FromBody] Confirmation input)
    {
        if (!input.Confirm) return BadRequest();
        return EnrollmentResult(await gateway.Resume(HttpContext.RequestAborted));
    }

    private IActionResult EnrollmentResult((int Status, JsonElement Data) r)
    {
        if (r.Status != 200) return StatusCode(r.Status);
        if (r.Data.ValueKind != JsonValueKind.Object ||
            !r.Data.TryGetProperty("code",out var code) || code.ValueKind != JsonValueKind.String ||
            !System.Text.RegularExpressions.Regex.IsMatch(code.GetString(), @"\AKPS-[A-F0-9]{12}\z") ||
            !r.Data.TryGetProperty("seconds",out var seconds) || seconds.ValueKind != JsonValueKind.Number ||
            !seconds.TryGetInt32(out var ttl) || ttl is < 1 or > 600) return StatusCode(502);
        return Ok(new { code = code.GetString(), seconds = ttl });
    }

    [HttpPost("complete")]
    public async Task<IActionResult> Complete()
    {
        var status = await gateway.Complete(HttpContext.RequestAborted);
        if (status != 200) return StatusCode(status);
        return await State();
    }

    [HttpPost("activate"), RequestSizeLimit(2048)]
    public async Task<IActionResult> Activate([FromBody] Gateway.Settings settings)
    {
        int status = await gateway.Activate(settings, HttpContext.RequestAborted);
        if (status != 200) return StatusCode(status);
        return await State();
    }

    [HttpPost("forget")]
    public async Task<IActionResult> Forget()
    {
        await gateway.Forget(HttpContext.RequestAborted);
        return await State();
    }
}

[ApiController, Authorize, Route("Kpax")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AccountController(Gateway gateway, Visibility visibility) : ControllerBase
{
    private async Task<IActionResult> Run(string action)
    {
        var id = User.GetUserId();
        if (id == Guid.Empty) return Unauthorized();
        var result = await gateway.Send(id, action, HttpContext.RequestAborted);
        visibility.Forget(id);
        return result.Status == 200 ? Ok(result.Data) : StatusCode(result.Status);
    }

    [HttpGet("account")] public Task<IActionResult> Account() => Run("account");
    [HttpPost("pair")] public Task<IActionResult> Pair() => Run("pair");
    [HttpPost("unlink")] public Task<IActionResult> Unlink() => Run("unlink");
    [HttpGet("preview/{channel}")]
    public async Task<IActionResult> Preview(string channel)
    {
        if(channel is not ("free" or "pro")) return NotFound();
        var uid = User.GetUserId();
        if(uid == Guid.Empty || !(await visibility.Get(uid,HttpContext.RequestAborted)).Allows(channel))
            return NotFound();
        var r = await gateway.Send(uid, "preview-" + channel, HttpContext.RequestAborted);
        if(r.Status != 200 || r.Data.ValueKind != JsonValueKind.Object) return StatusCode(503);
        if(!r.Data.TryGetProperty("image",out var image) || image.ValueKind != JsonValueKind.String ||
           image.GetString().Length > 1400000 || !image.TryGetBytesFromBase64(out var bytes) || bytes.Length < 4)
            return NoContent();
        var mime = bytes[0]==255 && bytes[1]==216 ? "image/jpeg" :
            bytes[0]==137 && bytes[1]==80 ? "image/png" : null;
        if(mime == null) return NoContent();
        Response.Headers["X-KPAX-Live"] = r.Data.TryGetProperty("live",out var live) &&
            live.ValueKind == JsonValueKind.True ? "1" : "0";
        if (Response.Headers["X-KPAX-Live"] == "1" &&
            r.Data.TryGetProperty("mediaOrigin", out var media) && media.ValueKind == JsonValueKind.String &&
            Uri.TryCreate(media.GetString(), UriKind.Absolute, out var origin) &&
            MediaOrigin.Allows(channel,origin) && origin.PathAndQuery == "/" && origin.Fragment == "")
            Response.Headers["X-KPAX-Media-Origin"] = origin.GetLeftPart(UriPartial.Authority);
        return File(bytes,mime);
    }
    [AllowAnonymous, HttpGet("sports.jpg")]
    public IActionResult Sports() => File(typeof(Plugin).Assembly.GetManifestResourceStream("KPAX.sports.jpg")!, "image/jpeg");

    [AllowAnonymous, HttpGet("BebasNeue.ttf")]
    public IActionResult FontFile() => File(typeof(Plugin).Assembly.GetManifestResourceStream("KPAX.BebasNeue.ttf")!, "font/ttf");

    [AllowAnonymous, HttpGet("OFL.txt")]
    public IActionResult FontLicense() => File(typeof(Plugin).Assembly.GetManifestResourceStream("KPAX.OFL.txt")!, "text/plain");

    [AllowAnonymous, HttpGet("menu.js")]
    public IActionResult Menu() => File(typeof(Plugin).Assembly.GetManifestResourceStream("KPAX.menu.js")!, "application/javascript");
}

public sealed class Channels(Visibility visibility, Artwork art) : IChannel, IHasCacheKey
{
    public string Name => "KPAX.TV";
    public string Description => "Canais em direto com associação ao Discord.";
    public string DataVersion => "4";
    public string HomePageUrl => string.Empty;
    public ChannelParentalRating ParentalRating => ChannelParentalRating.UsPG13;
    private Access Rights(string userId) => Guid.TryParse(userId, out var uid) && uid != Guid.Empty
        ? visibility.Get(uid, CancellationToken.None).ConfigureAwait(false).GetAwaiter().GetResult() : default;
    public bool IsEnabledFor(string userId) => string.IsNullOrEmpty(userId) || Rights(userId).Any;
    // Jellyfin reconciles channel items globally. Keep its inventory stable across users.
    public string GetCacheKey(string userId) => "kpax-inventory-v4";
    public InternalChannelFeatures GetChannelFeatures() => new()
    {
        MediaTypes = [ChannelMediaType.Video], ContentTypes = [ChannelMediaContentType.Clip]
    };
    public IEnumerable<ImageType> GetSupportedChannelImages() => [ImageType.Primary];
    public Task<DynamicImageResponse> GetChannelImage(ImageType type, CancellationToken ct)
        => Task.FromResult(type != ImageType.Primary ? new DynamicImageResponse() : new DynamicImageResponse {
            HasImage=true, Format=MediaBrowser.Model.Drawing.ImageFormat.Jpg,
            Stream=art.Read() is byte[] data ? new MemoryStream(data) :
                typeof(Plugin).Assembly.GetManifestResourceStream("KPAX.logo.jpg")
        });
    public Task<ChannelItemResult> GetChannelItems(InternalChannelItemQuery query, CancellationToken ct)
    {
        var items = new List<ChannelItemInfo>();
        {
            foreach (var channel in new[] { "free", "pro" })
            {

                items.Add(new ChannelItemInfo {
                    Id = "kpax-tv-" + channel, Name = "KPAX.TV " + channel.ToUpperInvariant(),
                    Type = ChannelItemType.Media, MediaType = ChannelMediaType.Video,
                    ContentType = ChannelMediaContentType.Clip, IsLiveStream = true,
                    MediaSources = [new MediaSourceInfo {
                        Id = "kpax-tv-" + channel,
                        Path = "https://kpax.invalid/" + channel + ".m3u8", Protocol = MediaProtocol.Http,
                        Container = "m3u8", IsInfiniteStream = true, SupportsDirectPlay = false,
                        SupportsDirectStream = false, SupportsTranscoding = true
                    }]
                });
            }
        }
        return Task.FromResult(new ChannelItemResult { Items = items, TotalRecordCount = items.Count });
    }
}

internal static class MediaOrigin
{
    // Pin each HTTPS host independently. The pins are public integrity checks, not secrets.
    internal static bool Allows(string channel, Uri url)
    {
        if (url.Scheme != "https" || !url.IsDefaultPort || url.UserInfo.Length != 0 ||
            url.HostNameType != UriHostNameType.Dns) return false;
        var expected = channel switch
        {
            "free" => "F204B52C1081B99A94A30155C17E168F538540D8F35158B036132BEB6FF44ABB",
            "pro" => "9DA8EC07F8DE6BF14469E239B7939EC31EB7973EB12821B2DD3F6D6657A8D8F2",
            _ => null
        };
        return expected != null && Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url.IdnHost))) == expected;
    }
}

public sealed class Playback(ILibraryManager library, Gateway gateway, PlaybackNotices notices, LiveDetails details, ExternalTickets tickets, ILogger<Playback> logger) : IAsyncActionFilter
{
    // Keep the Jellyfin token on a relative, same-server URL. Only the authenticated
    // master request can obtain a separate stream grant from the gateway.
    internal static MediaSourceInfo LegacyHls(MediaSourceInfo source,Guid id,string session,string device,string token,string agent)
    {
        var sourceId = string.IsNullOrWhiteSpace(source.Id) ? id.ToString("N") : source.Id;
        var query = Microsoft.AspNetCore.Http.QueryString.Create(new Dictionary<string,string> {
            ["mediaSourceId"]=sourceId, ["playSessionId"]=session ?? "",
            ["deviceId"]=device ?? "", ["api_key"]=token
        });
        return new MediaSourceInfo {
            Id=sourceId, Name=source.Name, Path=source.Path, Protocol=source.Protocol,
            // Jellyfin Web 10.10.7 uses native HLS on webOS. Only the master
            // is local; the TV fetches media directly from the authorized HTTPS origin.
            IsRemote=IsLgTv(agent),
            Container="m3u8", IsInfiniteStream=true, MediaStreams=source.MediaStreams,
            SupportsDirectPlay=false, SupportsDirectStream=false, SupportsTranscoding=true,
            TranscodingContainer="ts", TranscodingSubProtocol=Jellyfin.Data.Enums.MediaStreamProtocol.hls,
            TranscodingUrl=$"/Videos/{id:N}/master.m3u8{query}"
        };
    }

    private static string NormalizeOrigin(string input)
    {
        if (!Uri.TryCreate(input, UriKind.Absolute, out var u) || u.UserInfo.Length != 0 ||
            u.Scheme is not ("http" or "https") || string.IsNullOrEmpty(u.Host)) return "";
        var host = u.IdnHost.ToLowerInvariant();
        if (u.HostNameType == UriHostNameType.IPv6) host = "[" + host + "]";
        return u.Scheme + "://" + host + (u.IsDefaultPort ? "" : ":" + u.Port);
    }

    // Media3 rejects HTTP -> HTTPS redirects. Serve a master locally so the player
    // opens Owncast's first rendition directly, with its own IP and no Jellyfin headers.
    private static bool IsLgTv(string agent) =>
        agent.Contains("Web0S", StringComparison.OrdinalIgnoreCase) ||
        agent.Contains("webOS.TV", StringComparison.OrdinalIgnoreCase) ||
        agent.Contains("LG Smart TV", StringComparison.OrdinalIgnoreCase) ||
        agent.Contains("NetCast", StringComparison.OrdinalIgnoreCase) ||
        (agent.Contains("webOS", StringComparison.OrdinalIgnoreCase) &&
         agent.Contains("SmartTV", StringComparison.OrdinalIgnoreCase));

    internal static IActionResult Playlist(string agent, Uri approved, JsonElement format, bool direct, Guid itemId)
    {
        var lg = IsLgTv(agent);
        if (!direct && !lg && !agent.StartsWith("Jellyfin for Android/", StringComparison.OrdinalIgnoreCase))
            return new RedirectResult(approved.AbsoluteUri);

        int bandwidth = format.ValueKind == JsonValueKind.Object &&
            format.TryGetProperty("bitrate", out var rate) && rate.ValueKind == JsonValueKind.Number &&
            rate.TryGetInt32(out var value) && value > 0 ? value : 8000000;
        // Android 2.7.3 derives its cache key from a UUID path component,
        // including on relative segment requests. Keep the signed ticket intact.
        var variant = new Uri(approved, direct || lg ? "0/stream.m3u8" : $"{itemId:N}/0/stream.m3u8");
        return new ContentResult
        {
            ContentType = "application/vnd.apple.mpegurl",
            Content = $"#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH={bandwidth}\n{variant.AbsoluteUri}\n"
        };
    }

    internal static bool IsStaticVideo(string path, string method, string flag, Guid itemId)
    {
        if (method is not ("GET" or "HEAD") || !string.Equals(flag, "true", StringComparison.OrdinalIgnoreCase))
            return false;
        var parts = path.TrimEnd('/').Split('/');
        return parts.Length >= 4 && parts[^3].Equals("Videos", StringComparison.OrdinalIgnoreCase)
            && Guid.TryParse(parts[^2], out var video) && video == itemId
            && parts[^1].Equals("stream", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsExternal(PlaybackInfoDto dto) =>
        dto?.DeviceProfile?.Name == "Jellyfin for Android External Player";

    internal static bool PrepareExternal(PlaybackInfoResponse data, Guid id)
    {
        if (data == null || data.ErrorCode != null || string.IsNullOrEmpty(data.PlaySessionId)
            || data.MediaSources.Count != 1) return false;
        // The Android bridge copies the source ID into its Videos/stream URL.
        // Advertise that stream, never the channel's internal placeholder as direct play.
        var source = data.MediaSources[0];
        if (string.IsNullOrWhiteSpace(source.Id)) source.Id = id.ToString("N");
        source.Container = "m3u8";
        source.IsInfiniteStream = true;
        source.SupportsDirectPlay = false;
        source.SupportsDirectStream = true;
        source.SupportsTranscoding = false;
        source.TranscodingUrl = null;
        return true;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        var path = http.Request.Path.Value ?? "";
        if (!context.ActionArguments.TryGetValue("itemId", out var value) || value is not Guid id)
        { await next(); return; }
        var direct = IsStaticVideo(path, http.Request.Method, http.Request.Query["static"].ToString(), id);
        context.ActionArguments.TryGetValue("playbackInfoDto", out var body);
        var info = path.TrimEnd('/').EndsWith("/PlaybackInfo", StringComparison.OrdinalIgnoreCase);
        var external = info && IsExternal(body as PlaybackInfoDto);
        if (!info && !direct && !path.EndsWith("/master.m3u8", StringComparison.OrdinalIgnoreCase))
        { await next(); return; }
        var item = library.GetItemById(id);
        if (item == null || item.ChannelId == Guid.Empty ||
            item.ExternalId is not ("kpax-tv-free" or "kpax-tv-pro") ||
            library.GetItemById(item.ChannelId)?.Name != "KPAX.TV")
        { await next(); return; }
        http.Response.Headers.CacheControl = "no-store";
        var user = http.User.GetUserId();
        var channel = item.ExternalId.Substring(8);
        var sourceKey = http.Request.Query["mediaSourceId"].ToString();
        ExternalTickets.Grant grant = null;
        if (direct && sourceKey.StartsWith(ExternalTickets.Prefix, StringComparison.Ordinal))
        {
            grant = tickets.Redeem(sourceKey, http.Request.Query["playSessionId"].ToString(),
                id, channel, http.Connection.RemoteIpAddress, user, http.Request.Method);
            if (grant == null)
            {
                logger.LogInformation("KPAX {Channel} external request rejected", channel);
                context.Result = new UnauthorizedResult();
                return;
            }
            // Only the KPAX gateway call below uses the delegated identity.
            user = grant.User;
            http.Response.Headers["Referrer-Policy"] = "no-referrer";
        }
        if (user == Guid.Empty) { context.Result = new UnauthorizedResult(); return; }
        if (external)
        {
            // A channel has just one source. The SDK can send the item UUID instead
            // of the source ID. Let Jellyfin select the source and enforce access.
            ((PlaybackInfoDto)body).MediaSourceId = null;
            context.ActionArguments["mediaSourceId"] = null;
            var response = await next();
            bool ready = false;
            if (response.Exception == null && response.Result is ObjectResult
                { Value: PlaybackInfoResponse data, StatusCode: null or 200 } && PrepareExternal(data, id))
            {
                var key = tickets.Issue(user, http.User.GetDeviceId(), id, channel,
                    data.PlaySessionId, http.Connection.RemoteIpAddress);
                if (key == null) response.Result = new StatusCodeResult(503);
                else
                {
                    data.MediaSources[0].Id = key;
                    ready = true;
                }
            }
            logger.LogInformation("KPAX {Channel} Android external source ready={Ready}", channel, ready);
            return;
        }
        if (info)
        {
            var response = await next();
            if (response.Result is ObjectResult { Value: PlaybackInfoResponse { ErrorCode: null } data }
                && data.MediaSources.Count == 1 && data.MediaSources[0].SupportsTranscoding
                && http.User.GetToken() is { Length: > 0 } token)
            {
                data.MediaSources = [LegacyHls(data.MediaSources[0],id,data.PlaySessionId,http.User.GetDeviceId(),token,http.Request.Headers.UserAgent.ToString())];
            }
            return;
        }
        // Probing the playlist must not displace a running session.
        if (http.Request.Method == "HEAD")
        {
            http.Response.ContentType = "application/vnd.apple.mpegurl";
            context.Result = new OkResult();
            return;
        }
        // Forward the browser origin only, never the path, query, credentials or Jellyfin token.
        var request = http.Request;
        var origin = new[] { request.Headers.Origin.ToString(), request.Headers.Referer.ToString(),
            request.Scheme + "://" + request.Host.Value }
            .Select(NormalizeOrigin).FirstOrDefault(o => o.Length > 0) ?? "";
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted);
        limit.CancelAfter(TimeSpan.FromSeconds(6));
        var result = await gateway.Send(user, channel, limit.Token,
            grant?.Device ?? request.Query["deviceId"].ToString(), origin: origin);
        if (result.Status == 200 && result.Data.ValueKind == JsonValueKind.Object
            && result.Data.TryGetProperty("location", out var location) && location.ValueKind == JsonValueKind.String
            && Uri.TryCreate(location.GetString(), UriKind.Absolute, out var url) && url.Scheme == "https"
            && MediaOrigin.Allows(channel, url)
            && url.Query == "" && url.Fragment == ""
            && System.Text.RegularExpressions.Regex.IsMatch(url.AbsolutePath,
                "^/jf-" + channel + "/[a-f0-9]{64}/stream[.]m3u8$"))
        {
            if (result.Data.TryGetProperty("streamFormat",out var format)) details.Read(channel,format);
            if (result.Data.TryGetProperty("playback", out var reference) &&
                reference.ValueKind == JsonValueKind.String && reference.GetString() is { Length: 32 } ticket)
                notices.Start(user, grant?.Device ?? http.User.GetDeviceId(), id, channel, ticket);
            context.Result = Playlist(request.Headers.UserAgent.ToString(), url, format, direct, id);
            logger.LogInformation("KPAX {Channel} HLS route={Route}", channel,
                grant != null ? "external" : direct ? "static" : context.Result is RedirectResult ? "redirect" :
                IsLgTv(request.Headers.UserAgent.ToString()) ? "lg" : "android");
        }
        else
        {
            var status = result.Status switch
            {
                401 or 403 or 409 or 429 => result.Status,
                200 => 502,
                _ => 503
            };
            if (status is 503 or 429) http.Response.Headers.RetryAfter = "8";
            context.Result = new ObjectResult(new ProblemDetails
            {
                Status = status,
                Title = status switch
                {
                    409 => "Canal sem transmissão neste momento.",
                    401 or 403 => "Sem autorização para este canal.",
                    429 => "Demasiados pedidos. Tenta novamente dentro de alguns segundos.",
                    _ => "Serviço temporariamente indisponível. Tenta novamente dentro de alguns segundos."
                }
            }) { StatusCode = status };
        }
    }
}

public sealed class WebMenu : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(async (http, run) =>
        {
            var request = http.Request;
            var path = request.Path.Value ?? "";
            var isWebEntry = path.EndsWith("/web/index.html", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith("/web/", StringComparison.OrdinalIgnoreCase);
            if (request.Method != "GET" || !isWebEntry
                || request.Headers.ContainsKey("Range"))
            {
                await run();
                return;
            }
            request.Headers.Remove("Accept-Encoding");
            request.Headers.Remove("If-None-Match");
            request.Headers.Remove("If-Modified-Since");
            var response = http.Response;
            var original = response.Body;
            using var buffer = new MemoryStream();
            try
            {
                response.Body = buffer;
                await run();
            }
            finally { response.Body = original; }
            var data = buffer.ToArray();
            if (!response.HasStarted && response.StatusCode == 200 &&
                response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true &&
                !response.Headers.ContainsKey("Content-Encoding"))
            {
                var html = Encoding.UTF8.GetString(data);
                const string script = "<script defer src=\"../Kpax/menu.js?v=1.2.0.15\"></script>";
                data = Encoding.UTF8.GetBytes(html.Replace("</head>", script + "</head>", StringComparison.OrdinalIgnoreCase));
                response.Headers.Remove("ETag");
                response.Headers.CacheControl = "no-store";
                response.ContentLength = data.Length;
            }
            await original.WriteAsync(data, http.RequestAborted);
        });
        next(app);
    };
}

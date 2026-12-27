using System.Text.Json;
using System.Text.Json.Nodes;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;

namespace KPAX;

public sealed class TracearrSettings(IApplicationPaths paths)
{
    private readonly string file = Path.Combine(paths.ConfigurationDirectoryPath,"kpax-tracearr.enabled");
    public bool Enabled => File.Exists(file);
    public void Set(bool enabled)
    {
        if (enabled) File.WriteAllText(file,"1");
        else File.Delete(file);
    }
}

// Only change the serialized response, never the objects in Jellyfin's session manager.
public sealed class TracearrSessions(TracearrSettings settings, ILibraryManager library, LiveDetails details,
    IOptions<JsonOptions> options, ILogger<TracearrSessions> logger) : IAsyncResultFilter
{
    public async Task OnResultExecutionAsync(ResultExecutingContext c, ResultExecutionDelegate next)
    {
        var req=c.HttpContext.Request;
        if (req.Method=="GET" && string.Equals(req.Path.Value?.TrimEnd('/'),"/Sessions",StringComparison.OrdinalIgnoreCase)
            && c.HttpContext.User.Identity?.IsAuthenticated==true && c.Result is ObjectResult r
            && r.Value is IEnumerable<SessionInfoDto> sessions && settings.Enabled)
        {
            var auth=req.Headers.Authorization.ToString();
            if (auth.StartsWith("MediaBrowser ",StringComparison.OrdinalIgnoreCase)
                && auth.Contains("Client=\"Tracearr\"",StringComparison.OrdinalIgnoreCase)
                && auth.Contains("DeviceId=\"tracearr-server\"",StringComparison.OrdinalIgnoreCase))
            {
                try { Project(r,sessions.ToArray()); }
                catch(Exception ex) { logger.LogDebug("KPAX Tracearr projection skipped ({Type})",ex.GetType().Name); }
            }
        }
        await next();
    }

    private void Project(ObjectResult result, SessionInfoDto[] rows)
    {
        JsonArray output=null;
        for(int i=0;i<rows.Length;i++)
        {
            var dto=rows[i].NowPlayingItem;
            if(dto?.Name is not ("KPAX.TV FREE" or "KPAX.TV PRO") || dto.Id==Guid.Empty) continue;
            var item=library.GetItemById(dto.Id);
            if(item?.ExternalId is not ("kpax-tv-free" or "kpax-tv-pro") || item.ChannelId==Guid.Empty
                || library.GetItemById(item.ChannelId)?.Name!="KPAX.TV") continue;
            output ??= JsonSerializer.SerializeToNode(rows,options.Value.JsonSerializerOptions)!.AsArray();
            var video=output[i]?["NowPlayingItem"]?.AsObject();
            if(video==null) continue;
            video["Type"]="TvChannel";
            video["ChannelName"]=dto.Name;
            video["ChannelId"]=video["Id"]?.DeepClone();
            video.Remove("ExtraType");
            details.Apply(item.ExternalId.Substring(8),rows[i].Id,dto.Id,output[i].AsObject(),video);
        }
        if(output!=null)
        {
            result.DeclaredType=typeof(JsonArray);
            result.Value=output;
        }
    }
}

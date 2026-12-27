using System.Collections.Concurrent;
using MediaBrowser.Controller.Session;
using Microsoft.Extensions.Caching.Memory;
using Jellyfin.Api.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MediaBrowser.Model.Session;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace KPAX;

public sealed class PlaybackNotices(ISessionManager sessions, Gateway gateway, LiveDetails details,
    IHostApplicationLifetime lifetime, ILogger<PlaybackNotices> logger)
{
    private readonly ConcurrentDictionary<(Guid,string,string),string> active = new();

    private readonly MemoryCache web = new(new MemoryCacheOptions { SizeLimit = 1024 });
    public string Poll(Guid user, string device)
    {
        web.Set((user,device,"web"),true,new MemoryCacheEntryOptions().SetSize(1)
            .SetAbsoluteExpiration(TimeSpan.FromSeconds(15)));
        var key=(user,device,"message");
        if (!web.TryGetValue(key,out string text)) return "";
        web.Remove(key);
        return text;
    }

    private readonly SemaphoreSlim batchLock = new(1,1);
    private long nextPoll;
    private HashSet<string> replaced = new();
    private async Task<bool> IsReplaced(string reference, CancellationToken ct)
    {
        await batchLock.WaitAsync(ct);
        try
        {
            if (Environment.TickCount64 >= nextPoll)
            {
                var response = await gateway.Send(Guid.Empty,"watch-batch",ct);
                replaced.Clear();
                if (response.Status==200 && response.Data.TryGetProperty("formats",out var formats)
                    && formats.ValueKind==System.Text.Json.JsonValueKind.Object)
                    foreach (var pair in formats.EnumerateObject()) details.Read(pair.Name,pair.Value);
                if (response.Status == 200 && response.Data.TryGetProperty("replaced",out var refs)
                    && refs.ValueKind == System.Text.Json.JsonValueKind.Array)
                    foreach (var entry in refs.EnumerateArray()) replaced.Add(entry.GetString());
                nextPoll = Environment.TickCount64 + 3500;
            }
            return replaced.Contains(reference);
        }
        finally { batchLock.Release(); }
    }

    public void Start(Guid user, string device, Guid item, string channel, string reference)
    {
        if (string.IsNullOrEmpty(device)) return;
        active[(user,device,channel)] = reference;
        _ = Monitor(user,device,item,channel,reference);
    }

    private async Task Monitor(Guid user, string device, Guid item, string channel, string reference)
    {
        var key=(user,device,channel);
        bool Current() => active.TryGetValue(key,out var value) && value==reference;
        var ct=lifetime.ApplicationStopping;
        try
        {
            int idle=0;
            while(Current())
            {
                await Task.Delay(TimeSpan.FromSeconds(4),ct);
                if (!Current()) break;
                var session=sessions.Sessions.FirstOrDefault(x=>x.DeviceId==device && x.UserId==user);
                if (session==null || (session.NowPlayingItem!=null && session.NowPlayingItem.Id!=item)) break;
                idle=session.NowPlayingItem==null ? idle+1 : 0;
                if(idle>3) break;
                if (!await IsReplaced(reference,ct)) continue;
                if (Current() && session.UserId==user &&
                    (session.NowPlayingItem==null || session.NowPlayingItem.Id==item))
                {
                    string text="O canal "+channel.ToUpperInvariant()+" foi aberto noutro leitor. Só é permitida uma transmissão Jellyfin deste canal por conta Discord, mesmo em servidores diferentes.";
                    if (web.TryGetValue((user,device,"web"),out _))
                    {
                        web.Set((user,device,"message"),text,new MemoryCacheEntryOptions().SetSize(1)
                            .SetAbsoluteExpiration(TimeSpan.FromSeconds(25)));
                        break;
                    }
                    await sessions.SendMessageCommand(session.Id,session.Id,new MessageCommand {
                        Header="KPAX.TV · Sessão encerrada",
                        Text=text,
                        TimeoutMs=35000
                    },ct);
                }
                break;
            }
        }
        catch(OperationCanceledException) { }
        catch(Exception ex) { logger.LogDebug("KPAX notification unavailable ({Type})",ex.GetType().Name); }
        finally { active.TryRemove(new KeyValuePair<(Guid,string,string),string>(key,reference)); }
    }
}

[ApiController, Authorize, Route("Kpax/notice")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class PlaybackNoticeController(PlaybackNotices notices) : ControllerBase
{
    [HttpGet]
    public IActionResult Get()
    {
        var user=User.GetUserId();
        var device=User.GetDeviceId();
        if (user==Guid.Empty || string.IsNullOrEmpty(device)) return Unauthorized();
        return Ok(new { message=notices.Poll(user,device) });
    }
}

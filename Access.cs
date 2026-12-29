using System.Text.Json;
using Jellyfin.Api.Extensions;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Querying;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Caching.Memory;

namespace KPAX;

public readonly record struct Access(bool Free, bool Pro)
{
    public bool Any => Free || Pro;
    public bool Allows(string ch) => ch == "free" ? Free : ch == "pro" && Pro;
    public static Access Parse(JsonElement data)
    {
        bool Flag(string key) => data.ValueKind == JsonValueKind.Object &&
            data.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.True;
        return Flag("linked") && Flag("fresh") ? new(Flag("free"), Flag("pro")) : default;
    }
}

public sealed class Visibility(Gateway gateway)
{
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 1024 });
    private readonly Dictionary<Guid, Task<Access>> pending = new();
    public void Forget(Guid uid)
    {
        lock (pending) { pending.Remove(uid); cache.Remove(uid); }
    }

    public Task<Access> Get(Guid uid, CancellationToken ct)
    {
        if(uid == Guid.Empty) return Task.FromResult(default(Access));
        Task<Access> task;
        lock (pending)
        {
            if(cache.TryGetValue(uid, out Access value)) return Task.FromResult(value);
            if(!pending.TryGetValue(uid, out task))
            {
                var source = new TaskCompletionSource<Access>(TaskCreationOptions.RunContinuationsAsynchronously);
                pending[uid] = task = source.Task;
                _ = Load(uid, source);
            }
        }
        return task.WaitAsync(ct);
    }

    private async Task Load(Guid uid, TaskCompletionSource<Access> source)
    {
        // Only visibility is shared. Each playback still requires its own gateway grant.
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            var result = await gateway.Send(uid, "account", limit.Token).ConfigureAwait(false);
            var value = result.Status == 200 ? Access.Parse(result.Data) : default;
            lock (pending)
            {
                if(pending.GetValueOrDefault(uid) != source.Task) value = default;
                else cache.Set(uid, value, new MemoryCacheEntryOptions().SetSize(1)
                    .SetAbsoluteExpiration(TimeSpan.FromSeconds(result.Status == 200 ? 10 : 2)));
            }
            source.TrySetResult(value);
        }
        catch (Exception ex) { source.TrySetException(ex); }
        finally
        {
            lock (pending)
                if(pending.GetValueOrDefault(uid) == source.Task) pending.Remove(uid);
        }
    }
}

// Permissions are applied before sending a list to the client, even on a channel cache hit.
public sealed class VisibleItems(Visibility visibility, ILibraryManager library, NativeCards cards) : IAsyncResultFilter
{
    // Android TV's ItemLauncher fetches the original item by ID on OK for
    // LiveTvChannel rows. Never change that second request or a playback queue.
    internal static bool IsTvGrid(string client, string path, bool single, bool byIds) =>
        !single && !byIds && path.EndsWith("/Items", StringComparison.OrdinalIgnoreCase) &&
        (client.Equals("Jellyfin for Android TV", StringComparison.OrdinalIgnoreCase) ||
         client.Equals("Jellyfin for Android TV (debug)", StringComparison.OrdinalIgnoreCase));

    internal static void ApplyTvCard(BaseItemDto dto, string tier, Access access)
    {
        if (access.Allows(tier) && dto.Type == Jellyfin.Data.Enums.BaseItemKind.Video && dto.IsFolder != true)
            dto.Type = Jellyfin.Data.Enums.BaseItemKind.TvChannel;
    }

    public async Task OnResultExecutionAsync(ResultExecutingContext c, ResultExecutionDelegate next)
    {
        if(c.Result is not ObjectResult result || c.HttpContext.User.Identity?.IsAuthenticated != true)
        { await next(); return; }
        var query = result.Value as QueryResult<BaseItemDto>;
        var single = result.Value as BaseItemDto;
        var items = single != null ? new[] { single } : query?.Items ?? (result.Value as IReadOnlyList<BaseItemDto>)?.ToArray();
        if(items == null) { await next(); return; }
        string Identify(BaseItemDto dto)
        {
            if(dto == null || dto.Id == Guid.Empty) return "";
            if(dto.Type.ToString() == "Channel" && dto.Name == "KPAX.TV") return "library";
            if(dto.Name is not ("KPAX.TV FREE" or "KPAX.TV PRO")) return "";
            var item = library.GetItemById(dto.Id);
            if(item == null || item.ChannelId == Guid.Empty ||
                library.GetItemById(item.ChannelId)?.Name != "KPAX.TV") return "";
            return item.ExternalId switch { "kpax-tv-free" => "free", "kpax-tv-pro" => "pro", _ => "" };
        }
        var rows = items.Select(i => (item:i, key:Identify(i))).ToArray();
        if(!rows.Any(r => r.key.Length > 0)) { await next(); return; }
        var access = await visibility.Get(c.HttpContext.User.GetUserId(), c.HttpContext.RequestAborted);
        foreach (var row in rows)
        {
            if (row.key is not ("free" or "pro") || row.item.UserData is not { } data) continue;
            data.Played = false;
            data.PlayCount = 0;
            data.LastPlayedDate = null;
            data.PlaybackPositionTicks = 0;
            data.PlayedPercentage = null;
        }
        var path = c.HttpContext.Request.Path.Value?.TrimEnd('/') ?? "";
        var prioritize = path.EndsWith("/Views",StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith("/UserViews",StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith("/Channels",StringComparison.OrdinalIgnoreCase);
        var filtered = rows.Where(r => r.key == "" || (r.key == "library" ? access.Any : access.Allows(r.key)))
            .OrderByDescending(r => prioritize && r.key == "library")
            .Select(r => r.item).ToArray();
        var client = c.HttpContext.User.Claims.FirstOrDefault(x => x.Type.EndsWith("client",StringComparison.OrdinalIgnoreCase))?.Value;
        if (string.IsNullOrEmpty(client))
            client = System.Text.RegularExpressions.Regex.Match(c.HttpContext.Request.Headers.Authorization.ToString(),
                @"Client=""([^""]+)""",System.Text.RegularExpressions.RegexOptions.IgnoreCase).Groups[1].Value;
        var tvGrid = IsTvGrid(client, path, single != null,
            !string.IsNullOrEmpty(c.HttpContext.Request.Query["Ids"].ToString()));
        var moon = client.StartsWith("Moonfin",StringComparison.OrdinalIgnoreCase);
        var samsungMoon = moon && client.Contains("Tizen",StringComparison.OrdinalIgnoreCase);
        var native = client.Contains("Android",StringComparison.OrdinalIgnoreCase) ||
                     client.Contains("Tizen",StringComparison.OrdinalIgnoreCase);
        if (native && (moon || client.StartsWith("Jellyfin",StringComparison.OrdinalIgnoreCase)))
        {
            foreach (var row in rows)
            {
                if (row.key == "library" && access.Any)
                    cards.Library(row.item);
                if (moon && row.key == "library" && access.Any)
                {
                    row.item.Type = Jellyfin.Data.Enums.BaseItemKind.CollectionFolder;
                    row.item.IsFolder = true;
                }
                if (access.Allows(row.key))
                {
                    cards.Apply(row.item,row.key,c.HttpContext.User.GetUserId(),moon && single != null,samsungMoon);
                    if (tvGrid) ApplyTvCard(row.item, row.key, access);
                }
            }
        }
        if(single != null)
        {
            if(filtered.Length == 0) c.Result = new NotFoundResult();
        }
        else if(query == null) result.Value = filtered;
        else
        {
            query.TotalRecordCount = Math.Max(0,query.TotalRecordCount - rows.Length + filtered.Length);
            query.Items = filtered;
        }
        await next();
    }
}
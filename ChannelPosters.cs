using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Threading.Channels;

namespace KPAX;

public sealed class ChannelPosters(ILibraryManager library, IProviderManager providers,
    IHostApplicationLifetime lifetime, ILogger<ChannelPosters> logger) : BackgroundService
{
    private readonly Channel<Guid> pending = Channel.CreateBounded<Guid>(16);

    private void Added(object sender, ItemChangeEventArgs e)
    {
        if (e.Item?.ExternalId is "kpax-tv-free" or "kpax-tv-pro")
            pending.Writer.TryWrite(e.Item.Id);
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var reg = lifetime.ApplicationStarted.Register(() => ready.TrySetResult());
        await ready.Task.WaitAsync(ct);
        library.ItemAdded += Added;
        try
        {
            foreach (var name in new[] { "KPAX.TV FREE", "KPAX.TV PRO" })
            {
                try
                {
                    foreach (var item in library.GetItemList(new InternalItemsQuery { Name = name }))
                        if(item.ExternalId is "kpax-tv-free" or "kpax-tv-pro") pending.Writer.TryWrite(item.Id);
                }
                catch(Exception ex) { logger.LogWarning("KPAX poster lookup failed ({Error})",ex.GetType().Name); }
            }
            await foreach (var id in pending.Reader.ReadAllAsync(ct))
            {
                try { await EnsurePoster(id,ct); }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                { logger.LogWarning("KPAX poster unavailable ({Error})",ex.GetType().Name); }
            }
        }
        finally { library.ItemAdded -= Added; }
    }

    private async Task EnsurePoster(Guid id, CancellationToken ct)
    {
        var item = library.GetItemById(id);
        if (item?.ExternalId is not ("kpax-tv-free" or "kpax-tv-pro") ||
            item.ChannelId == Guid.Empty || library.GetItemById(item.ChannelId)?.Name != "KPAX.TV" ||
            item.HasImage(ImageType.Primary,0)) return;
        var tier = item.ExternalId == "kpax-tv-free" ? "free" : "pro";
        using var stream = typeof(Plugin).Assembly.GetManifestResourceStream($"KPAX.poster-{tier}.jpg")
            ?? throw new InvalidOperationException();
        await providers.SaveImage(item,stream,"image/jpeg",ImageType.Primary,null,ct);
        await library.UpdateItemAsync(item,item.GetParent(),ItemUpdateType.ImageUpdate,ct);
        logger.LogInformation("KPAX poster installed for {Channel}",tier);
    }
}

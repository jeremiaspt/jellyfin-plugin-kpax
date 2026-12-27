using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using Microsoft.Extensions.Hosting;

namespace KPAX;

// Shared technical data expires even if the gateway stops responding.
public sealed class LiveDetails(ISessionManager sessions) : IHostedService
{
    private record Format(long At, JsonElement Data);
    private record Clock(Guid Item, string Playback, long At, long Ticks, bool Paused)
    {
        public long Elapsed(long now) => Ticks + (Paused ? 0 : Stopwatch.GetElapsedTime(At,now).Ticks);
    }
    private readonly ConcurrentDictionary<string,Format> formats = new();
    private readonly ConcurrentDictionary<string,Clock> clocks = new();

    public void Read(string channel, JsonElement data)
    {
        if(channel is not ("free" or "pro") || data.ValueKind!=JsonValueKind.Object) return;
        formats[channel]=new(Stopwatch.GetTimestamp(),data.Clone());
    }

    public Task StartAsync(CancellationToken ct)
    {
        sessions.PlaybackStart+=Start;
        sessions.PlaybackProgress+=Progress;
        sessions.PlaybackStopped+=Stop;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct)
    {
        sessions.PlaybackStart-=Start;
        sessions.PlaybackProgress-=Progress;
        sessions.PlaybackStopped-=Stop;
        return Task.CompletedTask;
    }

    private void Start(object sender, PlaybackProgressEventArgs e)
    {
        if(e.Session?.Id is not string id) return;
        if(e.Item?.ExternalId is not ("kpax-tv-free" or "kpax-tv-pro"))
        {
            clocks.TryRemove(id,out _);
            return;
        }
        clocks[id]=new(e.Item.Id,e.PlaySessionId,Stopwatch.GetTimestamp(),0,e.IsPaused);
        if(clocks.Count>256)
        {
            var active=sessions.Sessions.Select(s=>s.Id).ToHashSet();
            foreach(var pair in clocks)
                if(!active.Contains(pair.Key)) clocks.TryRemove(pair);
        }
    }

    private void Progress(object sender, PlaybackProgressEventArgs e)
    {
        if(e.Session?.Id is not string id || !clocks.TryGetValue(id,out var c) ||
            e.Item?.Id!=c.Item || c.Playback!=e.PlaySessionId || c.Paused==e.IsPaused) return;
        long now=Stopwatch.GetTimestamp();
        clocks.TryUpdate(id,c with {At=now,Ticks=c.Elapsed(now),Paused=e.IsPaused},c);
    }

    private void Stop(object sender, PlaybackStopEventArgs e)
    {
        if(e.Session?.Id is string id && clocks.TryGetValue(id,out var c) && e.PlaySessionId==c.Playback)
            clocks.TryRemove(new KeyValuePair<string,Clock>(id,c));
    }

    public void Apply(string channel,string session,Guid item,JsonObject row,JsonObject video)
    {
        var now=Stopwatch.GetTimestamp();
        if(session!=null && clocks.TryGetValue(session,out var clock) && clock.Item==item &&
           row["PlayState"] is JsonObject play)
            play["PositionTicks"]=clock.Elapsed(now);
        // Live TV has no fixed end time. Tracearr uses its own start and pause times.
        video.Remove("RunTimeTicks");
        if(!formats.TryGetValue(channel,out var f) || Stopwatch.GetElapsedTime(f.At,now).TotalSeconds>65) return;
        int Number(string name,int max) => f.Data.TryGetProperty(name,out var v) &&
            v.ValueKind==JsonValueKind.Number && v.TryGetInt32(out int n) && n>0 && n<=max ? n : 0;
        string Codec(string name) => f.Data.TryGetProperty(name,out var v) && v.ValueKind==JsonValueKind.String &&
            v.GetString() is {Length: >0 and <=24} s ? s : null;
        var width=Number("width",16384);
        var height=Number("height",16384);
        if(width==0 || height==0) return;
        var picture=new JsonObject { ["Type"]="Video",["Index"]=0,["Width"]=width,["Height"]=height };
        if(Codec("video") is string codec) picture["Codec"]=codec;
        var bitrate=Number("bitrate",999999999);
        if(bitrate>0) picture["BitRate"]=bitrate;
        if(f.Data.TryGetProperty("fps",out var fps) && fps.ValueKind==JsonValueKind.Number &&
            fps.TryGetDouble(out var rate) && rate>0 && rate<=240)
            picture["AverageFrameRate"]=rate;
        var streams=new JsonArray(picture);
        if(Codec("audio") is string audioCodec)
        {
            var audio=new JsonObject { ["Type"]="Audio",["Index"]=1,["Codec"]=audioCodec };
            int channels=Number("channels",64),hz=Number("sampleRate",768000);
            if(channels>0) audio["Channels"]=channels;
            if(hz>0) audio["SampleRate"]=hz;
            streams.Add(audio);
        }
        video["MediaStreams"]=streams;
        if(video["MediaSources"] is JsonArray sources && sources.Count==1 && sources[0] is JsonObject src)
        {
            src["MediaStreams"]=streams.DeepClone();
            if(bitrate>0) src["Bitrate"]=bitrate;
        }
    }
}

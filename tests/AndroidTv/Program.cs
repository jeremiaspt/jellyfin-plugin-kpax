using System.Reflection;
using Jellyfin.Data.Enums;
using MediaBrowser.Model.Dto;
using KPAX;

const BindingFlags Flags = BindingFlags.Static | BindingFlags.NonPublic;
var grid = typeof(VisibleItems).GetMethod("IsTvGrid", Flags);
var apply = typeof(VisibleItems).GetMethod("ApplyTvCard", Flags);
const string Tv = "Jellyfin for Android TV";
bool Grid(string client, string path="/Items", bool single=false, bool ids=false) =>
    (bool)grid.Invoke(null, new object[]{client,path,single,ids});
void Check(bool ok) { if (!ok) throw new Exception("Android TV routing assertion failed"); }

Check(Grid(Tv) && Grid(Tv, "/Users/test/Items") && Grid(Tv, "/Channels/test/Items"));
Check(!Grid(Tv, "/Users/test/Items/video") && !Grid(Tv, single:true) && !Grid(Tv, ids:true));
foreach (var client in new[]{"Jellyfin for Android", "Jellyfin Web", "Moonfin Android TV", "Jellyfin Tizen", ""})
    Check(!Grid(client));

foreach (var tier in new[]{"free","pro","library",""})
foreach (bool allowed in new[]{true,false})
foreach (bool folder in new[]{true,false})
{
    var id = Guid.NewGuid();
    var dto = new BaseItemDto { Id=id, Type=BaseItemKind.Video, IsFolder=folder, Name=tier };
    var access = new Access(tier=="free" && allowed, tier=="pro" && allowed);
    apply.Invoke(null, new object[]{dto,tier,access});
    var expected = !folder && allowed && (tier=="free" || tier=="pro");
    Check(dto.Type == (expected ? BaseItemKind.TvChannel : BaseItemKind.Video));
    Check(dto.Id==id && dto.IsFolder==folder && dto.Name==tier);
}
Console.WriteLine("OK: TV grid, details, IDs, player clients and permissions");

var playlist = typeof(Playback).GetMethod("Playlist", Flags);
var approved = new Uri("https://example.invalid/live/ticket/master.m3u8");
var channelId = Guid.NewGuid();
object Route(string ua, bool direct=false) => playlist.Invoke(null, new object[]{
    ua, approved, default(System.Text.Json.JsonElement), direct, channelId });
string Master(string ua, bool direct=false) =>
    ((Microsoft.AspNetCore.Mvc.ContentResult)Route(ua,direct)).Content;
foreach (var ua in new[]{"Mozilla/5.0 (Web0S; Linux/SmartTV)", "LG Smart TV", "webOS.TV", "webOS SmartTV", "NetCast"})
    Check(Master(ua) == "#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=8000000\nhttps://example.invalid/live/ticket/0/stream.m3u8\n");
foreach (var ua in new[]{"Mozilla/5.0", "Tizen", "Android TV", ""})
    Check(Route(ua) is Microsoft.AspNetCore.Mvc.RedirectResult r && r.Url == approved.AbsoluteUri);
Check(Master("Jellyfin for Android/2.7.3").Contains($"/ticket/{channelId:N}/0/stream.m3u8"));
Check(Master("VLC",true).Contains("/ticket/0/stream.m3u8"));
Console.WriteLine("OK: LG, browser, Android and VLC playlists");

var legacy = typeof(Playback).GetMethod("LegacyHls", Flags);
foreach (var agent in new[]{"Mozilla/5.0 (Web0S; Linux/SmartTV)", "Tizen", "Jellyfin for Android/2.7.3", "Chrome", ""})
{
    var source = (MediaSourceInfo)legacy.Invoke(null, new object[]{
        new MediaSourceInfo(), channelId, "session", "device", "test-token", agent});
    Check(source.IsRemote == agent.Contains("Web0S"));
    Check(!source.SupportsDirectPlay && !source.SupportsDirectStream && source.SupportsTranscoding);
    Check(source.TranscodingUrl.StartsWith($"/Videos/{channelId:N}/master.m3u8?"));
    Check(!Master("Web0S").Contains("test-token"));
}
Console.WriteLine("OK: remote source only for LG, local master and separate media authorization");

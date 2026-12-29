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

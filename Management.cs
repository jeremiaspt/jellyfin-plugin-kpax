using MediaBrowser.Common.Plugins;
using MediaBrowser.Common.Updates;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Updates;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;

namespace KPAX;

[ApiController, Authorize(Policy = "RequiresElevation"), Route("Kpax/admin")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ManagementController(IInstallationManager installer, IPluginManager plugins,
    IUserManager users, Gateway gateway, Visibility visibility) : ControllerBase
{
    private const bool Stable = false;
    private const string Root = "https://raw.githubusercontent.com/jeremiaspt/jellyfin-plugin-kpax/";
    private static readonly Guid PluginId = new("aa270bb1-207a-402b-8340-b93738d72d69");
    private static readonly Version Running = typeof(Plugin).Assembly.GetName().Version!;
    private static readonly SemaphoreSlim InstallLock = new(1,1);
    private static volatile Version pending;

    private Version Installed() => plugins.Plugins.Where(p => p.Id == PluginId && p.RestartRequired)
        .Select(p => p.Version).Append(Running).Append(pending ?? Running).Max();

    private async Task<InstallationInfo[]> Catalog()
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(HttpContext.RequestAborted);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        var packages = await installer.GetPackages(Stable ? "KPAX.TV" : "KPAX.TV Beta",
            Root + (Stable ? "main/manifest.json" : "main/manifest-beta.json"), true, limit.Token);
        return installer.GetCompatibleVersions(packages, "KPAX.TV", PluginId)
            .Where(x => x.PackageInfo.Id == PluginId && x.SourceUrl.StartsWith(Root,StringComparison.Ordinal)
                && System.Text.RegularExpressions.Regex.IsMatch(x.SourceUrl[Root.Length..],
                    @"\A[a-f0-9]{40}/packages/KPAX_[0-9.]+\.zip\z")
                && x.SourceUrl.EndsWith("/KPAX_"+x.Version+".zip",StringComparison.Ordinal)
                && !string.IsNullOrEmpty(x.Checksum))
            .OrderByDescending(x => x.Version).ToArray();
    }

    [HttpGet("updates")]
    public async Task<IActionResult> Updates()
    {
        var installed = Installed();
        InstallationInfo[] entries;
        try { entries = await Catalog(); }
        catch (Exception) { entries = []; }
        return Ok(new { channel=Stable ? "Estável" : "Beta", running=Running.ToString(), installed=installed.ToString(), restart=installed>Running,
            available=entries.FirstOrDefault()?.Version.ToString(),
            history=entries.Select(x => new { version=x.Version.ToString(), notes=x.Changelog }),
            canInstall=installed==Running && entries.Length>0 && entries[0].Version>Running });
    }

    [HttpPost("install/{version}"), Consumes("application/json")]
    public async Task<IActionResult> Install(string version, [FromBody] Confirmation input)
    {
        if (!input.Confirm || !Version.TryParse(version,out var target) || target<=Running) return BadRequest();
        if (!await InstallLock.WaitAsync(0)) return Conflict();
        try
        {
            if (Installed()>Running) return Conflict();
            var latest=(await Catalog()).FirstOrDefault();
            if (latest==null) return StatusCode(503);
            if (latest.Version!=target) return Conflict();
            await installer.InstallPackage(latest);
            pending=target;
            return Ok(new { restart=true });
        }
        catch (Exception) { return StatusCode(502); }
        finally { InstallLock.Release(); }
    }

    public record Confirmation(bool Confirm);

    [HttpGet("associations")]
    public async Task<IActionResult> Associations([FromQuery] int page=0, [FromQuery] string search="")
    {
        if (page<0 || page>100000 || search.Length>100) return BadRequest();
        if (!gateway.Configured) return Conflict();
        const int size=8;
        var local=users.GetUsers().Where(u=>u.Username.Contains(search,StringComparison.OrdinalIgnoreCase))
            .OrderBy(u=>u.Username).ThenBy(u=>u.Id).Skip(page*size).Take(size+1).ToArray();
        var rows=await Task.WhenAll(local.Take(size).Select(async u=>{
            var r=await gateway.Send(u.Id,"account",HttpContext.RequestAborted);
            var ok=r.Status==200 && r.Data.ValueKind==JsonValueKind.Object;
            bool Flag(string key)=>ok && r.Data.TryGetProperty(key,out var v) && v.ValueKind==JsonValueKind.True;
            string Text(string key)=>ok && r.Data.TryGetProperty(key,out var v) && v.ValueKind==JsonValueKind.String ? v.GetString() : "";
            return new { id=u.Id, name=u.Username, ok, linked=Flag("linked"), display=Text("display"),
                fresh=Flag("fresh"), free=Flag("free"), pro=Flag("pro") };
        }));
        return Ok(new { rows, more=local.Length>size });
    }

    [HttpPost("associations/{id:guid}/pair"), Consumes("application/json")]
    public async Task<IActionResult> PairUser(Guid id,[FromBody] Confirmation input)
    {
        if (!input.Confirm || id==Guid.Empty) return BadRequest();
        if (users.GetUserById(id)==null) return NotFound();
        var r=await gateway.Send(id,"pair",HttpContext.RequestAborted);
        if (r.Status!=200) return StatusCode(r.Status);
        return Ok(r.Data);
    }

    [HttpPost("associations/{id:guid}/unlink"), Consumes("application/json")]
    public async Task<IActionResult> RemoveLink(Guid id,[FromBody] Confirmation input)
    {
        if (!input.Confirm || id==Guid.Empty) return BadRequest();
        if (users.GetUserById(id)==null) return NotFound();
        var r=await gateway.Send(id,"unlink",HttpContext.RequestAborted);
        if (r.Status!=200) return StatusCode(r.Status);
        visibility.Forget(id);
        return Ok(new { removed=true });
    }
}

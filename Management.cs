using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;

namespace KPAX;

[ApiController, Authorize(Policy = "RequiresElevation"), Route("Kpax/admin")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ManagementController(
    IUserManager users, Gateway gateway, Visibility visibility) : ControllerBase
{
    // Standalone test build. Never offer packages targeting Jellyfin 12.
    private static readonly Version Running = typeof(Plugin).Assembly.GetName().Version!;

    [HttpGet("updates")]
    public IActionResult Updates() => Ok(new {
        channel="Teste 10.10.7", running=Running.ToString(), installed=Running.ToString(),
        restart=false, available=(string)null, history=Array.Empty<object>(), canInstall=false
    });

    [HttpPost("install/{version}")]
    public IActionResult Install(string version) => Conflict();

    public record Confirmation(bool Confirm);

    [HttpGet("associations")]
    public async Task<IActionResult> Associations([FromQuery] int page=0, [FromQuery] string search="")
    {
        if (page<0 || page>100000 || search.Length>100) return BadRequest();
        if (!gateway.Configured) return Conflict();
        const int size=8;
        var local=users.Users.Where(u=>u.Username.Contains(search,StringComparison.OrdinalIgnoreCase))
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

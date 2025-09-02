using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.IO;
using System.Net.Http;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;

namespace Bloodhound
{
    [ApiController]
    [Route("Bloodhound")]
    public class BloodhoundController : ControllerBase
    {
        // -------- helpers --------
        private static PluginConfiguration Cfg => Plugin.Instance.Configuration;
        private static RadarrClient NewClient() => new RadarrClient(new HttpClient(), Cfg);

        private static string? ReadEmbeddedText(string logicalName)
        {
            var asm  = typeof(Plugin).Assembly;
            var root = typeof(Plugin).Namespace ?? "Bloodhound";
            var full = $"{root}.{logicalName.Replace('/', '.').Replace('\\', '.')}";
            using var s = asm.GetManifestResourceStream(full);
            if (s == null) return null;
            using var r = new StreamReader(s);
            return r.ReadToEnd();
        }

        private bool IsAuthed => User?.Identity?.IsAuthenticated == true;
        private string? UserName =>
            User?.FindFirst(ClaimTypes.Name)?.Value ??
            User?.Identity?.Name;

        private static ContentResult Plain(int status, string message, string contentType = "text/plain; charset=utf-8")
            => new ContentResult { Content = message, ContentType = contentType, StatusCode = status };

        private ContentResult Plain500(Exception ex, string where) => new ContentResult
        {
            Content = $"Bloodhound error in {where}:\n\n{ex}",
            ContentType =  "text/plain; charset=utf-8",
            StatusCode = 500
        };

        // Safe JSON accessors (handles Radarr responses when they are JsonElement)
        private static string? JsonString(JsonElement el, string name)
            => el.TryGetProperty(name, out var v)
               ? (v.ValueKind == JsonValueKind.String ? v.GetString()
                  : v.ValueKind == JsonValueKind.Number ? v.GetRawText() : null)
               : null;

        private static int? JsonInt(JsonElement el, string name)
        {
            if (!el.TryGetProperty(name, out var v)) return null;
            if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i)) return i;
            if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), out var j)) return j;
            return null;
        }

        // -------- sanity --------
        [HttpGet("")]
        [AllowAnonymous]
        public IActionResult Index() => Ok("Bloodhound API is online");

        [HttpGet("ping")]
        [AllowAnonymous]
        public IActionResult Ping() => Ok("pong");

        [HttpGet("me")]
        [AllowAnonymous]
        public IActionResult Me() => Ok(new { authenticated = IsAuthed, name = UserName });

        // -------- standalone web UI (AUTH REQUIRED -> 500 if not authed) --------
[HttpGet("ui")]
[Authorize(Policy = "DefaultAuthorization")]
public IActionResult Ui()
{
    var html = ReadEmbeddedText("Web.ui.html");
    if (html == null)
    {
        var names = string.Join("\n", typeof(Plugin).Assembly.GetManifestResourceNames());
        return Plain(500, "Embedded resource not found: Web.ui.html\n\nAvailable:\n" + names);
    }
    Response.Headers["Cache-Control"] = "no-cache";
    return Content(html, "text/html; charset=utf-8");
}


        [HttpGet("ui.js")]
        public IActionResult UiJs()
        {
            if (!IsAuthed) return Plain(500, "Not allowed.");

            var js = ReadEmbeddedText("Web.ui.js");
            if (js == null) return Plain(404, "Web.ui.js not embedded.");

            Response.Headers["Cache-Control"] = "no-cache";
            return Content(js, "application/javascript; charset=utf-8");
        }

        // Handy diagnostics: list embedded resources (keep this closed, too)
        [HttpGet("debug/resources")]
        public IActionResult ResourceList()
        {
            try
            {
                if (!IsAuthed) return Plain(500, "Not allowed.");
                var names = string.Join("\n", typeof(Plugin).Assembly.GetManifestResourceNames());
                return Content("Embedded resources in plugin assembly:\n\n" + names, "text/plain; charset=utf-8");
            }
            catch (Exception ex)
            {
                return Plain500(ex, "ResourceList");
            }
        }

        // -------- Radarr passthroughs (Jellyfin auth REQUIRED) --------
        [HttpGet("search")]
        [Authorize(Policy = "DefaultAuthorization")]
        [Produces("application/json")]
        public async Task<IActionResult> Search([FromQuery] string term = "")
        {
            try { return Ok(await NewClient().Lookup(term ?? "") ?? Array.Empty<object>()); }
            catch (Exception ex) { return StatusCode(502, $"Radarr error: {ex.Message}"); }
        }

        [HttpGet("profiles")]
        [Authorize(Policy = "DefaultAuthorization")]
        [Produces("application/json")]
        public async Task<IActionResult> Profiles()
        {
            try { return Ok(await NewClient().GetQualityProfiles() ?? Array.Empty<object>()); }
            catch (Exception ex) { return StatusCode(502, $"Radarr error: {ex.Message}"); }
        }

        [HttpGet("rootfolders")]
        [Authorize(Policy = "DefaultAuthorization")]
        [Produces("application/json")]
        public async Task<IActionResult> RootFolders()
        {
            try { return Ok(await NewClient().GetRootFolders() ?? Array.Empty<object>()); }
            catch (Exception ex) { return StatusCode(502, $"Radarr error: {ex.Message}"); }
        }

        [HttpGet("exists")]
        [Authorize(Policy = "DefaultAuthorization")]
        [Produces("application/json")]
        public async Task<IActionResult> Exists([FromQuery] int tmdbId)
        {
            if (tmdbId <= 0) return BadRequest("Invalid tmdbId");
            try
            {
                var all = await NewClient().GetAllMovies();
                if (all is not null)
                {
                    foreach (var m in all)
                    {
                        try { if ((int)m.tmdbId == tmdbId) return Ok(new { exists = true, id = (int)m.id, title = (string)m.title }); }
                        catch { /* dynamic quirks */ }
                    }
                }
                return Ok(new { exists = false });
            }
            catch (Exception ex) { return StatusCode(502, $"Radarr error: {ex.Message}"); }
        }

        public record AddRequest(int TmdbId, int? QualityProfileId, string? RootFolderPath, string[]? Tags, bool SearchNow);

        [HttpPost("add")]
        [Authorize(Policy = "DefaultAuthorization")]
        [Produces("application/json")]
        public async Task<IActionResult> Add([FromBody] AddRequest req)
        {
            if (req.TmdbId <= 0) return BadRequest("Invalid tmdbId");
            try
            {
                var client = NewClient();

                var all = await client.GetAllMovies();
                if (all is not null)
                {
                    foreach (var m in all)
                    {
                        try { if ((int)m.tmdbId == req.TmdbId) return Conflict("Movie already exists in Radarr"); }
                        catch { }
                    }
                }

                var movie = await client.LookupByTmdb(req.TmdbId);
                if (movie is null) return NotFound("Movie not found via TMDb lookup");

                // Extract safely from JsonElement or dynamic
                string title = "Unknown";
                int year = 0;
                int tmdb = req.TmdbId;

                if (movie is JsonElement jel)
                {
                    title = JsonString(jel, "title") ?? "Unknown";
                    year  = JsonInt(jel, "year") ?? 0;
                    tmdb  = JsonInt(jel, "tmdbId") ?? req.TmdbId;
                }
                else
                {
                    try
                    {
                        title = movie.title ?? movie.Title ?? title;
                        year  = movie.year  ?? movie.Year  ?? year;
                        tmdb  = movie.tmdbId ?? movie.TmdbId ?? tmdb;
                    }
                    catch { /* ignore binder issues */ }
                }

                var payload = new
                {
                    title = title,
                    qualityProfileId = req.QualityProfileId ?? Cfg.DefaultQualityProfileId,
                    tmdbId = tmdb,
                    year = year,
                    rootFolderPath = string.IsNullOrWhiteSpace(req.RootFolderPath) ? Cfg.RootFolderPath : req.RootFolderPath,
                    monitored = true,
                    minimumAvailability = "announced",
                    addOptions = new { searchForMovie = req.SearchNow },
                    // Radarr v3 expects integer tag IDs; send none unless you map names to IDs.
                    tags = Array.Empty<int>()
                };

                var added = await client.AddMovie(payload);
                return Ok(added);
            }
            catch (Exception ex) { return StatusCode(502, $"Radarr error: {ex.Message}"); }
        }

        [HttpGet("status")]
        [Authorize(Policy = "DefaultAuthorization")]
        [Produces("application/json")]
        public async Task<IActionResult> Status()
        {
            try { return Ok(await NewClient().Queue() ?? Array.Empty<object>()); }
            catch (Exception ex) { return StatusCode(502, $"Radarr error: {ex.Message}"); }
        }

        // -------- Settings (reads/writes the XML under ...\plugins\configurations) --------
[HttpGet("config")]
[Authorize(Policy = "DefaultAuthorization")]
[Produces("application/json")]
public IActionResult GetConfig()
{
    var path = Plugin.Instance.ConfigFilePath;
    var has = System.IO.File.Exists(path);

    if (has)
        Plugin.Instance.ReloadConfigurationFromDisk(); // reflect disk

    var c = Plugin.Instance.Configuration;

    return Ok(new
    {
        hasConfig = has,                     // <-- NEW FLAG
        radarrUrl = c.RadarrUrl,
        radarrApiKey = c.RadarrApiKey,
        defaultQualityProfileId = c.DefaultQualityProfileId,
        rootFolderPath = c.RootFolderPath,
        defaultTags = c.DefaultTags
    });
}


        public record SaveConfigDto(string? RadarrUrl, string? RadarrApiKey, int? DefaultQualityProfileId, string? RootFolderPath, string[]? DefaultTags);

        [HttpPost("config")]
        [Authorize(Policy = "DefaultAuthorization")]
        [Produces("application/json")]
        public IActionResult SaveConfig([FromBody] SaveConfigDto dto)
        {
            var plugin = Plugin.Instance;
            var cfg = plugin.Configuration;

            if (!string.IsNullOrWhiteSpace(dto.RadarrUrl)) cfg.RadarrUrl = dto.RadarrUrl.Trim();
            if (dto.RadarrApiKey is not null)               cfg.RadarrApiKey = dto.RadarrApiKey;
            if (dto.DefaultQualityProfileId.HasValue)       cfg.DefaultQualityProfileId = dto.DefaultQualityProfileId.Value;
            if (!string.IsNullOrWhiteSpace(dto.RootFolderPath)) cfg.RootFolderPath = dto.RootFolderPath.Trim();
            if (dto.DefaultTags is not null)                cfg.DefaultTags = dto.DefaultTags;

            plugin.UpdateConfiguration(cfg);
            plugin.SaveConfiguration();
            plugin.ReloadConfigurationFromDisk();

            var c = plugin.Configuration;
            return Ok(new
            {
                saved = true,
                radarrUrl = c.RadarrUrl,
                defaultQualityProfileId = c.DefaultQualityProfileId,
                rootFolderPath = c.RootFolderPath,
                defaultTags = c.DefaultTags
            });
        }

        [HttpPost("config-form")]
        [Authorize(Policy = "DefaultAuthorization")]
        [Consumes("application/x-www-form-urlencoded")]
        public IActionResult SaveConfigForm(
            [FromForm] string? RadarrUrl,
            [FromForm] string? RadarrApiKey,
            [FromForm] int? DefaultQualityProfileId,
            [FromForm] string? RootFolderPath,
            [FromForm] string? DefaultTags)
        {
            try
            {
                var plugin = Plugin.Instance;
                var cfg = plugin.Configuration;

                if (!string.IsNullOrWhiteSpace(RadarrUrl)) cfg.RadarrUrl = RadarrUrl.Trim();
                if (RadarrApiKey is not null)                cfg.RadarrApiKey = RadarrApiKey;
                if (DefaultQualityProfileId.HasValue)        cfg.DefaultQualityProfileId = DefaultQualityProfileId.Value;
                if (!string.IsNullOrWhiteSpace(RootFolderPath)) cfg.RootFolderPath = RootFolderPath.Trim();

                if (DefaultTags is not null)
                {
                    var tags = DefaultTags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    cfg.DefaultTags = tags;
                }

                plugin.UpdateConfiguration(cfg);
                plugin.SaveConfiguration();
                plugin.ReloadConfigurationFromDisk();

                return Redirect("/web/index.html#/dashboard/plugins");
            }
            catch (Exception ex)
            {
                return Plain500(ex, "SaveConfigForm");
            }
        }

        [HttpGet("config-raw")]
        [Authorize(Policy = "DefaultAuthorization")]
        public IActionResult ConfigRaw()
        {
            try
            {
                var path = Plugin.Instance.ConfigFilePath;
                if (!System.IO.File.Exists(path)) return NotFound("Config file not found.");
                var xml = System.IO.File.ReadAllText(path);
                return Content(xml, "text/xml; charset=utf-8");
            }
            catch (Exception ex)
            {
                return Plain500(ex, "ConfigRaw");
            }
        }
    }
}

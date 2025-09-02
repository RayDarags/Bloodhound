using MediaBrowser.Model.Plugins;

namespace Bloodhound;

public class PluginConfiguration : BasePluginConfiguration
{
    public string RadarrUrl { get; set; } = "http://radarr:7878";
    public string RadarrApiKey { get; set; } = "";
    public int DefaultQualityProfileId { get; set; } = 1;
    public string RootFolderPath { get; set; } = "/media/Movies";
    public string[] DefaultTags { get; set; } = new[] { "requested-via-jellyfin" };
}

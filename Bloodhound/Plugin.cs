using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;
using System;
using System.Collections.Generic;
using System.IO;

namespace Bloodhound
{
    public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
    {
        public static Plugin Instance { get; private set; } = null!;

        private readonly IApplicationPaths _paths;
        private readonly IXmlSerializer _xml;

        public override string Name => "Bloodhound";
        public override Guid Id => new Guid("8c8f0b9f-1f8c-4c33-9f6a-4a5e3f7b0b01");

        public Plugin(IApplicationPaths appPaths, IXmlSerializer xmlSerializer)
            : base(appPaths, xmlSerializer)
        {
            _paths = appPaths;
            _xml = xmlSerializer;
            Instance = this;
        }

        // Where Jellyfin stores this plugin's config
        public string ConfigFilePath =>
            Path.Combine(_paths.ConfigurationDirectoryPath, "plugins", "configurations", $"{Name}.xml");

        // Reload latest values from disk into the in-memory Configuration
        public void ReloadConfigurationFromDisk()
        {
            try
            {
                var path = ConfigFilePath;
                if (!File.Exists(path)) return;

                var obj = _xml.DeserializeFromFile(typeof(PluginConfiguration), path);
                if (obj is PluginConfiguration cfg)
                {
                    Configuration.RadarrUrl = cfg.RadarrUrl;
                    Configuration.RadarrApiKey = cfg.RadarrApiKey;
                    Configuration.DefaultQualityProfileId = cfg.DefaultQualityProfileId;
                    Configuration.RootFolderPath = cfg.RootFolderPath;
                    Configuration.DefaultTags = cfg.DefaultTags;
                }
            }
            catch
            {
                // Keep current in-memory config if reload fails
            }
        }

        public IEnumerable<PluginPageInfo> GetPages()
        {
            var ns = GetType().Namespace + ".Web";
            return new[]
            {
                // Settings page
                new PluginPageInfo { Name = "bloodhound",       EmbeddedResourcePath = ns + ".config.html" },
                new PluginPageInfo { Name = "bloodhound.js",    EmbeddedResourcePath = ns + ".config.js"   },

                // UI wrapper inside Jellyfin (dashboard → configurationpage?name=bloodhound-ui)
                new PluginPageInfo { Name = "bloodhound-ui",    EmbeddedResourcePath = ns + ".bloodhound-ui.html" },
                new PluginPageInfo { Name = "bloodhound-ui.js", EmbeddedResourcePath = ns + ".bloodhound-ui.js"  },
            };
        }
    }
}

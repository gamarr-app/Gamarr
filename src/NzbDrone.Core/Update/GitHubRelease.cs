using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace NzbDrone.Core.Update
{
    // GitHub's REST API serializes with snake_case; explicit mappings are
    // required (the default resolver is not underscore-insensitive, so
    // TagName/HtmlUrl/PublishedAt silently deserialized to null before).
    public class GitHubRelease
    {
        [JsonProperty("tag_name")]
        public string TagName { get; set; }

        public string Name { get; set; }
        public string Body { get; set; }
        public bool Prerelease { get; set; }
        public bool Draft { get; set; }

        [JsonProperty("published_at")]
        public DateTime PublishedAt { get; set; }

        [JsonProperty("html_url")]
        public string HtmlUrl { get; set; }

        [JsonProperty("assets")]
        public List<GitHubAsset> Assets { get; set; }
    }

    public class GitHubAsset
    {
        public string Name { get; set; }

        [JsonProperty("browser_download_url")]
        public string BrowserDownloadUrl { get; set; }

        public long Size { get; set; }
    }
}

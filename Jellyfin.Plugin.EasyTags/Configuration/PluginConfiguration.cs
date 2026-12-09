using System.Collections.Generic;
using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.EasyTags.Configuration;

/// <summary>
/// Plugin settings.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets the tag rules.
    /// </summary>
    public List<TagRule> Rules { get; set; } = new List<TagRule>();

    /// <summary>
    /// Gets or sets a value indicating whether the task only logs what it would change.
    /// </summary>
    public bool DryRun { get; set; }
}

/// <summary>
/// One rule: items whose path contains any of the folders get the tag.
/// </summary>
public class TagRule
{
    /// <summary>
    /// Gets or sets a friendly name for the rule.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether the rule is active.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the path text to look for, one per line (e.g. /Family Friendly/).
    /// </summary>
    public string PathContains { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the tag to add.
    /// </summary>
    public string Tag { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the genre to add (optional).
    /// </summary>
    public string Genre { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether movies are tagged.
    /// </summary>
    public bool ApplyToMovies { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether shows are tagged (seasons and episodes inherit it).
    /// </summary>
    public bool ApplyToShows { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether other videos (home videos, music videos) are tagged.
    /// </summary>
    public bool ApplyToVideos { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the tag is removed from items that no longer match.
    /// </summary>
    public bool RemoveWhenNotMatching { get; set; } = true;
}

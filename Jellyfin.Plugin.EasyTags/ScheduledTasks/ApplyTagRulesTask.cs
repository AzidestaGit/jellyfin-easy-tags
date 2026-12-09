using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.EasyTags.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.EasyTags.ScheduledTasks;

/// <summary>
/// Scheduled task that applies the Easy Tags rules to the whole library.
/// </summary>
public class ApplyTagRulesTask : IScheduledTask
{
    private readonly ILibraryManager _libraryManager;
    private readonly ILogger<ApplyTagRulesTask> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ApplyTagRulesTask"/> class.
    /// </summary>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="logger">Logger.</param>
    public ApplyTagRulesTask(ILibraryManager libraryManager, ILogger<ApplyTagRulesTask> logger)
    {
        _libraryManager = libraryManager;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Name => "Apply Easy Tags rules";

    /// <inheritdoc />
    public string Key => "EasyTagsApplyRules";

    /// <inheritdoc />
    public string Description => "Adds and removes tags and genres on movies, shows and videos based on your Easy Tags rules.";

    /// <inheritdoc />
    public string Category => "Easy Tags";

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        return
        [
            new TaskTriggerInfo
            {
                Type = TaskTriggerInfoType.IntervalTrigger,
                IntervalTicks = TimeSpan.FromMinutes(30).Ticks
            }
        ];
    }

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var config = Plugin.Instance?.Configuration;
        if (config is null)
        {
            return;
        }

        var rules = config.Rules
            .Where(r => r.Enabled && (!string.IsNullOrWhiteSpace(r.Tag) || !string.IsNullOrWhiteSpace(r.Genre)))
            .ToList();

        if (rules.Count == 0)
        {
            _logger.LogInformation("Easy Tags: no enabled rules, nothing to do");
            progress.Report(100);
            return;
        }

        // Values this plugin is allowed to remove when an item stops matching
        var managedTags = ManagedValues(rules, r => r.Tag);
        var managedGenres = ManagedValues(rules, r => r.Genre);

        var items = _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = [BaseItemKind.Movie, BaseItemKind.Series, BaseItemKind.Video, BaseItemKind.MusicVideo],
            Recursive = true,
            IsVirtualItem = false
        });

        int added = 0, removed = 0, changedItems = 0;
        var prefix = config.DryRun ? "[dry run] " : string.Empty;

        for (var i = 0; i < items.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress.Report(100.0 * i / Math.Max(items.Count, 1));

            var item = items[i];
            if (string.IsNullOrEmpty(item.Path))
            {
                continue;
            }

            // Trailing slash so a rule like "/Family Friendly/" also matches the folder itself
            var path = item.Path.Replace('\\', '/') + "/";

            var wantedTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var wantedGenres = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rule in rules)
            {
                if (AppliesToType(rule, item) && PathMatches(rule, path))
                {
                    if (!string.IsNullOrWhiteSpace(rule.Tag))
                    {
                        wantedTags.Add(rule.Tag.Trim());
                    }

                    if (!string.IsNullOrWhiteSpace(rule.Genre))
                    {
                        wantedGenres.Add(rule.Genre.Trim());
                    }
                }
            }

            var newTags = Diff("tag", item, item.Tags, wantedTags, managedTags, prefix, ref added, ref removed);
            var newGenres = Diff("genre", item, item.Genres, wantedGenres, managedGenres, prefix, ref added, ref removed);

            if (newTags is null && newGenres is null)
            {
                continue;
            }

            changedItems++;

            if (config.DryRun)
            {
                continue;
            }

            if (newTags is not null)
            {
                item.Tags = newTags;
            }

            if (newGenres is not null)
            {
                item.Genres = newGenres;
            }

            var parent = item.GetParent() ?? item;
            await _libraryManager.UpdateItemAsync(item, parent, ItemUpdateType.MetadataEdit, cancellationToken).ConfigureAwait(false);
        }

        _logger.LogInformation(
            "Easy Tags: {Prefix}done. {Items} items changed ({Added} tags/genres added, {Removed} removed) out of {Total} checked",
            prefix,
            changedItems,
            added,
            removed,
            items.Count);

        progress.Report(100);
    }

    private static HashSet<string> ManagedValues(List<TagRule> rules, Func<TagRule, string> selector)
    {
        return new HashSet<string>(
            rules.Where(r => r.RemoveWhenNotMatching && !string.IsNullOrWhiteSpace(selector(r)))
                .Select(r => selector(r).Trim()),
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Works out the new value list, logs the changes, and returns null when nothing changes.
    /// </summary>
    private string[]? Diff(
        string kind,
        BaseItem item,
        string[]? currentValues,
        HashSet<string> wanted,
        HashSet<string> managed,
        string prefix,
        ref int added,
        ref int removed)
    {
        var current = currentValues ?? Array.Empty<string>();
        var toRemove = current.Where(v => managed.Contains(v) && !wanted.Contains(v)).ToList();
        var toAdd = wanted.Where(v => !current.Contains(v, StringComparer.OrdinalIgnoreCase)).ToList();

        if (toRemove.Count == 0 && toAdd.Count == 0)
        {
            return null;
        }

        foreach (var v in toAdd)
        {
            _logger.LogInformation("Easy Tags: {Prefix}add {Kind} '{Value}' to {Name} ({Path})", prefix, kind, v, item.Name, item.Path);
        }

        foreach (var v in toRemove)
        {
            _logger.LogInformation("Easy Tags: {Prefix}remove {Kind} '{Value}' from {Name} ({Path})", prefix, kind, v, item.Name, item.Path);
        }

        added += toAdd.Count;
        removed += toRemove.Count;

        return current
            .Where(v => !toRemove.Contains(v, StringComparer.OrdinalIgnoreCase))
            .Concat(toAdd)
            .ToArray();
    }

    private static bool AppliesToType(TagRule rule, BaseItem item)
    {
        return item switch
        {
            Movie => rule.ApplyToMovies,
            Series => rule.ApplyToShows,
            Video => rule.ApplyToVideos,
            _ => false
        };
    }

    private static bool PathMatches(TagRule rule, string path)
    {
        var patterns = (rule.PathContains ?? string.Empty)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var pattern in patterns)
        {
            var p = pattern.Replace('\\', '/');
            if (p.Length > 0 && path.Contains(p, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}

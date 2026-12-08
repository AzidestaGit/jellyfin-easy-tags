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
    public string Description => "Adds and removes tags on movies, shows and videos based on your Easy Tags rules.";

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
            .Where(r => r.Enabled && !string.IsNullOrWhiteSpace(r.Tag))
            .ToList();

        if (rules.Count == 0)
        {
            _logger.LogInformation("Easy Tags: no enabled rules, nothing to do");
            progress.Report(100);
            return;
        }

        // Tags this plugin is allowed to remove when an item stops matching
        var managedTags = new HashSet<string>(
            rules.Where(r => r.RemoveWhenNotMatching).Select(r => r.Tag.Trim()),
            StringComparer.OrdinalIgnoreCase);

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

            var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rule in rules)
            {
                if (AppliesToType(rule, item) && PathMatches(rule, path))
                {
                    wanted.Add(rule.Tag.Trim());
                }
            }

            var current = item.Tags ?? Array.Empty<string>();
            var toRemove = current.Where(t => managedTags.Contains(t) && !wanted.Contains(t)).ToList();
            var toAdd = wanted.Where(t => !current.Contains(t, StringComparer.OrdinalIgnoreCase)).ToList();

            if (toRemove.Count == 0 && toAdd.Count == 0)
            {
                continue;
            }

            changedItems++;
            added += toAdd.Count;
            removed += toRemove.Count;

            foreach (var t in toAdd)
            {
                _logger.LogInformation("Easy Tags: {Prefix}add '{Tag}' to {Name} ({Path})", prefix, t, item.Name, item.Path);
            }

            foreach (var t in toRemove)
            {
                _logger.LogInformation("Easy Tags: {Prefix}remove '{Tag}' from {Name} ({Path})", prefix, t, item.Name, item.Path);
            }

            if (config.DryRun)
            {
                continue;
            }

            item.Tags = current
                .Where(t => !toRemove.Contains(t, StringComparer.OrdinalIgnoreCase))
                .Concat(toAdd)
                .ToArray();

            var parent = item.GetParent() ?? item;
            await _libraryManager.UpdateItemAsync(item, parent, ItemUpdateType.MetadataEdit, cancellationToken).ConfigureAwait(false);
        }

        _logger.LogInformation(
            "Easy Tags: {Prefix}done. {Items} items changed ({Added} tags added, {Removed} removed) out of {Total} checked",
            prefix,
            changedItems,
            added,
            removed,
            items.Count);

        progress.Report(100);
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

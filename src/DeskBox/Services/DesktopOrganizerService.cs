using System.IO;
using DeskBox.Models;

namespace DeskBox.Services;





public interface IDesktopOrganizerService
{
    
    IReadOnlyList<DesktopEntry> Scan(OrganizeTargets? targets = null);

    
    OrganizePlan BuildPlan(IReadOnlyList<DesktopEntry> entries, OrganizeTargets targets);

    
    OrganizeResult Execute(OrganizePlan plan);

    
    OrganizeResult RetryFailed(ManifestRecord manifest);

    
    RestoreResult Restore(ManifestRecord manifest);

    
    RestoreResult RestoreLeftovers(string paneDirectory);
}

public sealed class DesktopOrganizerService : IDesktopOrganizerService
{
    private const string StatusMoved = "已移动";
    private const string StatusSkipped = "已跳过";
    private const string StatusFailed = "失败";

    private readonly IConfigService _config;
    private readonly IDesktopLocations _locations;
    private readonly IFileOperationService _fileOps;
    private readonly IManifestService _manifests;

    public DesktopOrganizerService(
        IConfigService config,
        IDesktopLocations locations,
        IFileOperationService fileOps,
        IManifestService manifests)
    {
        _config = config;
        _locations = locations;
        _fileOps = fileOps;
        _manifests = manifests;
    }

    public IReadOnlyList<DesktopEntry> Scan(OrganizeTargets? targets = null)
    {
        var targetDirectories = GetTargetDirectories(targets);
        var result = new List<DesktopEntry>();

        foreach (var location in _locations.GetDesktopDirectories())
        {
            if (location.IsCommon && !_config.Settings.IncludeCommonDesktop) continue;
            if (!Directory.Exists(location.Path)) continue;

            IEnumerable<FileSystemInfo> infos;
            try
            {
                infos = new DirectoryInfo(location.Path).EnumerateFileSystemInfos();
            }
            catch (Exception)
            {
                continue;
            }

            foreach (var info in infos)
            {
                try
                {
                    result.Add(CreateEntry(info, location, targetDirectories));
                }
                catch (Exception)
                {
                    
                }
            }
        }

        result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        return result;
    }

    private DesktopEntry CreateEntry(
        FileSystemInfo info,
        DesktopLocation location,
        IReadOnlyList<string> targetDirectories)
    {
        var isDirectory = info is DirectoryInfo;
        var attributes = info.Attributes;
        var isShortcut = DesktopClassifier.IsShortcut(info.Name);

        string? skipReason = null;

        if (isShortcut)
            skipReason = "快捷方式（保留在桌面）";
        else if (info.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
            skipReason = "系统配置文件";
        else if (targetDirectories.Any(d => IsSameOrUnder(info.FullName, d)))
            skipReason = "整理收纳目录";
        else if (attributes.HasFlag(FileAttributes.ReparsePoint))
            skipReason = "链接/重解析点";
        else if (_config.Settings.SkipHiddenAndSystem &&
                 (attributes.HasFlag(FileAttributes.Hidden) || attributes.HasFlag(FileAttributes.System)))
            skipReason = "隐藏或系统项";
        else if (DesktopClassifier.MatchesWhitelist(info.Name, _config.Settings.NeverMoveNames))
            skipReason = "白名单（永不移动）";

        long size = 0;
        if (!isDirectory && info is FileInfo fileInfo)
        {
            try
            {
                size = fileInfo.Length;
            }
            catch
            {
                size = 0;
            }
        }

        return new DesktopEntry
        {
            FullPath = info.FullName,
            Name = info.Name,
            Kind = isDirectory ? OrganizeKind.Folder : OrganizeKind.File,
            Category = isDirectory ? FileCategory.Other : DesktopClassifier.CategoryOf(info.Name),
            Size = size,
            Modified = info.LastWriteTime,
            SkipReason = skipReason
        };
    }

    public OrganizePlan BuildPlan(IReadOnlyList<DesktopEntry> entries, OrganizeTargets targets)
    {
        var items = new List<OrganizeItem>();
        var skipped = new List<DesktopEntry>();
        var allocated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in entries)
        {
            if (!entry.IsMovable)
            {
                skipped.Add(entry);
                continue;
            }

            
            var categoryName = DesktopGridLayout.CategoryNameOf(entry);
            if (entry.Kind == OrganizeKind.File)
            {
                categoryName = DesktopClassifier.MatchCustomCategory(_config.Settings.AutoOrganizeRules, entry.Name) ?? categoryName;
            }
            var targetDirectory = DesktopGridLayout.GetCategoryDirectory(targets.RootDirectory, categoryName);

            if (string.IsNullOrWhiteSpace(targetDirectory)) continue;

            var desired = Path.Combine(targetDirectory, entry.Name);

            
            if (!IsSameOrUnder(desired, targetDirectory)) continue;

            var target = AllocateUnique(desired, entry.Kind == OrganizeKind.Folder, allocated);

            items.Add(new OrganizeItem
            {
                Source = entry.FullPath,
                Target = target,
                Kind = entry.Kind,
                Size = entry.Size
            });
        }

        return new OrganizePlan
        {
            Targets = targets,
            Items = items,
            Skipped = skipped
        };
    }

    private string AllocateUnique(string desired, bool isDirectory, HashSet<string> allocated)
    {
        var directory = Path.GetDirectoryName(desired) ?? string.Empty;
        var extension = isDirectory ? string.Empty : Path.GetExtension(desired);
        var baseName = isDirectory ? Path.GetFileName(desired) : Path.GetFileNameWithoutExtension(desired);
        if (string.IsNullOrEmpty(baseName)) baseName = "未命名";

        var candidate = desired;
        var index = 1;

        while (allocated.Contains(candidate) || _fileOps.Exists(candidate))
        {
            candidate = Path.Combine(directory, $"{baseName} ({index++}){extension}");
        }

        allocated.Add(candidate);
        return candidate;
    }

    public OrganizeResult Execute(OrganizePlan plan)
    {
        var record = new ManifestRecord
        {
            Timestamp = DateTime.Now,
            RootDirectory = plan.Targets.RootDirectory
        };

        foreach (var item in plan.Items)
        {
            MoveAndRecord(record, item.Source, item.Target, item.Kind);
        }

        return SaveResult(record);
    }

    public OrganizeResult RetryFailed(ManifestRecord manifest)
    {
        var record = new ManifestRecord
        {
            Timestamp = DateTime.Now,
            RootDirectory = manifest.RootDirectory,
            FolderTarget = manifest.FolderTarget,
            FileTarget = manifest.FileTarget
        };

        foreach (var entry in manifest.Entries.Where(e => e.Status is StatusSkipped or StatusFailed))
        {
            MoveAndRecord(record, entry.Source, entry.Target, entry.Kind);
        }

        return SaveResult(record);
    }

    private void MoveAndRecord(ManifestRecord record, string source, string target, OrganizeKind kind)
    {
        var isDirectory = kind == OrganizeKind.Folder;

        if (!_fileOps.Exists(source))
        {
            record.Skipped++;
            record.Entries.Add(new ManifestEntry
            {
                Source = source,
                Target = target,
                Kind = kind,
                Status = StatusSkipped,
                Note = "源不存在（可能已被移动）"
            });
            return;
        }

        var outcome = _fileOps.Move(source, target, isDirectory);

        if (outcome.Success)
        {
            record.Succeeded++;
            record.Entries.Add(new ManifestEntry
            {
                Source = source,
                Target = outcome.FinalTarget,
                Kind = kind,
                Status = StatusMoved,
                UsedCopyFallback = outcome.UsedCopyFallback,
                Note = outcome.Error
            });
        }
        else if (outcome.IsRecoverable)
        {
            
            record.Skipped++;
            record.Entries.Add(new ManifestEntry
            {
                Source = source,
                Target = target,
                Kind = kind,
                Status = StatusSkipped,
                Note = $"被占用或权限不足，已跳过：{outcome.Error}"
            });
        }
        else
        {
            record.Failed++;
            record.Entries.Add(new ManifestEntry
            {
                Source = source,
                Target = target,
                Kind = kind,
                Status = StatusFailed,
                Note = outcome.Error
            });
        }
    }

    private OrganizeResult SaveResult(ManifestRecord record)
    {
        var manifestPath = string.Empty;
        try
        {
            manifestPath = _manifests.Save(record);
        }
        catch (Exception)
        {
        }

        return new OrganizeResult { Manifest = record, ManifestPath = manifestPath };
    }

    public RestoreResult Restore(ManifestRecord manifest)
    {
        var result = new RestoreResult();

        foreach (var entry in manifest.Entries.Where(e => e.Status == StatusMoved).Reverse())
        {
            if (!_fileOps.Exists(entry.Target))
            {
                result.Skipped++;
                result.Entries.Add(new RestoreEntry
                {
                    Source = entry.Source,
                    Target = entry.Target,
                    Status = StatusSkipped,
                    Note = "整理后的位置已不存在（可能已被手动移动或删除），跳过"
                });
                continue;
            }

            var isDirectory = entry.Kind == OrganizeKind.Folder;
            var outcome = _fileOps.Move(entry.Target, entry.Source, isDirectory);

            if (outcome.Success)
            {
                result.Restored++;
                result.Entries.Add(new RestoreEntry
                {
                    Source = entry.Source,
                    Target = entry.Target,
                    Status = "已还原",
                    Note = string.Equals(outcome.FinalTarget, entry.Source, StringComparison.OrdinalIgnoreCase)
                        ? null
                        : $"原位置已有同名项，已还原为「{Path.GetFileName(outcome.FinalTarget)}」"
                });
            }
            else if (outcome.IsRecoverable)
            {
                result.Skipped++;
                result.Entries.Add(new RestoreEntry
                {
                    Source = entry.Source,
                    Target = entry.Target,
                    Status = StatusSkipped,
                    Note = $"被占用或权限不足，已跳过：{outcome.Error}"
                });
            }
            else
            {
                result.Failed++;
                result.Entries.Add(new RestoreEntry
                {
                    Source = entry.Source,
                    Target = entry.Target,
                    Status = StatusFailed,
                    Note = outcome.Error
                });
            }
        }

        return result;
    }

    public RestoreResult RestoreLeftovers(string paneDirectory)
    {
        var result = new RestoreResult();

        if (string.IsNullOrWhiteSpace(paneDirectory) || !Directory.Exists(paneDirectory)) return result;

        var desktop = _locations.GetDesktopDirectories()
            .FirstOrDefault(l => !l.IsCommon && Directory.Exists(l.Path))?.Path;

        if (string.IsNullOrWhiteSpace(desktop)) return result;

        List<FileSystemInfo> infos;
        try
        {
            infos = new DirectoryInfo(paneDirectory).EnumerateFileSystemInfos().ToList();
        }
        catch (Exception)
        {
            return result;
        }

        foreach (var info in infos)
        {
            if (info.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;

            var isDirectory = info is DirectoryInfo;
            var outcome = _fileOps.Move(info.FullName, Path.Combine(desktop, info.Name), isDirectory);

            if (outcome.Success)
            {
                result.Restored++;
                result.Entries.Add(new RestoreEntry
                {
                    Source = outcome.FinalTarget,
                    Target = info.FullName,
                    Status = "已还原",
                    Note = "无整理记录，已移回桌面"
                });
            }
            else if (outcome.IsRecoverable)
            {
                result.Skipped++;
                result.Entries.Add(new RestoreEntry
                {
                    Source = Path.Combine(desktop, info.Name),
                    Target = info.FullName,
                    Status = StatusSkipped,
                    Note = $"被占用或权限不足，已跳过：{outcome.Error}"
                });
            }
            else
            {
                result.Failed++;
                result.Entries.Add(new RestoreEntry
                {
                    Source = Path.Combine(desktop, info.Name),
                    Target = info.FullName,
                    Status = StatusFailed,
                    Note = outcome.Error
                });
            }
        }

        return result;
    }

    private static IReadOnlyList<string> GetTargetDirectories(OrganizeTargets? targets)
    {
        if (targets is null || string.IsNullOrWhiteSpace(targets.RootDirectory)) return Array.Empty<string>();
        return new[] { targets.RootDirectory };
    }

    
    private static bool IsSameOrUnder(string path, string root)
    {
        try
        {
            var p = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var r = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return p.Equals(r, StringComparison.OrdinalIgnoreCase) ||
                   p.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}

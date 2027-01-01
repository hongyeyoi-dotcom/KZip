using System;
using System.Collections.Generic;
using System.Linq;

namespace KZip;

public static class DragPayloadBuilder
{
    public static List<DragPayloadItem> Build(
        ArchiveSession session,
        IReadOnlyList<ArchiveItem> selected,
        bool includeDirectories = false)
    {
        var result = new List<DragPayloadItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddDirectory(string name)
        {
            if (name.Length == 0 || !seen.Add(name))
            {
                return;
            }

            result.Add(new DragPayloadItem
            {
                Name = name,
                IsDirectory = true,
                Size = 0,
                Modified = null,
            });
        }

        void AddFile(string name, ArchiveItem item)
        {
            if (name.Length == 0 || !seen.Add(name))
            {
                return;
            }

            result.Add(new DragPayloadItem
            {
                Name = name,
                IsDirectory = false,
                Size = item.Size,
                Modified = item.Modified,
                Entry = item,
            });
        }

        void Walk(string folderKey, string prefix)
        {
            if (includeDirectories)
            {
                AddDirectory(prefix);
            }

            foreach (var sub in session.FoldersIn(folderKey))
            {
                var leaf = sub[(sub.LastIndexOf('/') + 1)..];
                Walk(sub, prefix + "\\" + leaf);
            }

            foreach (var file in session.FilesIn(folderKey))
            {
                AddFile(prefix + "\\" + file.Name, file);
            }
        }

        foreach (var item in selected)
        {
            if (item.IsDirectory)
            {
                Walk(item.Key, item.Name);
            }
            else
            {
                AddFile(item.Name, item);
            }
        }

        return result;
    }
}

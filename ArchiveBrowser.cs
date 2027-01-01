using System.Drawing.Drawing2D;

namespace KZip;

public sealed partial class MainForm
{
    private const int VirtualThreshold=1000;
    private readonly Dictionary<string,TreeNode> _folderNodes=new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int,ListViewItem> _renderedRows=new();
    private object[] _visibleRows=[];
    private bool _updatingBrowser;
    private bool _changingSelection;
    private static readonly object PendingChildren=new();

    private void RebuildTree()
    {
        _updatingBrowser=true;
        _tree.BeginUpdate();
        try
        {
            _tree.Nodes.Clear();
            _folderNodes.Clear();
            if(_session==null) return;
            var icon=ShellIcons.ForArchive(_session.Name);
            var root=new TreeNode(_session.Name,icon,icon) {Tag="",ToolTipText=_session.Name};
            _folderNodes[""]=root;
            PopulateBranch(root);
            if(_session.Items.Count<VirtualThreshold && _session.Folders.Count<160)
                foreach(var folder in _session.Folders.Where(k=>k.Length>0).OrderBy(k=>k.Length))
                    if(_folderNodes.TryGetValue(folder,out var node)) PopulateBranch(node);
            _tree.Nodes.Add(root);
            root.Expand();
            _tree.SelectedNode=root;
        }
        finally
        {
            _tree.EndUpdate();
            _updatingBrowser=false;
        }
    }

    private void PopulateBranch(TreeNode node)
    {
        if(_session==null || node.Tag is not string path || path.StartsWith(FileNodePrefix,StringComparison.Ordinal)) return;
        if(node.Nodes.Count!=0)
        {
            if(!ReferenceEquals(node.Nodes[0].Tag,PendingChildren)) return;
            node.Nodes.Clear();
        }
        var folderIcon=ShellIcons.ForFolder();
        var children=new List<TreeNode>();
        foreach(var folder in _session.FoldersIn(path))
        {
            var sub=new TreeNode(folder[(folder.LastIndexOf('/')+1)..],folderIcon,folderIcon) {Tag=folder,ToolTipText=folder};
            _folderNodes[folder]=sub;
            if(_session.FoldersIn(folder).Count!=0 || _session.FilesIn(folder).Count!=0)
                sub.Nodes.Add(new TreeNode {Tag=PendingChildren});
            children.Add(sub);
        }
        foreach(var file in _session.FilesIn(path))
        {
            var icon=ShellIcons.ForFile(file.Name);
            children.Add(new TreeNode(file.Name,icon,icon) {Tag=FileNodePrefix+file.Key,ToolTipText=file.Key});
        }
        node.Nodes.AddRange(children.ToArray());
    }

    private void SelectTreeNode(string folder)
    {
        if(_session==null || !_session.Folders.Contains(folder)) return;
        var path=new Stack<string>();
        for(string key=folder;!_folderNodes.ContainsKey(key);key=ArchiveSession.ParentOf(key))
        {
            if(key.Length==0) return;
            path.Push(key);
        }
        while(path.TryPop(out var key))
        {
            if(!_folderNodes.TryGetValue(ArchiveSession.ParentOf(key),out var parent)) return;
            parent.Expand();
        }
        if(!_folderNodes.TryGetValue(folder,out var node)) return;
        if(_tree.SelectedNode==node) ShowFolder(folder);
        else _tree.SelectedNode=node;

        if (!node.IsVisible || node.Bounds.Left >= _tree.ClientSize.Width-_tree.Indent)
            node.EnsureVisible();
    }

    private void ShowFolder(string folder)
    {
        _currentFolder=folder;
        _updatingBrowser=true;
        try { _searchBox.Clear(); }
        finally { _updatingBrowser=false; }
        RefreshList();
    }

    private void RefreshList()
    {
        if(_session==null || _updatingBrowser) return;
        var query=_searchBox.Text.Trim();
        var folders=_session.FoldersIn(_currentFolder);
        var files=_session.FilesIn(_currentFolder);
        var rows=new List<object>(folders.Count+files.Count+1);
        if(_currentFolder.Length>0) rows.Add(ParentRowTag);
        bool descendingName=_sortColumn==0 && !_sortAscending;
        for(int i=0;i<folders.Count;i++)
        {
            var path=folders[descendingName ? folders.Count-1-i : i];
            if(query.Length==0 || path.AsSpan(path.LastIndexOf('/')+1).Contains(query,StringComparison.OrdinalIgnoreCase))
                rows.Add(path);
        }
        IEnumerable<ArchiveItem> filtered=query.Length==0 ? files :
            files.Where(f=>f.Name.Contains(query,StringComparison.OrdinalIgnoreCase));
        if(_sortColumn>0)
        {
            var sorted=filtered.ToList();
            Comparison<ArchiveItem> compare=_sortColumn switch
            {
                1 => (a,b)=>a.Size.CompareTo(b.Size),
                2 => (a,b)=>a.CompressedSize.CompareTo(b.CompressedSize),
                3 => (a,b)=>Nullable.Compare(a.Modified,b.Modified),
                4 => (a,b)=>string.Compare(a.Method,b.Method,StringComparison.OrdinalIgnoreCase),
                _ => (a,b)=>a.Crc.CompareTo(b.Crc)
            };
            sorted.Sort((a,b)=>{
                int order=_sortAscending ? compare(a,b) : compare(b,a);
                return order!=0 ? order : StringComparer.OrdinalIgnoreCase.Compare(a.Name,b.Name);
            });
            filtered=sorted;
        }
        else if(descendingName) filtered=filtered.Reverse();
        rows.AddRange(filtered);

        SetBrowserRows(rows.ToArray(),folders.Count+files.Count>=VirtualThreshold);
        _pathBox.Text=_currentFolder.Length==0 ? _session.Name : _session.Name+"/"+_currentFolder;
        UpdateStatus();
        UpdateEmptyState();
    }

    private int VisibleContentCount => _visibleRows.Length-(_currentFolder.Length>0 ? 1 : 0);

    private void SetBrowserRows(object[] rows,bool virtualMode)
    {
        _changingSelection=true;
        _list.BeginUpdate();
        try
        {
            _hoverIndex=-1;
            _list.SelectedIndices.Clear();
            if(_list.VirtualMode) _list.VirtualListSize=0;
            else _list.Items.Clear();
            _renderedRows.Clear();
            _visibleRows=rows;
            if(_list.VirtualMode!=virtualMode) _list.VirtualMode=virtualMode;
            if(virtualMode) _list.VirtualListSize=rows.Length;
            else _list.Items.AddRange(rows.Select(BuildBrowserRow).ToArray());
        }
        finally
        {
            _list.EndUpdate();
            _changingSelection=false;
        }
        if(rows.Length>0 && _list.IsHandleCreated) _list.EnsureVisible(0);
    }

    private ListViewItem BuildBrowserRow(object tag)
    {
        ListViewItem row;
        if(tag is ArchiveItem file)
        {
            row=new ListViewItem(file.Name,ShellIcons.ForFile(file.Name)) {Tag=file,ToolTipText=file.Key};
            row.SubItems.Add(file.DisplaySize);
            row.SubItems.Add(ArchiveItem.FormatSize(file.CompressedSize));
            row.SubItems.Add(file.Modified?.ToString("yyyy-MM-dd HH:mm") ?? "");
            row.SubItems.Add(file.Method=="None" ? "存储" : file.Method);
            row.SubItems.Add(file.Crc==0 ? "" : file.Crc.ToString("X8"));
        }
        else
        {
            var name=tag is string folder ? folder[(folder.LastIndexOf('/')+1)..] : "..";
            row=new ListViewItem(name,ShellIcons.ForFolder()) {Tag=tag,ToolTipText=tag as string ?? "返回上级"};
            row.SubItems.AddRange(new[]{"","","","文件夹",""});
        }
        FillRowImages(_list.SmallImageList!);
        return row;
    }

    private static void FillRowImages(ImageList padded)
    {
        var shell=ShellIcons.Images;
        if(padded.Images.Count<shell.Images.Count)
        {
            _=padded.Handle;
            while(padded.Images.Count<shell.Images.Count)
            {
                using var bitmap=new Bitmap(padded.ImageSize.Width,padded.ImageSize.Height);
                using var g=Graphics.FromImage(bitmap);
                shell.Draw(g,0,(bitmap.Height-shell.ImageSize.Height)/2,padded.Images.Count);
                padded.Images.Add(bitmap);
            }
        }
    }

    private void RetrieveBrowserRow(object? sender,RetrieveVirtualItemEventArgs e)
    {
        if((uint)e.ItemIndex>=(uint)_visibleRows.Length) { e.Item=new ListViewItem(""); return; }
        if(!_renderedRows.TryGetValue(e.ItemIndex,out var row))
        {
            if(_renderedRows.Count>=512) _renderedRows.Clear();
            _renderedRows[e.ItemIndex]=row=BuildBrowserRow(_visibleRows[e.ItemIndex]);
        }
        e.Item=row;
    }

    private void SearchBrowserRows(object? sender,SearchForVirtualItemEventArgs e)
    {
        if(!e.IsTextSearch || string.IsNullOrEmpty(e.Text)) return;
        for(int n=0;n<_visibleRows.Length;n++)
        {
            int index=(Math.Max(0,e.StartIndex)+n)%_visibleRows.Length;
            var name=_visibleRows[index] switch
            {
                ArchiveItem file=>file.Name,
                string path=>path[(path.LastIndexOf('/')+1)..],
                _=>""
            };
            if(!name.StartsWith(e.Text,StringComparison.CurrentCultureIgnoreCase)) continue;
            e.Index=index;
            return;
        }
    }

    private void RefreshSortedRows()
    {
        var selected=_list.SelectedIndices.Cast<int>().Select(i=>_visibleRows[i]).ToHashSet();
        RefreshList();
        if(selected.Count==0) return;
        _changingSelection=true;
        _list.BeginUpdate();
        try
        {
            for(int i=0;i<_visibleRows.Length;i++)
                if(selected.Contains(_visibleRows[i])) _list.SelectedIndices.Add(i);
            if(_list.SelectedIndices.Count!=0)
            {
                int first=_list.SelectedIndices[0];
                _list.Items[first].Focused=true;
                _list.EnsureVisible(first);
            }
        }
        finally
        {
            _list.EndUpdate();
            _changingSelection=false;
        }
        UpdateStatus();
    }

    private void SelectAllItems()=>ChangeSelection(false);
    private void InvertSelection()=>ChangeSelection(true);
    private void ChangeSelection(bool invert)
    {
        _changingSelection=true;
        _list.BeginUpdate();
        try
        {
            var old=invert ? _list.SelectedIndices.Cast<int>().ToHashSet() : null;
            _list.SelectedIndices.Clear();
            for(int i=0;i<_visibleRows.Length;i++)
                if(!ReferenceEquals(_visibleRows[i],ParentRowTag) && old?.Contains(i)!=true)
                    _list.SelectedIndices.Add(i);
        }
        finally
        {
            _list.EndUpdate();
            _changingSelection=false;
        }
        UpdateStatus();
    }

    private List<ArchiveItem> SelectedItems()
    {
        var result=new List<ArchiveItem>();
        if(_session==null) return result;
        foreach(int index in _list.SelectedIndices)
        {
            if((uint)index>=(uint)_visibleRows.Length) continue;
            if(_visibleRows[index] is ArchiveItem file) result.Add(file);
            else if(_visibleRows[index] is string folder) result.Add(_session.DirectoryItem(folder));
        }
        return result;
    }

    private List<ArchiveItem> SelectionOrCurrentFolder()
    {
        var selected=SelectedItems();
        if(_list.SelectedIndices.Count>0 || _session==null) return selected;
        if(string.IsNullOrWhiteSpace(_searchBox.Text))
            return _session.ContentsUnder(_currentFolder).ToList();
        foreach(var tag in _visibleRows)
        {
            if(tag is ArchiveItem file) selected.Add(file);
            else if(tag is string folder) selected.AddRange(_session.ContentsUnder(folder));
        }
        return selected;
    }

    private ArchiveEmptyState? _emptyState;
    private void UpdateEmptyState()
    {
        if(_emptyState==null) return;
        bool search=!string.IsNullOrWhiteSpace(_searchBox.Text);
        bool up=_currentFolder.Length!=0;
        bool show=_session!=null && VisibleContentCount==0;
        _emptyState.Visible=show;
        _list.Visible=!show;
        if(show) _emptyState.Display(search,up,_paintSkin);
    }

    private void DrawArchiveNode(object? sender,DrawTreeNodeEventArgs e)
    {
        var node=e.Node;
        if(node==null || e.Bounds.Height<=0) return;
        var g=e.Graphics;
        var skin=_paintSkin;
        var selected=node.IsSelected;
        var bounds=new Rectangle(0,e.Bounds.Top,_tree.ClientSize.Width,e.Bounds.Height);
        using var background=new SolidBrush(_tree.BackColor);
        g.FillRectangle(background,bounds);
        var state=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        var text=node.Bounds;
        var iconWidth=_tree.ImageList?.ImageSize.Width ?? 0;
        bool roomForMarker=text.Left>=iconWidth+_tree.Indent;
        if(selected && bounds.Width>16)
        {
            int left=roomForMarker ? 5 : -8;
            int right=!roomForMarker && text.Right>=bounds.Right-8 ? bounds.Right+8 : bounds.Right-5;
            ArchiveArtwork.Tile(g,new(left,bounds.Top+1,right-left,bounds.Height-2),7,
                Skin.Blend(_tree.BackColor,skin.Accent,_tree.Focused ? .17f : .11f));
            if (roomForMarker)
                ArchiveArtwork.Tile(g,new(5,bounds.Top+8,3,Math.Max(3,bounds.Height-16)),1.5f,skin.Accent);
        }
        int y=bounds.Top+bounds.Height/2;
        if(_tree.ImageList is { } icons)
        {
            int size=icons.ImageSize.Width;
            int x=text.Left-size+2;
            if(node.Nodes.Count!=0)
            {
                using var pen=new Pen(selected ? skin.Accent : skin.Muted,1.65f) {StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
                int mid=x-_tree.Indent/2+2;
                if(node.IsExpanded)
                    g.DrawLines(pen,new Point[]{new(mid-4,y-2),new(mid,y+2),new(mid+4,y-2)});
                else
                    g.DrawLines(pen,new Point[]{new(mid-2,y-4),new(mid+2,y),new(mid-2,y+4)});
            }
            if(x+size>3 && node.ImageIndex>=0 && node.ImageIndex<icons.Images.Count)
                icons.Draw(g,x,y-icons.ImageSize.Height/2,node.ImageIndex);
        }
        g.Restore(state);

        bool truncated=text.Right>bounds.Right;
        int start=text.Left+(!truncated && text.Right>=bounds.Right-8 ? 2 : 5);
        var area=new Rectangle(start,bounds.Top,truncated ? bounds.Right-start-11 : text.Width,bounds.Height);
        if (area.Width<=0) return;
        var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|
            TextFormatFlags.NoPadding|TextFormatFlags.PreserveGraphicsClipping;
        if (truncated) flags|=TextFormatFlags.EndEllipsis;
        TextRenderer.DrawText(g,node.Text,_tree.Font,area,selected ? Skin.Blend(skin.Text,skin.Accent,.55f) : _tree.ForeColor,flags);
    }
}

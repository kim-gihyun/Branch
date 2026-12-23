using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace BranchMac;

public partial class Explorer : Window
{
    Entry tree, current;
    CancellationTokenSource work = new(), modal = new(), filtering = new();
    readonly DispatcherTimer debounce = new(){Interval=TimeSpan.FromMilliseconds(280)};
    readonly DispatcherTimer watcherTick = new(){Interval=TimeSpan.FromSeconds(4)};
    FileSystemWatcher watcher;
    volatile bool dirty;
    bool scanning, mutating, busy, closed;
    int mode, order, days=180;
    string folder;
    Entry Selected => (Items.SelectedItem as FileRow)?.Item;
    public Explorer()
    {
        InitializeComponent();
        Opened += async (_,_) =>
        {
            if (App.Smoke != null) { await Smoke(); return; }
            WatchUpdates();
            _ = Load(MacPlatform.Home);
            if (Agents.SetupDue()) SetupAgent();
        };
        Closing += (_,e) => { if (mutating) e.Cancel = true; };
        Closed += (_,_) => { closed=true; watcher?.Dispose(); work.Cancel(); modal.Cancel(); filtering.Cancel(); debounce.Stop(); watcherTick.Stop(); updateTimer.Stop(); };
        PointerMoved += (_,e) => Stars.CursorPoint=e.GetPosition(Stars);
        KeyDown += (_,e) => {
            if (e.Key==Key.Escape && Shade.IsVisible) { Dismiss(); e.Handled=true; }
            else if (!Shade.IsVisible && e.KeyModifiers.HasFlag(KeyModifiers.Meta))
            {
                if (e.Key==Key.F) Search.Focus();
                if (e.Key==Key.I) Chat();
                if (e.Key==Key.R && folder!=null) _=Load(folder,true);
            }
        };
        Home.Click += (_,_) => _=Load(MacPlatform.Home);
        Mac.Click += (_,_) => _=Load("/");
        Desktop.Click += (_,_) => _=Load(Path.Combine(MacPlatform.Home,"Desktop"));
        Downloads.Click += (_,_) => _=Load(Path.Combine(MacPlatform.Home,"Downloads"));
        Documents.Click += (_,_) => _=Load(Path.Combine(MacPlatform.Home,"Documents"));
        Browse.Click += async (_,_) => {
            var choice=await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title="Choose a folder or disk" });
            if (choice.FirstOrDefault()?.TryGetLocalPath() is string path) await Load(path);
        };
        Up.Click += (_,_) => {
            if (mode!=0 || Search.Text?.Length>0) Go(current);
            else if (current?.Parent!=null) Go(current.Parent);
            else if (current!=null && Directory.GetParent(current.Full) is { } parent) _=Load(parent.FullName);
        };
        Refresh.Click += (_,_) => { if (scanning) work.Cancel(); else if (folder!=null) _=Load(folder,true); };
        ProjectsTool.Click += (_,_)=>OpenInsights(InsightsWindow.Projects);
        FreeTool.Click += (_,_)=>OpenInsights(InsightsWindow.Goal);
        FileDNA.Click += (_,_)=>OpenInsights(InsightsWindow.DNA);
        Largest.Click += (_,_)=> ShowMode(1);
        Inactive.Click += (_,_)=> ShowMode(2);
        Duplicates.Click += (_,_)=> ReviewCopies();
        Outputs.Click += (_,_)=> ChatFiles();
        Sort.Click += (_,_)=> { order=(order+1)%3; Populate(); };
        Search.TextChanged += (_,_)=> { debounce.Stop(); debounce.Start(); };
        debounce.Tick += (_,_)=> { debounce.Stop(); Populate(); };
        Items.SelectionChanged += (_,_)=> Actions();
        Items.DoubleTapped += (_,_)=> OpenSelected();
        Items.KeyDown += (_,e)=> { if(e.Key==Key.Enter) OpenSelected(); };
        ViewFolder.Click += (_,_)=> OpenSelected();
        Reveal.Click += (_,_)=> { if(Selected!=null) TryOpen(Selected.Full,true); };
        Trash.Click += (_,_)=> { if(Selected!=null) ConfirmTrash(Selected); };
        Ask.Click += (_,_)=> Chat();
        CloseDialog.Click += (_,_)=> Dismiss();
        Updates.Click += (_,_)=> UpdatePanel();
        MapArea.SizeChanged += (_,_)=> DrawMap();
        SizeChanged += (_,_)=> Dialog.MaxHeight=Math.Max(320,Math.Min(680,Bounds.Height-60));
        watcherTick.Tick += (_,_)=> {
            if(dirty && !busy && !scanning && !Shade.IsVisible && folder!=null && tree?.Count<100000)
                _=Load(folder,true);
            else if (dirty && !scanning) Status.Text="Changes detected   ·   Refresh to update large folders";
        };
        watcherTick.Start();
        Actions();
    }
    void Watch(string path)
    {
        watcher?.Dispose(); watcher=null; dirty=false;
        if (!OperatingSystem.IsMacOS() || path=="/" || App.Smoke!=null) return;
        try
        {
            watcher=new FileSystemWatcher(path){ IncludeSubdirectories=true, NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.Size|NotifyFilters.LastWrite };
            void Changed(object s,FileSystemEventArgs e) { if(!e.FullPath.StartsWith(MacPlatform.State+"/",StringComparison.Ordinal)) dirty=true; }
            watcher.Changed+=Changed; watcher.Created+=Changed; watcher.Renamed+=Changed; watcher.Deleted+=Changed;
            watcher.Error+=(_,_)=>dirty=true;
            watcher.EnableRaisingEvents=true;
        }
        catch { watcher?.Dispose(); watcher=null; }
    }
    async Task Load(string path,bool refresh=false)
    {
        work.Cancel(); work=new();
        var token=work.Token;
        var previous=refresh ? current?.Full : null;
        scanning=true;
        folder=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        Refresh.Content="Stop"; Status.Text="Scanning   ·   "+folder; Watch(folder);
        if(!refresh)
        {
            filtering.Cancel(); Items.ItemsSource=null; tree=current=null; Map.Children.Clear();
            TitleText.Text=folder=="/" ? "This Mac" : Path.GetFileName(folder);
            Location.Text=folder; Totals.Text="Reading folders…"; Empty.Text="Scanning…"; Empty.IsVisible=true;
        }
        try
        {
            var dir=new DirectoryInfo(folder);
            var root=await Task.Run(()=>FastScan.Read(dir,token,null),token);
            if (token.IsCancellationRequested) return;
            tree=root;
            Entry target=root;
            if (previous!=null && previous!=root.Full)
                foreach(var part in Path.GetRelativePath(root.Full,previous).Split(Path.DirectorySeparatorChar))
                {
                    var next=target.Dirs.FirstOrDefault(d=>d.Name==part);
                    if(next==null) break;
                    target=next;
                }
            Go(target,refresh);
            Status.Text=$"{tree.Count:N0} files indexed   ·   {tree.Skipped:N0} skipped   ·   {DateTime.Now:t}";
        }
        catch(Exception ex)
        {
            if (token!=work.Token || closed) return;
            Totals.Text=tree==null?"No index":Totals.Text;
            Status.Text=ex is OperationCanceledException?"Scan stopped.":"Could not read this folder. Check Files & Folders permissions in System Settings.";
            Empty.Text=Status.Text;
        }
        finally { if (token==work.Token) { scanning=false; Refresh.Content="Refresh"; } }
    }

    void Go(Entry dir,bool preserve=false)
    {
        if(dir==null)return;
        current=dir;
        if(!preserve){mode=order=0; Search.Text=""; debounce.Stop();}
        TitleText.Text=dir.Name; Totals.Text=$"{dir.Size}   ·   {dir.Count:N0} files   ·   {dir.Dirs.Count:N0} folders";
        Location.Text=dir.Full; ToolTip.SetTip(Location,dir.Full);
        DrawMap(); Populate();
    }
    async void OpenInsights(int view,string goal=null)
    {
        if(mutating)return;
        var f=Selected;
        Asset source=f?.Folder==false?new Asset(f.Full,f.Bytes,f.Stamp):null;
        bool refresh=false;
        var tools=new InsightsWindow(this,view,source,path=>TryOpen(path,true),_=>refresh=true,goal);
        await tools.ShowDialog(this);
        if(refresh && folder!=null)await Load(folder,true);
    }
    void Actions()
    {
        ViewFolder.IsEnabled=Selected?.Folder==true;
        FileDNA.IsEnabled=Selected?.Folder==false;
        Reveal.IsEnabled=Selected!=null;
        Trash.IsEnabled=Selected!=null && Review.Allowed(Selected);
        ToolTip.SetTip(Trash,Trash.IsEnabled ? "Review before moving to Trash" : "Only unprotected items inside Home can be moved");
    }
    void OpenSelected()
    {
        if (Selected is not Entry item) return;
        if(item.Folder) Go(item); else TryOpen(item.Full,true);
    }
    void TryOpen(string path,bool reveal=false)
    {
        try { MacPlatform.Open(path,reveal); }
        catch { Status.Text="Could not open Finder or the default browser."; }
    }
    void ShowMode(int next,int age=180) { mode=next;days=age;order=0;Search.Text="";debounce.Stop();Populate(); }

    sealed class FileRow(Entry entry,Entry parent)
    {
        public Entry Item=>entry;
        public string Kind=>entry.Folder?"DIR":Path.GetExtension(Name).TrimStart('.').ToUpperInvariant() switch {
            ""=>"FILE",var ext=>ext[..Math.Min(5,ext.Length)] };
        public string Name=>entry.Name;
        public string Size=>entry.Size;
        public string Detail=>entry.Folder?$"{entry.Count:N0} files":entry.Parent==parent?entry.Stamp.ToLocalTime().ToString("MMM d, yyyy"):Path.GetRelativePath(parent.Full,entry.Parent.Full);
    }
    async void Populate()
    {
        filtering.Cancel(); filtering=new();
        var ct=filtering.Token;
        var root=current;
        if(root==null)return;
        var term=Search.Text?.Trim()??"";
        int view=mode, sort=order, age=days;
        bool deep=term!="" || view!=0;
        Sort.Content=new[]{"Size ↓","Name","Date ↓"}[sort];
        ListTitle.Text=term!=""?"Search results":new[]{"Contents","Largest files","Older files"}[view];
        Empty.IsVisible=false; ListHint.Text="Sorting…";
        try
        {
            var rows=await Task.Run(()=>{
                var cutoff=DateTime.UtcNow.AddDays(-age);
                IEnumerable<Entry> source=deep?root.All(view==0):root.Dirs.Concat(root.Files);
                source=source.Where(e=>{
                    ct.ThrowIfCancellationRequested();
                    return (term==""||e.Name.Contains(term,StringComparison.OrdinalIgnoreCase)) &&
                           (view!=2 || (e.Stamp>new DateTime(1980,1,1) && e.Stamp<cutoff && Review.Candidate(e)));
                });
                var sorted=sort switch {
                    1=>source.OrderBy(x=>x.Name,StringComparer.OrdinalIgnoreCase),
                    2=>source.OrderByDescending(x=>x.Stamp),
                    _=>source.OrderByDescending(x=>x.Bytes)
                };
                return (deep?sorted.Take(3001):sorted).Select(e=>new FileRow(e,root)).ToList();
            },ct);
            if(ct.IsCancellationRequested)return;
            bool capped=deep && rows.Count>3000;
            if(capped)rows.RemoveAt(3000);
            Items.ItemsSource=rows;
            if(rows.Count>0)Items.ScrollIntoView(0);
            Empty.IsVisible=rows.Count==0;Empty.Text=deep?"No matching files":"This folder is empty or inaccessible.";
            ListHint.Text=(capped?"First 3,000 results":$"{rows.Count:N0} items")+(view==2?$"   ·   Last modified over {age} days ago":"   ·   Double-click to open or reveal");
            Actions();
        }
        catch(OperationCanceledException){}
    }

    void DrawMap()
    {
        Map.Children.Clear();
        var root=current; double w=MapArea.Bounds.Width,h=MapArea.Bounds.Height;
        if(root==null || w<250 || h<150)return;
        double a=Math.Min(160,w*.39), x=a+Math.Min(74,w*.15), center=h/2;
        var branches=root.Dirs.Take(Math.Clamp((int)(h/81),1,7)).ToList();
        double gap=Math.Min(92,h/Math.Max(branches.Count,1));
        void Place(Control c,double left,double top)
        {
            Canvas.SetLeft(c,left); Canvas.SetTop(c,top); Map.Children.Add(c);
        }
        var colors=new[]{"#89B4FA","#63D7BD","#E6A679","#BEA4F5","#6BC7E7","#ABC981","#D394AB"};
        void Card(Entry e,double left,double y,double width,string color,bool main)
        {
            var content=new StackPanel {Spacing=4,Width=width-28};
            content.Children.Add(new TextBlock {Text=e.Name,FontWeight=FontWeight.SemiBold,FontSize=14,TextTrimming=TextTrimming.CharacterEllipsis});
            content.Children.Add(new TextBlock {Text=e.Size+" · "+e.Count.ToString("N0")+" files",FontSize=11,Foreground=Brush.Parse("#BFCBDB"),TextTrimming=TextTrimming.CharacterEllipsis});
            var line=new Border {Background=Brush.Parse("#1DFFFFFF"),CornerRadius=new CornerRadius(2),Height=3,Margin=new Thickness(0,4,0,0)};
            line.Child=new Border {Height=3,Background=Brush.Parse(color),Width=(width-28)*(main?1:Math.Clamp((double)e.Bytes/Math.Max(1,root.Bytes),.012,1)),HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Left,CornerRadius=new CornerRadius(2)};
            content.Children.Add(line);
            var b=new Button {Content=content,Width=width,Height=68,Background=Brush.Parse(main?"#F122324A":"#ED1B232F"),BorderBrush=Brush.Parse(main?"#7EABEB":"#354357"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(13),Padding=new Thickness(11,7)};
            b.Click+=(_,_)=>Go(main?e.Parent??e:e);
            ToolTip.SetTip(b,main?"Parent folder":e.Full);
            Place(b,left,y-34);
        }
        for(int i=0;i<branches.Count;i++)
        {
            double y=center+(i-(branches.Count-1)*.5)*gap;
            var shape=new StreamGeometry();
            using(var g=shape.Open())
            {
                g.BeginFigure(new Point(a,center),false);
                g.CubicBezierTo(new Point((a+x)/2,center),new Point((a+x)/2,y),new Point(x,y));
                g.EndFigure(false);
            }
            Place(new Avalonia.Controls.Shapes.Path {Data=shape,Stroke=Brush.Parse(colors[i]),Opacity=.65,StrokeThickness=1.5},0,0);
            Card(branches[i],x,y,w-x-2,colors[i],false);
        }
        Card(root,1,center,a,"#8AB9FF",true);
        MapHint.Text=root.Dirs.Count==0?"No subfolders. Files are listed on the right.":$"Showing {branches.Count} of {root.Dirs.Count:N0} folders   ·   Bars show share of size";
    }
}

using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
#if BRANCH_MAC
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls.Primitives;
using Widget = Avalonia.Controls.Control;
using Paint = Avalonia.Media.IBrush;
using FontWeights = Avalonia.Media.FontWeight;
#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using Widget = System.Windows.FrameworkElement;
using Paint = System.Windows.Media.Brush;
#endif
using Path = System.IO.Path;

internal sealed class InsightsWindow : Window
{
    internal const int Projects=0, DNA=1, Goal=2;
    readonly Grid shell=new();
    readonly Border content=new();
    readonly TextBlock status=Text("",12,"Secondary");
    readonly StackPanel nav=Row();
    readonly Button[] buttons=new Button[3];
    readonly Action<string> reveal, changed;
    CancellationTokenSource job=new(), filter=new();
    // Reuse names briefly across dialogs. Cleanup never consults this snapshot.
    sealed class Catalog(Asset[] items)
    {
        internal readonly Asset[] Items=items;
        internal readonly long Created=Environment.TickCount64;
        internal List<FileCluster> Groups;
    }
    static Catalog recent;
    static async Task Expire(long created)
    {
        await Task.Delay(TimeSpan.FromMinutes(2));
        if(recent?.Created==created)recent=null;
    }
    bool reused;
    Asset[] files;
    List<FileCluster> clusters;
    List<Suggestion> pool;
    readonly HashSet<Suggestion> selected=new();
    long target;
    int page;
    bool mutating,closed;
    Asset focus;
    string goalInput="10",projectSearch="";
    bool includeOld;
    string scope =>
#if BRANCH_MAC
        "Home   ·   Local files only";
#else
        "Local fixed drives   ·   Protected locations skipped";
#endif

    internal InsightsWindow(Window owner,int start,Asset source,Action<string> locate,Action<string> notify,string goal=null)
    {
        reveal=locate; changed=notify; focus=source;
        if(recent!=null && Environment.TickCount64-recent.Created<120_000)
        {
            files=recent.Items;clusters=recent.Groups;reused=true;
        }
        if(goal!=null)goalInput=goal;
        FontFamily=owner.FontFamily; FontSize=13;
        Title="Branch   ·   Projects, File DNA & cleanup";
        Width=1080;Height=765;MinWidth=860;MinHeight=570;
#if BRANCH_MAC
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
#else
        Owner=owner;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Width=Math.Min(Width,SystemParameters.WorkArea.Width-24);Height=Math.Min(Height,SystemParameters.WorkArea.Height-24);
        Resources.MergedDictionaries.Add(owner.Resources);
#endif
        Background=C("Paper"); Foreground=C("Ink");
        var top=Row(Text("Branch",20,"Ink",true),Gap(22),nav);
        string[] labels={"Projects","File DNA","Free up space"};
        for(int n=0;n<labels.Length;n++)
        {
            int index=n;
            buttons[n]=Act(labels[n],()=>Start(index));
            nav.Children.Add(buttons[n]);
        }
        var tools=Row(Act("Refresh",()=>{if(mutating)return;recent=null;reused=false;files=null;clusters=null;pool=null;Start(page);}),Act("Close",Close));
        shell.Margin=new Thickness(22,16,22,12);
        shell.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        shell.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
        shell.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        shell.Children.Add(Split(top,tools));
        content.Margin=new Thickness(0,14,0,10);
        Grid.SetRow(content,1);shell.Children.Add(content);
        Grid.SetRow(status,2);shell.Children.Add(status);Content=shell;
        Closing+=(_,e)=>{if(mutating)e.Cancel=true;};
        Closed+=(_,_)=>{closed=true;job.Cancel();filter.Cancel();};
#if BRANCH_MAC
        Opened+=(_,_)=>Start(start);
#else
        Loaded+=(_,_)=>Start(start);
#endif
    }
    static Paint C(string key)
    {
#if BRANCH_MAC
        return Brush.Parse(key switch {
            "Ink" or "Primary"=>"#EDF3FF","Paper" or "Inverse"=>"#0D1016","Secondary"=>"#AAB6CA","Field"=>"#202732",
            "Surface"=>"#161B24","BlueInk"=>"#96BFFF","JadeInk"=>"#72DABA","ClayInk"=>"#F1B687","Danger"=>"#FFB1A1",
            "JadeTint"=>"#243FD6AA","BlueTint"=>"#303985EC","ClayTint"=>"#30F5A672","DangerTint"=>"#33CE5951",
            "Rim"=>"#29FFFFFF","Line"=>"#19FFFFFF",_=>"Transparent"});
#else
        return key=="Clear"?Brushes.Transparent:Palette.Get(key);
#endif
    }
    static TextBlock Text(string value,double size=13,string color="Ink",bool bold=false,bool wrap=false)
    {
        var t=new TextBlock { Text=value,Foreground=C(color),FontSize=size,VerticalAlignment=VerticalAlignment.Center,
            FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal, TextWrapping=wrap?TextWrapping.Wrap:TextWrapping.NoWrap,
            TextTrimming=wrap?TextTrimming.None:TextTrimming.CharacterEllipsis };
        if(!wrap && value.Length>42)
        {
#if BRANCH_MAC
            ToolTip.SetTip(t,value);
#else
            t.ToolTip=value;
#endif
        }
        return t;
    }
    static StackPanel Stack(params Widget[] items)
    {
        var result=new StackPanel();
        foreach(var item in items) result.Children.Add(item);
        return result;
    }
    static StackPanel Row(params Widget[] items)
    {
        var panel=Stack(items);panel.Orientation=Orientation.Horizontal;panel.VerticalAlignment=VerticalAlignment.Center;return panel;
    }
    static Border Gap(double w=0,double h=0)=>new(){Width=w,Height=h};
    static Button Act(string label,Action action,string bg="Field",string fg="Ink")
    {
        var b=new Button { Content=label,Padding=new Thickness(12,8,12,8),Foreground=C(fg),Background=C(bg),
            Margin=new Thickness(0,0,5,0),FontSize=13,VerticalAlignment=VerticalAlignment.Center,BorderThickness=new Thickness(0) };
#if BRANCH_MAC
        b.CornerRadius=new CornerRadius(9);
#endif
        b.Click+=(_,_)=>action();
        return b;
    }
    static Grid Split(Widget left,Widget right,double leftWidth=0)
    {
        var g=new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition{Width=leftWidth>0?new GridLength(leftWidth):new GridLength(1,GridUnitType.Star)});
        g.ColumnDefinitions.Add(new ColumnDefinition{Width=leftWidth>0?new GridLength(1,GridUnitType.Star):GridLength.Auto});
        Grid.SetColumn(right,1);g.Children.Add(left);g.Children.Add(right);return g;
    }
    static Grid Frame(Widget top,Widget body,Widget bottom=null)
    {
        var g=new Grid();g.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        g.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
        g.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        Grid.SetRow(body,1);g.Children.Add(top);g.Children.Add(body);
        if(bottom!=null){Grid.SetRow(bottom,2);g.Children.Add(bottom);}
        return g;
    }
    static Border Card(Widget child,string bg="Surface",double padding=14) => new(){Child=child,Padding=new Thickness(padding),
        CornerRadius=new CornerRadius(14),BorderBrush=C("Line"),BorderThickness=new Thickness(1),Background=C(bg)};
    static ScrollViewer Scroll(Widget content)=>new(){Content=content,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    static TextBox Input(string value)=>new(){Text=value,Padding=new Thickness(10,8,10,8),Foreground=C("Ink"),Background=C("Field"),
        BorderBrush=C("Rim"),BorderThickness=new Thickness(1),FontSize=13,VerticalContentAlignment=VerticalAlignment.Center};
    static Border Rule()=>new(){Height=1,Background=C("Line"),Margin=new Thickness(0,8,0,8)};
    CancellationToken Next()
    {
        job.Cancel();filter.Cancel();job=new();return job.Token;
    }
    void Processing(string message,CancellationToken ct)
    {
        var pause=Act("Stop",()=>{if(ct.IsCancellationRequested)return;job.Cancel();message="Stopped. No files changed.";Error(message);});
        var block=Stack(Text(message,19,"Ink",true),Gap(0,14),pause);
        block.HorizontalAlignment=HorizontalAlignment.Center;block.VerticalAlignment=VerticalAlignment.Center;
        content.Child=block;
    }
    void Error(string message)
    {
        status.Text=scope;
        content.Child=Card(Stack(Text(message,15,"Ink",true,true),Gap(0,15),Row(Act("Try again",()=>Start(page)),Act("Projects",()=>Start(0)))));
    }
    Action<string> ProgressFor(CancellationToken ct)
    {
        IProgress<string> p=new Progress<string>(s=>{if(!ct.IsCancellationRequested && !closed)status.Text=s;});
        return p.Report;
    }
    internal async void Start(int which)
    {
        if(mutating || closed)return;
        var ct=Next(); page=which;
        for(int i=0;i<3;i++){buttons[i].Foreground=C(i==page?"Inverse":"Secondary");buttons[i].Background=C(i==page?"Primary":"Clear");}
        status.Text=scope;
        if(page==Goal){GoalStart();return;}
        try
        {
            if(files==null)
            {
                Processing("Finding local files…",ct);
                var progress=ProgressFor(ct);
                var catalog=await Task.Run(()=>Connections.Scan(ct,progress),ct);
                ct.ThrowIfCancellationRequested();
                files=catalog;recent=new Catalog(files);_=Expire(recent.Created);reused=false;
            }
            if(page==Projects && clusters==null)
            {
                Processing("Connecting project files…",ct);
                var catalog=files;
                var groups=await Task.Run(()=>Connections.Projects(catalog,ct),ct);
                ct.ThrowIfCancellationRequested();clusters=groups;
                if(recent?.Items==catalog)recent.Groups=groups;
            }
            status.Text=$"{files.Length:N0} files   ·   {scope}"+(reused?"   ·   Recent scan. Refresh for changes.":"");
            Browser();
        }
        catch(OperationCanceledException){}
        catch(Exception ex){if(!ct.IsCancellationRequested)Error(ex.Message);}
    }

    void Browser()
    {
        var search=Input(page==Projects?projectSearch:"");
        var left=new StackPanel();
        var details=new Border {Margin=new Thickness(16,0,0,0)};
        var count=Text("",12,"Secondary");
        var header=Stack(Text(page==Projects?"Project Constellations":"File DNA",18,"Ink",true),
            Gap(0,9),Text(page==Projects?"Filter by project or filename":"Find a file by name",12,"Secondary"),Gap(0,6),search,Gap(0,8),count,Gap(0,10));
        content.Child=Split(Card(Frame(header,Scroll(left))),details,276);
        Button active=null;
        void Select(Button b)
        {
            if(active!=null)active.Background=C("Clear");
            active=b;
            if(b!=null)b.Background=C("BlueTint");
        }
        Button Option(string name,string meta,Action action)
        {
            Button b=null;b=Act("",()=>{Select(b);action();},"Clear");
            b.HorizontalAlignment=HorizontalAlignment.Stretch;
            b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            b.Content=Stack(Text(name,13,"Ink",true),Gap(0,4),Text(meta,11.5,"Secondary"));
            b.Margin=new Thickness(0,1,0,1);b.Padding=new Thickness(10,9,10,9);
            left.Children.Add(b);return b;
        }
        void Project(FileCluster group)
        {
            var rows=group.Members.Select(f=>new Relationship(f,f.Kind,f.Folder)).ToList();
            FamilyView(details,group.Title,$"{group.Evidence}   ·   {group.Places:N0} folders   ·   {SpaceGoal.Size(group.Bytes)}",rows,null);
        }
        async void Analyze(Asset source)
        {
            focus=source;
            var catalog=files;
            job.Cancel();job=new();var ct=job.Token;
            var message=Text("Comparing files locally…",15,"Secondary");
            details.Child=Card(Stack(Text(source.Name,18,"Ink",true),Gap(0,10),message,Gap(0,12),Act("Stop",()=>{job.Cancel();message.Text="Comparison stopped.";status.Text=scope;})));
            try
            {
                var progress=ProgressFor(ct);
                var matches=await Task.Run(()=>Connections.Family(source,catalog,ct,progress),ct);
                if(ct.IsCancellationRequested)return;
                status.Text=$"Verified copies   {matches.Count(x=>x.Type=="Identical"):N0}   ·   Other links are suggestions. Text comparison samples up to 250 related documents."+(reused?"   ·   Recent scan":"");
                FamilyView(details,source.Name,source.Full,matches,source);
            }
            catch(OperationCanceledException){}
            catch(Exception ex){if(!ct.IsCancellationRequested)message.Text=ex.Message;}
        }
        var catalog=files;
        int view=page;
        var groups=clusters;
        async void Fill(bool first)
        {
            filter.Cancel();filter=new();var ct=filter.Token;
            string term=search.Text?.Trim()??"";
            if(view==Projects)projectSearch=term;
            try
            {
                if(!first)await Task.Delay(180,ct);
                left.Children.Clear();
                bool Has(string s)=>term.Length==0 || s.Contains(term,StringComparison.OrdinalIgnoreCase);
                if(view==Projects)
                {
                    var found=await Task.Run(()=>groups.Where(c=>Has(c.Title)||c.Members.Any(f=>Has(f.Name))).ToArray(),ct);
                    if(ct.IsCancellationRequested)return;
                    count.Text=$"{found.Length:N0} suggested groups"+(found.Length>100?"   ·   First 100":"");
                    foreach(var c in found.Take(100))
                    {
                        var b=Option(c.Title,$"{c.Members.Length:N0} files   ·   {c.Places} folders",()=>Project(c));
                        if(c==found[0]){Select(b);Project(c);}
                    }
                    if(found.Length==0)details.Child=Card(Text("No matching projects. Branch looks for distinctive words shared across folders. Try another name or refresh after adding files.",14,"Secondary",false,true));
                }
                else
                {
                    var found=await Task.Run(()=>catalog.Where(f=>Has(f.Name) && (term.Length>0||f.Kind!="Other")).OrderByDescending(f=>f.Stamp).Take(101).ToList(),ct);
                    if(ct.IsCancellationRequested)return;
                    count.Text=found.Count>100?"First 100 files   ·   Newest first":$"{found.Count} files";
                    foreach(var f in found.Take(100))
                    {
                        var b=Option(f.Name,f.Folder,()=>Analyze(f));
                        if(f.Full==focus?.Full)Select(b);
                    }
                    if(first && focus!=null)Analyze(!reused?catalog.FirstOrDefault(f=>f.Full==focus.Full)??focus:focus);
                    else if(first)details.Child=Card(Stack(Text("Choose a file",21,"Ink",true),Gap(0,10),
                        Text("See identical copies, possible revisions, exports and references. Comparison reads matching files and limited document excerpts locally. Nothing is uploaded.",14,"Secondary",false,true)));
                }
            }
            catch(OperationCanceledException){}
        }
        search.TextChanged+=(_,_)=>Fill(false);
        Fill(true);
    }

    void FamilyView(Border host,string title,string caption,List<Relationship> rows,Asset source)
    {
        var list=new StackPanel();
        var heading=Text("",13,"Ink",true);
        int offset=0; string filterBy=null;
        var scroller=Scroll(list);
        var controls=Row();
        var groups=rows.GroupBy(x=>x.Type).OrderByDescending(g=>g.Count()).ToArray();
        var map=new Canvas {Width=636,Height=234};
        var random=new Random(159);
        void Position(Widget c,double x,double y){Canvas.SetLeft(c,x);Canvas.SetTop(c,y);map.Children.Add(c);}
        for(int i=0;i<155;i++)Position(new Border{Width=i%5==0?2:1,Height=i%5==0?2:1,Background=C(i%2==0?"Secondary":"BlueInk"),Opacity=.28},random.Next(635),random.Next(232));
        void Render()
        {
            var result=filterBy==null ? rows : rows.Where(x=>x.Type==filterBy).ToList();
            list.Children.Clear();controls.Children.Clear();
            heading.Text=$"{filterBy??"All files"}   ·   {result.Count:N0}";
            if(filterBy!=null)controls.Children.Add(Act("Show all",()=>{filterBy=null;offset=0;Render();},"Clear","BlueInk"));
            if(offset>0)controls.Children.Add(Act("Previous",()=>{offset-=40;Render();}));
            if(offset+40<result.Count)controls.Children.Add(Act("Next",()=>{offset+=40;Render();}));
            if(result.Count==0)list.Children.Add(Text("No relationships found in the scanned locations.",13,"Secondary",false,true));
            foreach(var link in result.Skip(offset).Take(40))
            {
                var f=link.File;
                var actions=Row(Act("Locate",()=>reveal(f.Full),"Clear","BlueInk"),Act("DNA",()=>{focus=f;Start(DNA);}));
                var left=Stack(Text(f.Name,13,"Ink",true),Gap(0,3),Text($"{link.Type}   ·   {SpaceGoal.Size(f.Bytes)}   ·   {f.Stamp.ToLocalTime():dd MMM yyyy}",12,link.Type=="Identical"?"JadeInk":"BlueInk"),
                    Text(link.Evidence,11.5,"Secondary",false,source!=null));
                if(source!=null)left.Children.Add(Text(f.Folder,11,"Secondary"));
                list.Children.Add(Split(left,actions)); list.Children.Add(Rule());
            }
#if BRANCH_MAC
            scroller.Offset=default;
#else
            scroller.ScrollToTop();
#endif
        }
        string[] tones={"Blue","Jade","Clay"};
        int sides=(groups.Length+1)/2;
        for(int i=0;i<groups.Length;i++)
        {
            var g=groups[i];
            bool right=i>=sides;
            int n=right?groups.Length-sides:sides;
            double x=right?530:106,y=117+((right?i-sides:i)-(n-1)*.5)*76;
            var tone=tones[i%3];
            double startX=right?406:230,endX=right?x-81:x+81;
            var line=new Line{Stroke=C(tone+"Ink"),StrokeThickness=1.6,Opacity=.55};
#if BRANCH_MAC
            line.StartPoint=new Point(startX,117);line.EndPoint=new Point(endX,y);
#else
            line.X1=startX;line.Y1=117;line.X2=endX;line.Y2=y;
#endif
            Position(line,0,0);
            var b=Act("",()=>{filterBy=g.Key;offset=0;Render();},"Surface");
            b.Width=162;b.Height=60;b.BorderBrush=C(tone+"Ink");b.BorderThickness=new Thickness(1);
            b.Content=Stack(Text(g.Key,13,tone+"Ink",true),Gap(0,4),Text($"{g.Count():N0} {(g.Count()==1?"file":"files")}   ·   {SpaceGoal.Size(g.Sum(l=>l.File.Bytes))}",11,"Secondary"));
            Position(b,x-81,y-30);
        }
        var core=Act("",()=>{filterBy=null;offset=0;Render();},"Primary","Inverse");
        core.Width=176;core.Height=66;
        core.Content=Stack(Text(title,14,"Inverse",true),Gap(0,3),Text($"{rows.Count:N0} {(rows.Count==1?"connection":"connections")}",12,"Inverse"));
        Position(core,230,84);
        var upper=Stack(Split(Text(title,21,"Ink",true),source==null?Gap():Act("Locate original",()=>reveal(source.Full),"Field","BlueInk")),
            Gap(0,5),Text(caption,12,"Secondary"),new Viewbox{Child=map,Height=220,Stretch=Stretch.Uniform},Split(heading,controls),Rule());
        host.Child=Frame(upper,scroller);
        Render();
    }


    void GoalStart()
    {
        var field=Input(goalInput);
        var toggle=new CheckBox {Content=Text("Include old installers and caches",12),IsChecked=includeOld,Margin=new Thickness(0,12,0,5)};
        var hint=Text("",12,"Danger",false,true);
        var presets=Row();
        foreach(var value in new[]{"1","5","10","25"})
            presets.Children.Add(Act(value+" GB",()=>field.Text=value,"Field","BlueInk"));
        var settings=Stack(Text("Storage goal",19,"Ink",true),Gap(0,8),
            Text("How much space do you need in GB?",13,"Secondary"),Gap(0,10),field,Gap(0,8),presets,toggle,
            Text("Optional files may be unique. Only installer candidates in Downloads and recognized cache files at least 180 days old qualify.",12,"Secondary",false,true),
            Gap(0,14),Act("Build plan",async ()=>{
                goalInput=field.Text??"";
                target=SpaceGoal.Target(goalInput);includeOld=toggle.IsChecked==true;
                if(target<=0){hint.Text="Enter a target from 0.001 to 100,000 GB.";return;}
                var ct=Next();
                try
                {
                    if(pool==null)
                    {
                        Processing("Looking for extra copies…",ct);
                        var p=ProgressFor(ct);
                        var result=await Task.Run(()=>SpaceGoal.Scan(ct,p),ct);
                        ct.ThrowIfCancellationRequested();pool=result;
                    }
                    var proposal=SpaceGoal.Propose(pool,target,includeOld);
                    selected.Clear();foreach(var entry in proposal)selected.Add(entry);
                    PlanView(proposal,false);
                }
                catch(OperationCanceledException){}
                catch(Exception ex){if(!ct.IsCancellationRequested)Error(ex.Message);}
            },"Primary","Inverse"),Gap(0,8),hint);
        var guide=Stack(Text("Free up space",25,"Ink",true),Gap(0,14),
            Text("01    Start with exact copies",16,"JadeInk",true),Gap(0,5),
            Text("Branch protects one copy in every group. Possible revisions and similar documents never count as duplicates.",13,"Secondary",false,true),
            Gap(0,20),Text("02    Choose what to include",16,"BlueInk",true),Gap(0,5),
            Text("See the estimated savings and any shortfall. Uncheck anything you need. Scanning leaves every file in place.",13,"Secondary",false,true),
            Gap(0,20),Text("03    Confirm the paths",16,"ClayInk",true),Gap(0,5),
            Text("Review every selected path and kept copy. Branch rechecks the files before sending anything to the bin. Space becomes available after you empty it.",13,"Secondary",false,true));
        var right=Card(Scroll(guide),"Surface",24);right.Margin=new Thickness(16,0,0,0);
        content.Child=Split(Card(Scroll(settings),"Surface",20),right,350);
        status.Text=scope+"   ·   Files of 1 MB or larger   ·   GB = 1 billion bytes";
    }
    void PlanView(List<Suggestion> proposal,bool confirm)
    {
        if(closed)return;
        var rows=confirm?proposal.Where(selected.Contains).ToList():proposal;
        var amount=Text("",22,"Ink",true);
        var detail=Text("",13,"Secondary",false,true);
        var bar=new ProgressBar {Minimum=0,Maximum=1,Height=7,Foreground=C("JadeInk"),Background=C("Field")};
        var list=new StackPanel();
        var pages=Row();
        int pageIndex=0;
        var scroll=Scroll(list);
        string verb=OperatingSystem.IsMacOS()?"Move to Trash":"Send to Recycle Bin";
        var submit=Act(confirm?verb:"Review paths",()=>{
            if(confirm)_=ApplyPlan(rows.ToArray()); else PlanView(proposal,true);
        },confirm?"DangerTint":"Primary",confirm?"Danger":"Inverse");
        void Tally()
        {
            long sum=selected.Sum(f=>f.Bytes);
            amount.Text=$"{SpaceGoal.Size(sum)} selected   /   {SpaceGoal.Size(target)} goal";
            int singles=selected.Count(f=>!f.IsCopy);
            detail.Text=(sum>=target?"Estimated goal met":SpaceGoal.Size(target-sum)+" short")+
                $"   ·   Selected files   {selected.Count:N0}   ·   Protected copies   {selected.Where(f=>f.IsCopy).Select(f=>f.Keep.Full).Distinct().Count():N0}"+
                (singles>0?$"   ·   {singles:N0} without a keeper":"");
            bar.Value=Math.Min(1,(double)sum/target);
            submit.IsEnabled=selected.Count>0;
        }
        void ShowPage()
        {
            pages.Children.Clear();list.Children.Clear();
            if(!confirm)
            {
                pages.Children.Add(Act("Select plan",()=>{foreach(var f in proposal)selected.Add(f);ShowPage();},"Clear","BlueInk"));
                pages.Children.Add(Act("Clear",()=>{selected.Clear();ShowPage();},"Clear","Secondary"));
            }
            if(pageIndex>0)pages.Children.Add(Act("Previous",()=>{pageIndex--;ShowPage();}));
            if((pageIndex+1)*50<rows.Count)pages.Children.Add(Act("Next",()=>{pageIndex++;ShowPage();}));
            if(rows.Count>50)pages.Children.Add(Text($"Page {pageIndex+1} / {(rows.Count+49)/50}",12,"Secondary"));
            if(rows.Count==0)list.Children.Add(Text("No eligible files found. Try a different goal or review other files manually.",14,"Secondary",false,true));
            foreach(var f in rows.Skip(pageIndex*50).Take(50))
            {
                var desc=Stack(Text(f.Reason+"   ·   "+SpaceGoal.Size(f.Bytes),13,f.IsCopy?"BlueInk":"ClayInk",true),
                    Gap(0,4),Text((confirm?"Remove   ":"")+f.File.Full,13,"Ink",false,true));
                desc.Children.Add(Text(f.IsCopy?"Keep   "+f.Keep.Full:"No protected copy   ·   Check carefully before removing.",12,f.IsCopy?"JadeInk":"Danger",false,true));
                var buttons=Row(Act("Locate",()=>reveal(f.File.Full)));
                if(f.IsCopy)buttons.Children.Add(Act("Locate kept",()=>reveal(f.Keep.Full),"JadeTint","JadeInk"));
                Widget item=Split(desc,buttons);
                if(!confirm)
                {
                    var check=new CheckBox{IsChecked=selected.Contains(f),VerticalAlignment=VerticalAlignment.Center};
                    check.Click+=(_,_)=>{if(check.IsChecked==true)selected.Add(f);else selected.Remove(f);Tally();};
                    item=Split(check,item,34);
                }
                list.Children.Add(item);list.Children.Add(Rule());
            }
#if BRANCH_MAC
            scroll.Offset=default;
#else
            scroll.ScrollToTop();
#endif
            Tally();
        }
        var title=Text(confirm?"Confirm all selected paths":"Your cleanup plan",16,confirm?"Danger":"Secondary",true);
        var header=Stack(title,Gap(0,9),amount,Gap(0,9),bar,Gap(0,9),detail,Gap(0,9),
            Text(confirm?"This action applies to every listed page. Check each path. Cancel any permanent deletion prompt.":"Estimated savings apply after the bin is emptied. Uncheck any file you want to leave in place.",12,"Secondary",false,true),Rule());
        var back=Act(confirm?"Edit selection":"Change goal",()=>{if(confirm)PlanView(proposal,false);else GoalStart();});
        content.Child=Card(Frame(header,scroll,Split(pages,Row(back,submit))),"Surface",18);
        ShowPage();
        if(confirm) _=ArmConfirmation();
        async Task ArmConfirmation()
        {
            // Ignore a second click carried over from the review button.
            submit.IsEnabled=false;
            await Task.Delay(650);
            if(!closed && rows.Count>0)submit.IsEnabled=true;
        }
        status.Text=scope+(OperatingSystem.IsMacOS()?"   ·   Logical sizes may overstate savings on APFS":"   ·   Allocated size estimate");
    }

    async Task ApplyPlan(Suggestion[] plan)
    {
        if(mutating || plan.Length==0)return;
        mutating=true;
        var ct=Next();nav.IsEnabled=false;
        bool submitted=false;
        var cancel=Act("Cancel verification",()=>job.Cancel());
        var message=Text("Rechecking file contents…",18,"Ink",true);
        content.Child=Card(Stack(message,Gap(0,18),cancel));
        string result;
        try
        {
            await SpaceGoal.Execute(plan,true,entries=>{
                submitted=true;cancel.IsEnabled=false;message.Text="Waiting for the operating system…";
#if BRANCH_MAC
                var byPath=plan.ToDictionary(p=>p.File.Full,StringComparer.Ordinal);
                foreach(var item in entries)
                {
                    var keep=byPath[item.Full].Keep;
                    if(keep!=null && !keep.Current())throw new IOException("A keeper changed.");
                    MacPlatform.Trash(item);
                }
#else
                Bin.RecycleMany(entries,new WindowInteropHelper(this).Handle);
#endif
            },ct);
            result="Review complete.";
        }
        catch(Exception ex){result=submitted?"The operation stopped. Check the results in your file manager.":ct.IsCancellationRequested?"Canceled before changing any files.":"Nothing moved. "+ex.Message;}
        finally {mutating=false;nav.IsEnabled=true;}
        if(submitted)
        {
            int gone=0;
            foreach(var s in plan)
                if(!File.Exists(s.File.Full)){gone++;changed(s.File.Full);}
            result+=$"   {gone:N0} of {plan.Length:N0} selected paths no longer present.";
        }
        recent=null;reused=false;pool=null;files=null;clusters=null;selected.Clear();
        content.Child=Card(Stack(Text(result,17,"Ink",true,true),Gap(0,18),Act("New plan",()=>Start(Goal))));
        status.Text="No additional changes will be made.";
    }
}
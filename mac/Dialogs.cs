using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace BranchMac;

public partial class Explorer
{
    CancellationToken Present(string title)
    {
        modal.Cancel(); modal=new();
        busy=false; CloseDialog.IsEnabled=true; DialogTitle.Text=title;
        Panel.Children.Clear(); Shade.IsVisible=true; Workspace.IsEnabled=false;
        CloseDialog.Focus();
        return modal.Token;
    }
    void Dismiss()
    {
        if(mutating)return;
        modal.Cancel(); busy=false; Shade.IsVisible=false; Workspace.IsEnabled=true; Panel.Children.Clear();
    }
    TextBlock Say(string value,string color="#BBC5D6")
    {
        var s=new TextBlock{Text=value,Foreground=Brush.Parse(color),TextWrapping=TextWrapping.Wrap,LineHeight=19};
        Panel.Children.Add(s);return s;
    }
    Button ActionRow(string text,Action action,string kind="subtle")
    {
        var b=new Button{Content=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap},
            HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Stretch};
        b.Classes.Add(kind);
        b.Click+=(_,_)=>action();
        Panel.Children.Add(b);return b;
    }
    void ConfirmTrash(Entry file)
    {
        Present("Move to Trash?");
        Say(file.Full,"#FFFFFF");
        Say(file.Folder?$"This folder contains {file.Count:N0} indexed files. The entire folder will move, including any skipped items.":"Finder keeps trashed files until the Trash is emptied. Synced changes may affect other devices.");
        ActionRow("Move to Trash",()=>{
            try { MacPlatform.Trash(file); Dismiss(); _=Load(folder,true); }
            catch(Exception ex) { Say(ex.Message,"#FFBAAD"); }
        },"danger");
    }
    async void ReviewCopies(long min=1_000_000)
    {
        if(current==null)return;
        var scope=current;
        var ct=Present("Duplicate files");
        busy=true;
        Say(scope.Full,"#FFFFFF");
        var state=Say("Checking matching files by content… Close to stop.");
        try
        {
            var results=await Task.Run(()=>Review.Duplicates(scope,ct,min),ct);
            if(ct.IsCancellationRequested)return;
            busy=false;
            state.Text=$"{results.Count:N0} extra copies   ·   {Entry.Format(results.Sum(x=>x.Extra.Bytes))} logical size\nVisible personal files only. Cloud, compressed and linked files can yield less free space.";
            if(min>1)ActionRow("Include files smaller than 1 MB",()=>ReviewCopies(1));
            if(results.Count==0)return;
            var selected=new HashSet<Copy>();
            var boxes=new List<CheckBox>();
            int page=0;
            var host=new StackPanel{Spacing=5};
            var review=ActionRow("Review selection",()=>{ if(selected.Count>0)ConfirmCopies(selected.ToArray()); },"accent");
            review.IsEnabled=false;
            void Label()
            {
                review.IsEnabled=selected.Count>0;
                review.Content=$"Review {selected.Count:N0} selected   ·   {Entry.Format(selected.Sum(c=>c.Extra.Bytes))}";
            }
            void Page()
            {
                boxes.Clear();host.Children.Clear();
                Entry last=null;
                foreach(var c in results.Skip(page*40).Take(40))
                {
                    if(last!=c.Keep)host.Children.Add(new TextBlock{Text="Keep   "+c.Keep.Full,TextWrapping=TextWrapping.Wrap,Foreground=Brush.Parse("#79DBBE"),Margin=new Thickness(0,12,0,2)});
                    last=c.Keep;
                    var check=new CheckBox{Content=new TextBlock{Text=c.Extra.Size+"   "+c.Extra.Full,TextWrapping=TextWrapping.Wrap,MaxWidth=390},IsChecked=selected.Contains(c)};
                    check.IsCheckedChanged+=(_,_)=>{ if(check.IsChecked==true)selected.Add(c);else selected.Remove(c);Label(); };
                    boxes.Add(check); host.Children.Add(check);
                }
            }
            ActionRow("Select all on this page",()=>boxes.ForEach(b=>b.IsChecked=true));
            if(results.Count>40)ActionRow("Next 40 copies  →  (wraps to first)",()=>{ page=(page+1)%((results.Count+39)/40);Page(); });
            Panel.Children.Add(host); Page();
        }
        catch(OperationCanceledException){}
        catch { if(!ct.IsCancellationRequested) {busy=false;state.Text="Unable to compare files. Check folder permissions and try again.";} }
    }
    void ConfirmCopies(Copy[] plan)
    {
        var ct=Present("Review before moving");
        foreach(var group in plan.GroupBy(x=>x.Keep))
        {
            Say("Keep   "+group.Key.Full,"#79DBBE");
            foreach(var c in group) Say("Trash   "+c.Extra.Full,"#FFB8A2");
        }
        var status=Say("Only the listed extra copies will move. Branch rechecks every file first.");
        var confirm=ActionRow($"Move {plan.Length:N0} copies to Trash",()=>{},"danger");
        confirm.Click+=async (_,_)=>{
            confirm.IsEnabled=false;status.Text="Rechecking every file…";
            int moved=0;
            try
            {
                await Task.Run(()=>Review.Validate(plan,ct),ct);
                ct.ThrowIfCancellationRequested();
                mutating=true; CloseDialog.IsEnabled=false;
                foreach(var c in plan)
                {
                    if(!Review.Allowed(c.Keep))throw new IOException();
                    MacPlatform.Trash(c.Extra); moved++;
                }
                status.Text=$"Moved {moved} items to Trash.";
            }
            catch { status.Text=$"Stopped after {moved} items. Check Finder and refresh before retrying."; }
            finally
            {
                mutating=false;
                if(!ct.IsCancellationRequested) {CloseDialog.IsEnabled=true; if(moved>0)_=Load(folder,true);}
            }
        };
    }
    void ChatFiles()
    {
        Present("Chatbot files");
        Say("Explore local agent folders. These may contain private project data.");
        foreach(var item in new[]{("Codex",".codex"),("Claude Code",".claude"),("Antigravity",".gemini/antigravity"),("Claude Desktop","Library/Application Support/Claude")})
        {
            var path=Path.Combine(MacPlatform.Home,item.Item2);
            var found=Directory.Exists(path);
            ActionRow(item.Item1+(found?"":"   ·   Not found"),()=>{Dismiss();_=Load(path);}).IsEnabled=found;
        }
        ActionRow("Choose another output folder…",()=>{Dismiss();Browse.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));});
    }
    void SetupAgent()
    {
        var ct=Present("Choose an agent");
        Agents.DismissSetup();
        Say("Search and duplicate checks stay on your Mac. Cloud explanations use your own account. Switching accounts can also change the CLI sign-in outside Branch.");
        void Select(string agent)
        {
            if(!Agents.Save(agent)) {Say("Unable to save this setting.");return;}
            Dismiss();if(current!=null) Chat();else Status.Text="Agent saved. Open Ask Branch after the first scan.";
        }
        var providers=new StackPanel{Spacing=8};
        Panel.Children.Add(providers);
        foreach(var name in new[]{Agents.Codex,Agents.Claude})
        {
            var row=new StackPanel {Spacing=6};
            providers.Children.Add(row);
            var label=new TextBlock {Text=name+"   ·   Checking…",FontWeight=FontWeight.SemiBold};
            row.Children.Add(label);
            void ButtonFor(string title,Action act)
            {
                var btn=new Button{Content=title};btn.Click+=(_,_)=>act();row.Children.Add(btn);
            }
            async void Check()
            {
                try { AgentLogin.Executable(name); }
                catch
                {
                    label.Text=name+"   ·   CLI not found";
                    ButtonFor("Get CLI",()=>TryOpen(name==Agents.Codex?"https://developers.openai.com/codex/cli/":"https://code.claude.com/docs/en/setup"));return;
                }
                bool connected=false;
                try {connected=await Task.Run(()=>AgentLogin.Run(name,false,ct),ct);}catch{}
                if(ct.IsCancellationRequested)return;
                label.Text=name+(connected?"   ·   Signed in":"");
                if(connected)ButtonFor("Use "+name,()=>Select(name));
                ButtonFor(connected?"Switch account":"Sign in with browser",async ()=>{
                    providers.IsEnabled=false;label.Text="Finish signing in through your browser…";
                    try
                    {
                        if (await Task.Run(()=>AgentLogin.Run(name,true,ct),ct) && !ct.IsCancellationRequested) {Select(name);return;}
                    }
                    catch{}
                    if (!ct.IsCancellationRequested) {label.Text="Sign-in unconfirmed. Retry or refresh.";providers.IsEnabled=true;}
                });
            }
            Check();
        }
        ActionRow("Choose an Ollama model",async ()=>{
            try
            {
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(4));
                var models=await Agents.Models(timeout.Token);
                if(ct.IsCancellationRequested)return;
                if(models.Length==0)throw new IOException();
                foreach(var model in models) ActionRow(model,()=>Select("Ollama · "+model));
            }
            catch { if(!ct.IsCancellationRequested)Say("Start Ollama with a local model and try again."); }
        });
        ActionRow("Search only",()=>Select(Agents.Search));
        ActionRow("Refresh agents",SetupAgent);
    }
    void Chat()
    {
        var item=Selected??current;
        if(item==null){SetupAgent();return;}
        var ct=Present("Ask Branch");
        var agent=Agents.Load();
        var pick=ActionRow("Agent    ·    "+agent+"    ›",SetupAgent);
        string details=$"{(item.Folder?"Folder":"File")}   ·   {item.Name}   ·   {item.Size}   ·   {item.Count:N0} files";
        Say(details,"#FFFFFF");
        var q=new TextBox{Watermark="Find duplicates or ask about this item…",MaxLength=2000,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,Height=76};
        Panel.Children.Add(q);
        var notice=Say("");
        var reply=Say("","White");
        var turns=new Queue<string>();
        void Describe()=>notice.Text=LocalQuery.Parse(q.Text)!=null || agent==Agents.Search?"Local search only. Nothing is sent.":"Sends the details above, your question and up to three prior exchanges to "+Agents.Destination(agent)+".";
        q.TextChanged+=(_,_)=>Describe();Describe();
        var submit=ActionRow("Send",()=>{},"accent");
        submit.Click+=async (_,_)=>{
            string text=q.Text?.Trim(); if(string.IsNullOrEmpty(text))return;
            if(LocalQuery.Parse(text) is LocalQuery local)
            {
                Dismiss();
                if (local.Tab>=Shelf.Projects){OpenInsights((int)local.Tab-(int)Shelf.Projects,local.Text==""?null:local.Text);return;}
                if (item.Folder) Go(item);
                if(local.Tab==Shelf.Find){ShowMode(local.Text==""?1:0);Search.Text=local.Text;}
                else if(local.Tab==Shelf.Copies)ReviewCopies();else ShowMode(2,local.Days);
                return;
            }
            if(agent==Agents.Search){reply.Text="Choose an agent for explanations, or try “Show my largest files”.";return;}
            submit.IsEnabled=pick.IsEnabled=q.IsEnabled=false;reply.Text="Asking "+agent+"…";
            try
            {
                string answer=await Task.Run(()=>Assistant.Answer(agent,text,details,string.Join("\n",turns),ct),ct);
                if(ct.IsCancellationRequested)return;
                turns.Enqueue("Question: "+text+"\nAnswer: "+answer); if(turns.Count>3)turns.Dequeue();
                reply.Text=answer;q.Text="";
            }
            catch(Exception ex){reply.Text=ex is IOException?ex.Message:"No answer received. Check the selected agent and retry.";}
            finally{submit.IsEnabled=pick.IsEnabled=q.IsEnabled=true;}
        };
        q.Focus();
    }
}

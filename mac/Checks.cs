using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Controls;

namespace BranchMac;

static class Checks
{
    // Synthetic fixtures only. No file operations are sent to Finder or to an agent.
    public static int Run()
    {
        var fixture=Directory.CreateTempSubdirectory("BranchCheck-");
        try
        {
            MacPlatform.Home=fixture.FullName;
            var a=fixture.CreateSubdirectory("Documents");
            var b=fixture.CreateSubdirectory("Downloads");
            var data=new byte[1_200_000];new Random(1).NextBytes(data);
            var original=Path.Combine(a.FullName,"report.dat");
            var copy=Path.Combine(b.FullName,"report-copy.dat");
            File.WriteAllBytes(original,data); File.WriteAllBytes(copy,data);
            data[223] ^= 1; File.WriteAllBytes(Path.Combine(a.FullName,"other.dat"),data);
            if(OperatingSystem.IsMacOS())File.CreateSymbolicLink(Path.Combine(b.FullName,"linked.dat"),original);
            var tree=FastScan.Read(fixture,default,null);
            if(tree.Count!=3 || tree.Bytes!=3600000 || tree.Dirs[0].Name!="Documents") throw new Exception("Wrong tree");
            var plan=Review.Duplicates(tree,default).ToArray();
            if(plan.Length!=1 || plan[0].Keep.Full!=original || plan[0].Extra.Full!=copy)throw new Exception("Incorrect copies");
            Review.Validate(plan,default);
            var originalAsset=new Asset(original,plan[0].Keep.Bytes,plan[0].Keep.Stamp);
            var extra=new Asset(copy,plan[0].Extra.Bytes,plan[0].Extra.Stamp);
            var links=Connections.Family(originalAsset,new[]{originalAsset,extra},default,_=>{});
            if(links.Count!=1 || links[0].Type!="Identical")throw new Exception("File DNA");
            var goal=SpaceGoal.Propose(SpaceGoal.Scan(default,_=>{}),1_000_000,false);
            bool simulated=false;
            SpaceGoal.Execute(goal.ToArray(),true,items=>simulated=items.Length==1 && items[0].Full==copy,default).GetAwaiter().GetResult();
            if(!simulated || !File.Exists(copy))throw new Exception("Simulated trash callback");
            if(goal.Count!=1 || LocalQuery.Parse("Free up 10 GB")?.Tab!=Shelf.Goal)throw new Exception("Goal planning");
            File.WriteAllBytes(copy,data);
            try {Review.Validate(plan,default);throw new Exception("Stale plan accepted");}catch(IOException){}
            if(LocalQuery.Parse("Find duplicate files")?.Tab!=Shelf.Copies || LocalQuery.Parse("Show my largest files")?.Tab!=Shelf.Find)throw new Exception("Local search");
            Console.WriteLine("PASS folder sizes, duplicate selection, File DNA, cleanup simulation, changed copy rejection and local commands");
            return 0;
        }
        finally {fixture.Delete(true);}
    }
}

public partial class Explorer
{
    async Task Smoke()
    {
        try
        {
            Entry.Seen=0;
            var root=new Entry{Label="Home",Full="/Users/example",Dirs=new(),Files=new()};
            var names=new[]{"Projects","Movies","Documents","Downloads","Pictures","Music"};
            int i=0;
            foreach(var name in names)
            {
                var d=new Entry{Parent=root,Full=root.Full+"/"+name,Count=12500/(i+1),Bytes=(long)(35e9*Math.Pow(.59,i)),Dirs=new(),Files=new()};
                root.Dirs.Add(d); root.Count+=d.Count; root.Bytes+=d.Bytes; i++;
            }
            tree=root;Go(root);
            await Task.Delay(550);
            if(Map.Children.Count==0 || Items.ItemCount!=6)throw new Exception("Incomplete storage view");
            var size=new PixelSize((int)Bounds.Width,(int)Bounds.Height);
            using var image=new RenderTargetBitmap(size);
            image.Render(this);
            using var target=File.Open(App.Smoke,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            image.Save(target);
        }
        catch(Exception ex){Console.Error.WriteLine(ex);Environment.ExitCode=1;}
        finally {Close();}
    }
}

using Avalonia.Threading;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace BranchMac
{
    public partial class Explorer
    {
        readonly DispatcherTimer updateTimer = new() { Interval=TimeSpan.FromHours(24) };
        Version available;
        bool checking;
        void WatchUpdates()
        {
            updateTimer.Tick+=(_,_)=>{if(UpdateEngine.Automatic)_=BackgroundCheck();};
            updateTimer.Start();
            if(UpdateEngine.Automatic)_=BackgroundCheck();
        }
        async Task BackgroundCheck() { try { await Check(); } catch { /* Offline use is supported. */ } }
        async Task Check()
        {
            if(checking)return;
            checking=true;
            try
            {
                available=await UpdateEngine.Check();
                Updates.Content=available==null?"Updates":"Update available";
                if(available!=null)Status.Text=$"Branch {available} is available. Choose Updates to download.";
            }
            finally { checking=false; }
        }
        void UpdatePanel()
        {
            var ct=Present("Branch "+UpdateEngine.Current);
            Say("Branch checks GitHub for releases on startup and every 24 hours while open. To update, download the Mac archive, quit Branch and replace your copy in Applications.");
            var state=Say(available!=null?$"Branch {available} is available.":"");
            ActionRow("Check now",async ()=>{
                if(checking)return;
                state.Text="Checking…";
                try {await Check();if(!ct.IsCancellationRequested)state.Text=available==null?"You have the latest version.":$"Branch {available} is available.";}
                catch{state.Text="Could not check GitHub. Please try again.";}
            });
            ActionRow("Automatic checks   ·   "+(UpdateEngine.Automatic?"On":"Off"),()=>{
                try {UpdateEngine.Automatic=!UpdateEngine.Automatic;UpdatePanel();}catch{state.Text="Could not save update preference.";}
            });
            Say("Choose "+(RuntimeInformation.ProcessArchitecture==Architecture.Arm64?"Branch-macOS-Apple-Silicon.zip":"Branch-macOS-Intel.zip")+".");
            ActionRow("Open GitHub releases",()=>TryOpen("https://github.com/kim-gihyun/Branch/releases/latest"),"accent");
        }
    }
}

internal static class UpdateEngine
{
    public static readonly Version Current=Version.Parse(typeof(UpdateEngine).Assembly.GetName().Version.ToString(3));
    static string Preference=>Path.Combine(MacPlatform.State,"automatic.txt");
    public static bool Automatic
    {
        get
        {
            try{return File.ReadAllText(Preference).Trim()=="on";}
            catch(FileNotFoundException){return true;}
            catch(DirectoryNotFoundException){return true;}
            catch{return false;}
        }
        set{Directory.CreateDirectory(MacPlatform.State);File.WriteAllText(Preference,value?"on":"off");}
    }
    public static async Task<Version> Check()
    {
        using var client=new HttpClient {Timeout=TimeSpan.FromSeconds(12),MaxResponseContentBufferSize=1_048_576};
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Branch/"+Current);
        using var doc=JsonDocument.Parse(await client.GetByteArrayAsync("https://api.github.com/repos/kim-gihyun/Branch/releases/latest"));
        var data=doc.RootElement;
        var tag=data.GetProperty("tag_name").GetString();
        if(!Version.TryParse(tag?.TrimStart('v'),out var v) || tag!="v"+v || v<=Current || v.Revision>=0 || v.Build<0)return null;
        var asset=RuntimeInformation.ProcessArchitecture==Architecture.Arm64?"Branch-macOS-Apple-Silicon.zip":"Branch-macOS-Intel.zip";
        return data.GetProperty("assets").EnumerateArray().Any(a=>a.GetProperty("name").GetString()==asset)?v:null;
    }
}

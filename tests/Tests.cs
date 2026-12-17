using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Web.Script.Serialization;

namespace Peek {
    static class Tests {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int id,IntPtr wp,IntPtr lp);
        static int count;
        static void Check(bool ok,string name) {
            if (!ok) throw new Exception(name);
            ++count;
        }
        static readonly long Now = Read.Now;
        static Signal Hook(string tool,string json) {
            return Providers.Hooks[tool].Convert(Read.Parse(json));
        }
        static void Data(Store store) {
            Check(store.Services.All(u=>u.Fallback=="Niepołączone" && u.Limits.Length==0),"offline");
            var limits = Codex.Windows(Read.Parse(@"{""rateLimitsByLimitId"":{""codex"":{
                ""primary"":{""usedPercent"":32,""windowDurationMins"":300},
                ""secondary"":{""usedPercent"":74,""windowDurationMins"":10080}}}}"));
            Check(limits[0].Label=="5 hour" && limits[1].Label=="Weekly" && limits[1].Used==74,"windows");
            Check(Codex.Windows(Read.Parse(@"{""rateLimits"":{""primary"":{""windowDurationMins"":60,""usedPercent"":123}}}"))[0].Label=="60 min","actual duration");
            limits[0].Reset=Now+6300; limits[1].Reset=Now+173000;
            store.SetUsage("codex",true,limits,Now);
            Check(limits[0].Remaining(Now)=="1 h 45 min","reset");
            var start=Hook("codex",@"{""session_id"":""abc123"",""hook_event_name"":""UserPromptSubmit"",""model"":""m1"",""cwd"":""C:\\Apps\\Orchid"",""prompt"":""secret""}");
            Check(!new JavaScriptSerializer().Serialize(start).Contains("secret"),"privacy");
            store.Accept(start,Now);
            store.Accept(Hook("codex",@"{""session_id"":""abc123"",""hook_event_name"":""Stop"",""model"":""m2""}"),Now);
            Check(store.Jobs.Count==1 && store.Jobs[0].Project=="Orchid" && store.Jobs[0].Model=="m2" && store.Jobs[0].State=="Idle" && store.Jobs[0].Detail.Contains("Brak danych"),"change");
            var claude=Hook("claude",@"{""session_id"":""c"",""model"":{""id"":""model-1""},""cost"":{""total_cost_usd"":30},""context_window"":{""used_percentage"":80}}");
            Check(claude.NoEffort && claude.Limits.Length==0,"unsupported effort and API cost");
            store.Accept(claude,Now);
            Check(store.Services[1].Fallback=="Brak danych","connected");
            store.Accept(Hook("claude",@"{""hook_event_name"":""UserPromptSubmit"",""session_id"":""c""}"),Now);
            store.Accept(Hook("claude",@"{""session_id"":""c"",""workspace"":{""current_dir"":""C:\\Projects\\Studio""},""model"":{""id"":""model-2""},""effort"":{""level"":""high""},
                ""rate_limits"":{""five_hour"":{""used_percentage"":42.5},""seven_day"":{""used_percentage"":0}}}"),Now);
            Check(store.Jobs[0].Effort=="high" && store.Jobs[0].Model=="model-2" && store.Jobs[0].State=="Pracuje","claude merge");
            store.Services[1].Limits[0].Reset=Now+11400;
            store.Services[1].Limits[1].Reset=Now+204000;
            store.Accept(Hook("gemini",@"{""hook_event_name"":""BeforeModel"",""session_id"":""g"",""llm_request"":{""model"":""gem-example"",""config"":{""thinkingConfig"":{""thinkingLevel"":""LOW""}}}}"),Now);
            Check(store.Jobs[0].Model=="gem-example" && store.Jobs[0].Effort=="LOW","gemini");
            store.Accept(Hook("opencode",@"{""sessionID"":""a"",""modelID"":""m"",""providerID"":""local"",""state"":""Idle""}"),Now);
            Check(store.Jobs[0].Provider=="local" && store.Services[3].Limits.Length==0,"opencode");
            Check(!Providers.Hooks.ContainsKey("fable"),"Fable grouped with Claude");
            store.Accept(new Signal { Tool="powershell",Id="build",Title="Build",Project="Studio",State="Błąd" },Now);
            Check(store.Jobs[0].Detail==null,"terminal");
        }
        static void View() {
            var motion = new Motion();
            motion.Tick(0,true); motion.Tick(60,true);
            Check(motion.Progress==0,"hover delay");
            for (int i=1;i<=30;i++) motion.Tick(60+16*i,true);
            Check(motion.Progress==1,"expand");
            motion.Tick(560,false); motion.Tick(790,false);
            Check(motion.Progress==1,"leave grace");
            for (int i=0;i<30;i++) motion.Tick(820+i*16,false);
            Check(motion.Progress==0,"close");
            motion.Grab(); motion.Tick(1500,true); motion.Release(); motion.Tick(1800,true); motion.Tick(2400,true);
            Check(motion.Progress==0,"drag suppress");
            var dock = new Dock();
            foreach(bool left in new[]{true,false})
            foreach(float scale in new[]{1f,1.25f,1.5f,1.75f,2f,2.25f})
            foreach(double y in new[]{0,.5,1}) {
                dock.Left=left; dock.Fraction=y;
                var area=new Rectangle(-1920,-150,1920,970);
                var l=dock.Fit(area,scale,440);
                Check(area.Contains(new Rectangle(l.X,l.Y,l.Size.Width,l.Size.Height)),"fit");
                using(var p=Renderer.Outline(l,0)) Check(p.IsVisible(left?9:343,l.Anchor),"anchor");
            }
            var saved = new JavaScriptSerializer().Serialize(dock);
            var restored = new JavaScriptSerializer().Deserialize<Dock>(saved);
            Check(restored.Fraction==dock.Fraction && restored.Left==dock.Left,"dock round trip");
            var st=new Store();
            using (var view=new Renderer(st)) {
                foreach(var u in st.Services) view.Prefs.Toggle(u.Tool);
                dock.Fraction=.5;
                var l=dock.Fit(new Rectangle(0,0,1200,900),1,view.Preferred);
                using(var b=view.Draw(l,1)) b.Save("build/offline.png");
                Data(st);
                l=dock.Fit(new Rectangle(0,0,1200,900),1.5f,view.Preferred);
                foreach(var t in new[]{0f,.3f,.6f,1f}) using(var b=view.Draw(l,t)) {
                    b.Save("build/usage-"+(int)(100*t)+".png");
                    Check(b.GetPixel(0,0).A==0,"transparent corners");
                    if (t==0) Check(b.GetPixel(b.Width-16,b.Height/2).R==255,"white dot");
                }
                Check(view.Tab(105,20)&&view.Tasks,"tasks tab");
                using(var b=view.Draw(l,1)) b.Save("build/jobs.png");
                for(int i=0;i<20;i++) st.Accept(new Signal { Tool="cmd",Id=i.ToString(),State="Pracuje" },Now);
                view.Scroll=10000;
                using(var b=view.Draw(l,1)) Check(view.Scroll>0 && view.Scroll<10000,"scroll");
                Check(view.Tab(31,20)&&!view.Tasks&&view.Scroll==0,"usage tab");
                st.Expire(Now+604800);
                Check(st.Jobs.Count==0 && st.Services.All(u=>u.Limits.Length==0),"stale data");
            }
        }
        [DllImport("user32.dll")] static extern uint MsgWaitForMultipleObjectsEx(
            uint count, IntPtr handles, uint timeout, uint wakeMask, uint flags);
        static void Pump(int ms) {
            var timer=Stopwatch.StartNew();
            while(timer.ElapsedMilliseconds<ms) {
                Application.DoEvents();
                // Wake immediately on posted frames just as Application.Run does in the app.
                MsgWaitForMultipleObjectsEx(0,IntPtr.Zero,10,0x04FF,4);
            }
        }
        static void Mouse(PanelWindow w,int msg,int x,int y) {
            w.SimulatedPointer = new Point(w.Current.X+x,w.Current.Y+y);
            SendMessage(w.Handle,msg,IntPtr.Zero,new IntPtr((y<<16)|(x&65535)));
        }
        static void Native() {
            // Styles initialized by the test entry point.
            var focus=GetForegroundWindow();
            using(var w=new PanelWindow(true)) {
                w.Show(); Pump(100);
                var l=w.Current;
                int x=l.Size.Width-8,y=(int)(l.Anchor*l.Scale);
                Check(Surface.WindowFromPoint(new Point(l.X+5,l.Y+5))!=w.Handle,"click-through");
                Check(Surface.WindowFromPoint(new Point(l.X+x,l.Y+y))==w.Handle,"native dot hit");
                Mouse(w,0x200,x,y); Pump(620);
                Check(w.Progress==1,"native hover");
                Console.WriteLine("Animation: {0} frames, {1:F1} fps submitted; intervals: {2}",w.Times.Count,
                    1000*(w.Times.Count-1)/(w.Times.Last()-w.Times.First()),string.Join(",",w.Times.Skip(1).Select((v,i)=>Math.Round(v-w.Times[i]))));
                Check(Surface.WindowFromPoint(new Point(l.X+1,l.Y+1))!=w.Handle,"open corner click-through");
                Check(Surface.WindowFromPoint(new Point(l.X+l.Size.Width/2,l.Y+y))==w.Handle,"open center hit");
                Check(GetForegroundWindow()==focus,"no activation");
                Mouse(w,0x201,(int)(105*l.Scale),(int)(22*l.Scale));
                Check(w.IsTasks,"native tasks tab");
                Mouse(w,0x202,100,20);
                Mouse(w,0x201,(int)(30*l.Scale),(int)(22*l.Scale));
                Check(!w.IsTasks,"native usage tab");
                Mouse(w,0x202,30,20);
                w.SimulatedPointer=new Point(l.X-30,l.Y); Pump(160);
                Check(w.Progress==1,"native delay");
                Pump(600); Check(w.Progress==0,"native collapse");
                Mouse(w,0x201,x,y); Mouse(w,0x200,x,y+54); Mouse(w,0x202,x,y);
                Pump(400);
                Check(w.Current.Y>l.Y && w.Progress==0,"native drag");
                w.SimulatedPointer=new Point(l.X-30,l.Y); Pump(130);
                l=w.Current;
                Mouse(w,0x200,l.Size.Width-8,(int)(l.Anchor*l.Scale)); Pump(580);
                Check(w.Progress==1,"reopen after drag");
                Action<int,int> click=(cx,cy)=>{
                    Mouse(w,0x201,(int)(cx*l.Scale),(int)(cy*l.Scale));
                    Mouse(w,0x202,(int)(cx*l.Scale),(int)(cy*l.Scale));
                };
                click(324,24);
                Check(w.Panel.Settings,"native gear");
                click(314,71); click(314,153); click(314,236);
                click(214,105); click(310,327);
                Check(!w.Panel.Prefs.ShowTasks && w.Panel.Prefs.Mode("codex")=="Weekly","native preferences");
                click(324,24);
                Check(!w.Panel.Settings && w.Panel.Rows.Length==3,"native close settings");
                Mouse(w,0x201,(int)(64*l.Scale),(int)(125*l.Scale));
                Mouse(w,0x200,(int)(64*l.Scale),(int)(203*l.Scale));
                Mouse(w,0x202,(int)(64*l.Scale),(int)(203*l.Scale));
                Check(w.Panel.Rows.Last().Tool=="claude","native reorder");
                w.Close();
            }
        }
        static void Options() {
            var st=new Store();
            Data(st);
            using (var view=new Renderer(st)) {
                Check(view.Rows.Length==0,"opt-in providers");
                Check(view.Tab(322,24) && view.Settings,"settings");
                Action noop=delegate {};
                foreach(int y in new[]{71,153,236,278}) view.Option(302,y,noop);
                Check(view.Rows.Length==4,"add tools");
                view.Option(190,105,noop);
                Check(view.Prefs.Visible(st.Services[0]).Single().Label=="Weekly","weekly only");
                Check(view.Prefs.Visible(st.Services[1]).Length==2,"per provider");
                view.Option(78,105,noop);
                Check(view.Prefs.Visible(st.Services[0]).Single().Label=="5 hour","5 hour only");
                view.Option(290,105,noop);
                Check(view.Prefs.Visible(st.Services[0]).Length==2,"both");
                var d=new Dock();
                var area=new Rectangle(0,0,1440,900);
                using (var b=view.Draw(d.Fit(area,1,view.Preferred),1)) b.Save("build/settings.png");
                view.Option(320,327,noop);
                Check(!view.Prefs.ShowTasks && !view.Tasks,"hide tasks");
                view.Tab(322,24);
                Check(!view.Tab(109,22),"hidden tab disabled");
                view.Held="claude";
                view.Prefs.Move("claude",view.Destination(350));
                view.Held=null;
                Check(view.Rows[2].Tool=="claude","move below gemini");
                view.Prefs.Move("claude",0);
                Check(view.Rows.First().Tool=="claude","move to top");
                view.Prefs.Toggle("gemini");
                view.Prefs.Windows["codex"]="Weekly";
                string settings=Path.GetFullPath("build/preferences.json");
                view.Prefs.Save(settings);
                view.Prefs=Preferences.Load(settings);
                Check(!view.Prefs.ShowTasks && view.Prefs.Mode("codex")=="Weekly" && !view.Prefs.Order.Contains("gemini") && view.Rows[0].Tool=="claude","persistent choices");
                st.ClaudeMax=true;
                using(var b=view.Draw(d.Fit(area,1,view.Preferred),1)) b.Save("build/max.png");
                Check(ClaudePlan.HasFable(Read.Parse(@"{""loggedIn"":true,""subscriptionType"":""max""}")),"max");
                Check(!ClaudePlan.HasFable(Read.Parse(@"{""loggedIn"":true,""subscriptionType"":""team""}")),"no guessed plan");
            }
            var thread=Read.Parse(@"{""id"":""cli-session"",""status"":{""type"":""notLoaded""}}");
            thread["updatedAt"]=Now;
            Check(Codex.FromThread(thread,null,Now)==null,"no phantom status");
            var turn=Read.Parse(@"{""status"":""inProgress""}");
            var found=Codex.FromThread(thread,turn,Now);
            Check(found!=null && found.State=="Pracuje" && found.Model==null,"ongoing CLI");
            Check(Codex.FromThread(thread,turn,Now+301)==null,"stale CLI");
            st.SyncCodex(new System.Collections.Generic.List<Signal>{found},Now);
            st.Accept(new Signal{Id=found.Id,Tool="codex",State="Idle"},Now);
            st.SyncCodex(new System.Collections.Generic.List<Signal>{found},Now);
            Check(st.Jobs.Single(j=>j.Id==found.Id).State=="Idle","hook dominates");
            string folder=Path.GetFullPath("build/test-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string file=Path.Combine(folder,"hooks.json"),exe=Path.GetFullPath(@"dist\peek.exe");
            string original=@"{""hooks"":{""SessionStart"":[{""hooks"":[{""type"":""command"",""command"":""existing""}]}]}}";
            File.WriteAllText(file,original);
            Check(Setup.Connect(file,exe,true) && Setup.Installed(file,exe),"connect");
            Check(File.ReadAllText(Directory.GetFiles(folder,"*.bak").Single())==original,"backup");
            Check(!Setup.Connect(file,exe,true),"idempotent");
            Check(Setup.Connect(file,exe,false) && !Setup.Installed(file,exe) && File.ReadAllText(file).Contains("existing"),"disconnect safely");
            File.WriteAllText(file,"{bad json");
            try { Setup.Connect(file,exe,true); } catch (Exception) {}
            Check(File.ReadAllText(file)=="{bad json","preserve broken config");
        }
        static void Desktop() {
            string folder=Path.GetFullPath("build/desktop-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string helper=Path.GetFullPath(@"dist\peek.exe");
            string settings=Path.Combine(folder,"settings.json");
            File.WriteAllText(settings,@"{""hooks"":{""SessionStart"":[{""hooks"":[{""type"":""command"",""command"":""existing""}]}]}}");
            Check(Setup.Connect(settings,helper,true,"claude") && Setup.Installed(settings,helper,"claude"),"Claude hooks");
            Check(Setup.StatusLineOwned(settings) && File.ReadAllText(settings).Contains("existing"),"Claude status line");
            Check(!Setup.Connect(settings,helper,true,"claude"),"idempotent Claude");
            Check(Setup.Connect(settings,helper,false,"claude") && !Setup.StatusLineOwned(settings),"remove Claude");
            File.WriteAllText(settings,@"{""statusLine"":{""type"":""command"",""command"":""my-script""}}");
            Setup.Connect(settings,helper,true,"claude");
            Check(Read.Parse(File.ReadAllText(settings)).Str("statusLine","command")=="my-script","respect custom status");
            string gemini=Path.Combine(folder,"gemini.json");
            Setup.Connect(gemini,helper,true,"gemini");
            Check(Setup.Installed(gemini,helper,"gemini") && File.ReadAllText(gemini).Contains("BeforeModel"),"Gemini wiring");
            string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                @"WindowsApps\OpenAI.Codex_26.1.0.0_x64__2p2nqsd0c76g0\app\resources\codex.exe");
            Check(Codex.IsDesktopPath(path) && !Codex.IsDesktopPath(path.Replace("2p2nqsd0c76g0","unknown"))
                && !Codex.IsDesktopPath(Path.Combine(folder,"codex.exe")),"desktop executable allowlist");
            var user=new Preferences();
            var st=new Store();
            long now=Read.Now;
            var manual=new Entry { Tool="claude",Label="Fable",Recorded=now,Reset=now+7200,Used=22.5 };
            Check(!manual.Valid(now+7200),"expire manual Fable");
            user.AddEntry(manual);
            Check(user.ShowFable==true && user.Order.Single()=="claude","Fable opt-in");
            user.AddEntry(new Entry {Tool="codex",Label="Weekly",Recorded=now,Reset=now+6000,Used=41});
            Check(user.Visible(st.Services[0]).Single().Manual,"manual fallback");
            st.SetUsage("codex",true,new[]{new Meter {Label="Weekly",Used=0}},now);
            Check(user.Visible(st.Services[0]).Single().Used==0 && !user.Visible(st.Services[0]).Single().Manual,"live data wins");
            user.Save(Path.Combine(folder,"prefs.json"));
            user=Preferences.Load(Path.Combine(folder,"prefs.json"));
            Check(user.Entries.Count==2,"persist manual");
            using(var view=new Renderer(st,user)) {
                var dock=new Dock(); var area=new Rectangle(0,0,1440,900);
                using(var b=view.Draw(dock.Fit(area,1,view.Preferred),1)) b.Save("build/manual.png");
                view.Tab(322,24);
                string choice=null;
                Action click=()=>choice=view.Choice;
                view.Option(302,375,click);
                Check(choice=="startup","startup toggle");
                view.Option(230,423,click);
                Check(view.Connections,"link models");
                using(var b=view.Draw(dock.Fit(area,1,view.Preferred),1)) b.Save("build/connections.png");
                view.Option(302,145,click);
                Check(choice=="claude","claude choice");
                view.Option(302,329,click);
                Check(choice=="manual","manual choice");
                view.Option(302,263,click);
                Check(user.ShowFable==false,"hide Fable");
                view.Tab(322,24);
                Check(view.Settings && !view.Connections,"settings back");
            }
            using(var form=new Manual(user)) {
                form.Show();
                Pump(60);
                using(var b=new Bitmap(form.Width,form.Height)) {
                    form.DrawToBitmap(b,new Rectangle(Point.Empty,form.Size));
                    b.Save("build/dialog.png");
                }
                var units=form.Controls.OfType<ComboBox>().Last();
                units.SelectedIndex=1;
                form.Controls.OfType<TextBox>().Single().Text="37,5";
                var reset=form.Controls.OfType<DateTimePicker>().Single();
                reset.Value=DateTime.Now.AddHours(2);
                reset.Checked=true;
                form.Controls.OfType<Button>().Single(b=>b.Text=="Zapisz").PerformClick();
                Check(user.Entries.Single(e=>e.Label=="Fable").Used==62.5,"explicit remaining to used");
                form.Close();
            }
            string link=Path.Combine(folder,"UasgePeek.lnk"),exe=Path.GetFullPath(@"dist\UasgePeek.exe");
            Check(Startup.Configure(link,exe,true) && File.Exists(link),"create startup shortcut in test directory");
            Check(!Startup.Configure(link,exe,false) && !File.Exists(link),"remove test shortcut");
        }
        static void Localization() {
            string path=Path.GetFullPath("build/locale.json");
            File.WriteAllText(path,@"{""Order"":[""claude"",""codex""],""Windows"":{""claude"":""Oba""},""ShowTasks"":true}");
            var prefs=Preferences.Load(path);
            Check(prefs.Language=="pl" && !prefs.Left("codex"),"old preferences");
            var st=new Store();
            Data(st);
            using (var view=new Renderer(st,prefs)) {
                var dock=new Dock();
                var area=new Rectangle(0,0,1440,900);
                Action noop=delegate {};
                prefs.ShowFable=true;
                st.ClaudeMax=false;
                Check(view.ShowFable,"explicit Fable choice wins over CLI");
                prefs.AddEntry(new Entry {Tool="claude", Label="Fable", Used=12.5,Recorded=Read.Now,Reset=Read.Now+3600});
                view.Tab(322,24);
                Check(view.Tab(272,24) && prefs.Language=="en","English control");
                using(var b=view.Draw(dock.Fit(area,1,view.Preferred),1)) b.Save("build/settings-en.png");
                Check(view.Option(150,470,noop) && view.Display,"display page");
                view.Option(257,99,noop);
                view.Option(257,395,noop);
                Check(prefs.Left("codex") && !prefs.Left("claude") && prefs.Left("fable"),"display choices isolated");
                using(var b=view.Draw(dock.Fit(area,1,view.Preferred),1)) b.Save("build/modes-en.png");
                view.Tab(324,24);
                view.Tab(324,24);
                Check(!view.Settings && !view.Display,"leave options");
                var m=new Meter {Used=12.5};
                Check(prefs.DisplayPercent("claude",m)==12.5 && prefs.DisplayPercent("fable",m)==87.5 && m.Used==12.5,"complement without mutation");
                Check(prefs.PercentText("fable",87.5)=="87.5% left" && prefs.PercentText("claude",12.5)=="12.5% used","English percent");
                Check(prefs.DisplayPercent("codex",new Meter())==null && prefs.PercentText("codex",null)=="No data","missing stays missing");
                Check(prefs.DisplayPercent("codex",new Meter{Used=0})==100 &&
                    prefs.DisplayPercent("codex",new Meter{Used=100})==0,"percent bounds");
                using(var b=view.Draw(dock.Fit(area,1,view.Preferred),1)) b.Save("build/usage-en.png");
                view.Tab(105,23);
                using(var b=view.Draw(dock.Fit(area,1,view.Preferred),1)) b.Save("build/tasks-en.png");
                prefs.Save(path);
                var restored=Preferences.Load(path);
                Check(restored.Language=="en" && restored.Left("codex") && !restored.Left("claude") && restored.Left("fable"),"language and display persist");
                using(var form=new Manual(restored)) {
                    form.Show(); Pump(60);
                    Check(form.Controls.OfType<ComboBox>().Last().SelectedIndex==1 &&
                        form.Controls.OfType<TextBox>().Single().Text=="87.5","manual prefill follows Fable");
                    form.Controls.OfType<Button>().Single(b=>b.Text=="Save").PerformClick();
                    Check(restored.Entries.Single().Used==12.5,"remaining round trip");
                    form.Close();
                }
                view.Tab(324,25); view.Tab(225,25);
                Check(prefs.Language=="pl" && prefs.PercentText("fable",87.5)=="poz. 87,5%","return to Polish");
                view.Option(150,470,noop);
                using(var b=view.Draw(dock.Fit(area,1,view.Preferred),1)) b.Save("build/modes-pl.png");
                view.Option(80,395,noop);
                Check(!prefs.Left("fable") && prefs.Left("codex"),"change just Fable");
            }
        }
        static void Helpers() {
            var queue=new BlockingCollection<Signal>();
            Bridge.Listen(s=>queue.Add(s));
            Thread.Sleep(150);
            var hook = new ProcessStartInfo(@"dist\peek.exe","hook claude") {
                UseShellExecute=false, CreateNoWindow=true, RedirectStandardInput=true, RedirectStandardOutput=true
            };
            using (var child=Process.Start(hook)) {
                child.StandardInput.WriteLine(@"{""session_id"":""test"",""model"":{""id"":""unit-model""},""effort"":{""level"":""high""},""rate_limits"":{""five_hour"":{""used_percentage"":19}}}");
                child.StandardInput.Close();
                Check(child.WaitForExit(5000) && child.ExitCode==0,"hook process");
                Signal signal;
                Check(queue.TryTake(out signal,1500) && signal.Model=="unit-model" && signal.Limits.Single().Used==19 && signal.Effort=="high","hook IPC");
                Check(child.StandardOutput.ReadToEnd().Trim()=="unit-model","statusLine stdout");
            }
            foreach(string shell in new[]{"cmd","powershell"}) foreach(int status in new[]{0,7}) {
                var info=new ProcessStartInfo(@"dist\peek.exe",shell+" test \"exit "+status+"\"") { UseShellExecute=false,CreateNoWindow=true };
                using(var child=Process.Start(info))
                    Check(child.WaitForExit(15000) && child.ExitCode==status,shell+" exit");
                Signal first,last;
                Check(queue.TryTake(out first,1500) && first.State=="Pracuje",shell+" start");
                Check(queue.TryTake(out last,1500) && last.Id==first.Id && last.State==(status==0?"Zakończone":"Błąd"),shell+" finish");
            }
        }
        [STAThread]
        public static int Main(string[] args) {
            try {
                if (args.Length==1 && args[0]=="--desktop") {
                    string desktop=Codex.Desktop();
                    Console.WriteLine("Store package detected: "+(desktop!=null));
                    if (desktop==null) return 0;
                    Environment.SetEnvironmentVariable("UASGEPEEK_CODEX",desktop);
                    var sessions=Codex.Sessions();
                    Console.WriteLine("Desktop RPC thread query: "+(sessions!=null));
                    return sessions!=null ? 0 : 1;
                }
                if (args.Length==1 && args[0]=="--codex") {
                    var data=Codex.Fetch();
                    Console.WriteLine(data==null?"not connected":"connected, windows = "+data.Length);
                    return 0;
                }
                Application.EnableVisualStyles();
                View(); Options(); Desktop(); Localization(); Console.WriteLine("Data + rendering OK");
                Helpers(); Console.WriteLine("Bridge + shells OK");
                Native(); Console.WriteLine("Win32 OK, checks: "+count);
                return 0;
            } catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}

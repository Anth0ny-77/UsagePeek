using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;
using Json = System.Collections.Generic.Dictionary<string, object>;

namespace Peek {
    sealed class Codex {
        public static Meter[] Windows(Json result) {
            Json snapshot = result.At("rateLimitsByLimitId","codex") as Json ?? result.At("rateLimits") as Json;
            var meters = new List<Meter>();
            foreach (string key in new[]{"primary","secondary"}) {
                Json window = snapshot.At(key) as Json;
                if (window == null) continue;
                double? duration = window.Number("windowDurationMins");
                string label = duration == 300 ? "5 hour" : duration == 10080 ? "Weekly" :
                    duration > 0 ? duration.ToString() + " min" : "Brak danych";
                meters.Add(Meter.From(window,label,"usedPercent","resetsAt"));
            }
            return meters.ToArray();
        }
        // Only use the signed Store package location, never a program from a project folder.
        public static bool IsDesktopPath(string path) {
            if (string.IsNullOrEmpty(path)) return false;
            string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps");
            string full=Path.GetFullPath(path);
            var app=Directory.GetParent(full);
            if (app==null || app.Parent==null || app.Parent.Parent==null) return false;
            var package=app.Parent.Parent;
            return package.Parent!=null && package.Parent.FullName.Equals(root,StringComparison.OrdinalIgnoreCase)
                && package.Name.StartsWith("OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)
                && package.Name.EndsWith("__2p2nqsd0c76g0",StringComparison.OrdinalIgnoreCase)
                && full.Equals(Path.Combine(package.FullName,@"app\resources\codex.exe"),StringComparison.OrdinalIgnoreCase);
        }
        public static string Desktop() {
            foreach(var process in Process.GetProcessesByName("codex")) {
                using(process) {
                    try {
                        var path=process.MainModule.FileName;
                        if (IsDesktopPath(path) && File.Exists(path)) return path;
                    } catch (System.ComponentModel.Win32Exception) {} catch (InvalidOperationException) {}
                }
            }
            return null;
        }
        static string Find() {
            string configured = Environment.GetEnvironmentVariable("UASGEPEEK_CODEX");
            if (!string.IsNullOrEmpty(configured))
                return Path.IsPathRooted(configured) && File.Exists(configured) ? configured : null;
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                @"npm\node_modules\@openai\codex\node_modules\@openai");
            foreach (var arch in new[]{"x64","arm64"}) {
                string platform = arch == "x64" ? "x86_64" : "aarch64";
                string dir = Path.Combine(root,"codex-win32-"+arch,"vendor",platform+"-pc-windows-msvc");
                foreach (string file in new[]{@"bin\codex.exe","codex.exe"}) {
                    string path = Path.Combine(dir,file);
                    if (File.Exists(path)) return path;
                }
            }
            string native=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),@".local\bin\codex.exe");
            return File.Exists(native) ? native : Desktop();
        }
        static Json Reply(Process p, int id) {
            string line;
            while ((line = p.StandardOutput.ReadLine()) != null) {
                var response = Read.Parse(line);
                if (response.Number("id") == id) return response.At("result") as Json;
            }
            return null;
        }
        public static Signal FromThread(Json thread,Json turn,long now) {
            string id=thread.Str("id"), status=thread.Str("status","type");
            if (id==null) return null;
            string state=null;
            switch(status) {
                case "active": state="Pracuje"; break;
                case "idle": state="Idle"; break;
                case "systemError": state="Błąd"; break;
                case "notLoaded":
                    if (turn.Str("status")=="inProgress" && thread.Number("updatedAt")>now-300) state="Pracuje";
                    break;
            }
            if (state==null) return null;
            return new Signal { Tool="codex",Id=id,Project=Read.Project(thread.Str("cwd")),
                State=state, ModelUpdate=true, Model=turn.Str("model"),
                Effort=turn.Str("reasoningEffort") ?? turn.Str("effort") };
        }
        static List<Signal> Discover(Process p) {
            p.StandardInput.WriteLine(@"{""id"":4,""method"":""thread/list"",""params"":{""limit"":24,""sortKey"":""updated_at"",""sourceKinds"":[""cli"",""vscode"",""appServer""]}}");
            var list=Reply(p,4).At("data") as object[];
            if (list==null) return null;
            var sessions=new List<Signal>();
            int request=5;
            foreach (var th in list.OfType<Json>()) {
                string id=th.Str("id");
                if (id==null || (th.Str("status","type")=="notLoaded" && !(th.Number("updatedAt")>Read.Now-300))) continue;
                var args=new { id=request, method="thread/turns/list",
                    @params=new {threadId=id, limit=1, sortDirection="desc",itemsView="notLoaded"} };
                p.StandardInput.WriteLine(new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(args));
                var turns=Reply(p,request++).At("data") as object[];
                var latest=turns==null ? null : turns.OfType<Json>().FirstOrDefault();
                var signal=FromThread(th,latest,Read.Now);
                if (signal!=null) sessions.Add(signal);
            }
            return sessions;
        }
        public static Meter[] Fetch() { return Query(false); }
        public static List<Signal> Sessions() {
            List<Signal> active=null;
            string home=Environment.GetEnvironmentVariable("CODEX_HOME");
            if (string.IsNullOrWhiteSpace(home)) home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
            if (File.Exists(Path.Combine(home,"app-server-control","app-server-control.sock"))) {
                try { Query(true,x=>active=x,true); } catch(Exception) {}
            }
            if (active==null || active.Count==0) Query(true,x=>active=x);
            return active;
        }
        static Meter[] Query(bool tasks,Action<List<Signal>> accept=null,bool proxy=false) {
            string exe = Find();
            if (exe == null) return null;
            var info = new ProcessStartInfo(exe,proxy?"app-server proxy":"app-server") {
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                CreateNoWindow = true, UseShellExecute = false, RedirectStandardInput = true,
                RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8
            };
            using (var p = Process.Start(info))
            using (var timer = new Timer(delegate { try { p.Kill(); } catch (Exception) {} },null,15000,Timeout.Infinite)) {
                p.BeginErrorReadLine();
                try {
                    p.StandardInput.WriteLine(@"{""id"":1,""method"":""initialize"",""params"":{""clientInfo"":{""name"":""uasgepeek"",""title"":""UasgePeek"",""version"":""1.3.0""}}}");
                    if (Reply(p,1) == null) return null;
                    p.StandardInput.WriteLine(@"{""method"":""initialized""}");
                    if (tasks) {
                        accept(Discover(p));
                        return null;
                    }
                    p.StandardInput.WriteLine(@"{""id"":2,""method"":""account/read"",""params"":{""refreshToken"":false}}");
                    var account = Reply(p,2);
                    if (account.At("account") == null) return null;
                    if (account.Str("account","type") != "chatgpt") return new Meter[0];
                    p.StandardInput.WriteLine(@"{""id"":3,""method"":""account/rateLimits/read""}");
                    return Windows(Reply(p,3));
                } finally {
                    p.StandardInput.Close();
                    if (!p.WaitForExit(1500)) p.Kill();
                }
            }
        }
    }
}
